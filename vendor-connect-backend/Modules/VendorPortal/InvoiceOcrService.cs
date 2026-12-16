using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace VendorConnect.Api.Modules.VendorPortal;

public sealed record ExtractedInvoiceItemDto(
    int RmId,
    string RmCode,
    string RmName,
    decimal Quantity,
    decimal UnitPrice,
    decimal ApprovedRate,
    decimal TaxPercent);

public sealed record ExtractedInvoiceDto(
    string? InvoiceNumber,
    string? InvoiceDate,
    string? PoNumber,
    long? MatchedPoId,
    int? MatchedOutletId,
    decimal? GrandTotal,
    string? Remarks,
    IReadOnlyList<ExtractedInvoiceItemDto> Items,
    string RawText);

public sealed partial class InvoiceOcrService(ILogger<InvoiceOcrService> logger)
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff"
    };

    private const string OcrPowerShellScript = """
        $ErrorActionPreference = 'Stop'
        $filePath = $env:VC_OCR_FILE_PATH
        $ext = [System.IO.Path]::GetExtension($filePath).ToLowerInvariant()
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        $asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
            $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
        })[0]
        $asTaskAction = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
            $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'
        })[0]
        function Await($WinRtTask, $ResultType) {
            $netTask = $asTaskGeneric.MakeGenericMethod($ResultType).Invoke($null, @($WinRtTask))
            $netTask.Wait(-1) | Out-Null
            $netTask.Result
        }
        function AwaitAction($WinRtTask) {
            $netTask = $asTaskAction.Invoke($null, @($WinRtTask))
            $netTask.Wait(-1) | Out-Null
        }
        $null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
        $null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime]
        $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
        if ($null -eq $engine) {
            $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage([Windows.Globalization.Language]::new('en-US'))
        }

        function Emit-VisualRows($ocrResult) {
            $words = New-Object System.Collections.Generic.List[object]
            foreach ($line in $ocrResult.Lines) {
                foreach ($w in $line.Words) {
                    $words.Add([PSCustomObject]@{
                        Text = $w.Text
                        X = [double]$w.BoundingRect.X
                        Y = [double]$w.BoundingRect.Y
                        H = [double]$w.BoundingRect.Height
                    })
                }
            }
            if ($words.Count -eq 0) { return }
            $sorted = $words | Sort-Object Y, X
            $rows = New-Object System.Collections.Generic.List[object]
            foreach ($w in $sorted) {
                $placed = $false
                for ($i = $rows.Count - 1; $i -ge 0; $i--) {
                    $row = $rows[$i]
                    $tol = [Math]::Max(10.0, $row.AvgH * 0.6)
                    if ([Math]::Abs($w.Y - $row.AvgY) -le $tol) {
                        $row.Words.Add($w)
                        $n = $row.Words.Count
                        $row.AvgY = (($row.AvgY * ($n - 1)) + $w.Y) / $n
                        $row.AvgH = (($row.AvgH * ($n - 1)) + $w.H) / $n
                        $placed = $true
                        break
                    }
                }
                if (-not $placed) {
                    $list = New-Object System.Collections.Generic.List[object]
                    $list.Add($w)
                    $rows.Add([PSCustomObject]@{
                        AvgY = $w.Y
                        AvgH = $w.H
                        Words = $list
                    })
                }
            }
            foreach ($row in ($rows | Sort-Object AvgY)) {
                $lineText = (($row.Words | Sort-Object X) | ForEach-Object { $_.Text }) -join ' '
                if (-not [string]::IsNullOrWhiteSpace($lineText)) {
                    $lineText
                }
            }
        }

        $fs = [System.IO.File]::OpenRead($filePath)
        try {
            $stream = [System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($fs)
            if ($ext -eq '.pdf') {
                $null = [Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime]
                $pdf = Await ([Windows.Data.Pdf.PdfDocument]::LoadFromStreamAsync($stream)) ([Windows.Data.Pdf.PdfDocument])
                $maxPages = [Math]::Min([int]$pdf.PageCount, 5)
                for ($p = 0; $p -lt $maxPages; $p++) {
                    $page = $pdf.GetPage([uint32]$p)
                    $memStream = [Windows.Storage.Streams.InMemoryRandomAccessStream]::new()
                    try {
                        AwaitAction ($page.RenderToStreamAsync($memStream))
                        $memStream.Seek(0)
                        $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($memStream)) ([Windows.Graphics.Imaging.BitmapDecoder])
                        $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
                        $ocr = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
                        Emit-VisualRows $ocr
                    }
                    finally {
                        $memStream.Dispose()
                        $page.Dispose()
                    }
                }
            }
            else {
                $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
                $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
                $ocr = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
                Emit-VisualRows $ocr
            }
        }
        finally {
            $fs.Dispose()
        }
        """;

    public async Task<(bool Success, string? Error, string RawText, IReadOnlyList<string> Lines)> ExtractTextAsync(
        IFormFile file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return (false, "Empty file.", string.Empty, Array.Empty<string>());

        var ext = Path.GetExtension(file.FileName);
        if (!SupportedExtensions.Contains(ext))
            return (false, "OCR extraction supports PDF, PNG, JPG, JPEG, BMP, or TIFF files.", string.Empty, Array.Empty<string>());

        var tempFile = Path.Combine(Path.GetTempPath(), $"vc_ocr_{Guid.NewGuid():N}{ext}");
        var tempScript = Path.Combine(Path.GetTempPath(), $"vc_ocr_{Guid.NewGuid():N}.ps1");

        try
        {
            await using (var fs = File.Create(tempFile))
            {
                await file.CopyToAsync(fs, ct);
            }

            await File.WriteAllTextAsync(tempScript, OcrPowerShellScript, ct);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(tempScript);
            psi.Environment["VC_OCR_FILE_PATH"] = tempFile;

            using var process = Process.Start(psi);
            if (process is null)
                return (false, "Failed to start OCR process.", string.Empty, Array.Empty<string>());

            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                logger.LogWarning("OCR failed (exit {Code}): {Error}", process.ExitCode, stderr);
                return (false, "Could not extract text from this file.", string.Empty, Array.Empty<string>());
            }

            var lines = stdout
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return (true, null, string.Join("\n", lines), lines);
        }
        finally
        {
            TryDelete(tempFile);
            TryDelete(tempScript);
        }
    }

    public static ExtractedInvoiceDto ParseInvoiceFields(
        string rawText,
        IReadOnlyList<string> lines,
        IReadOnlyList<VendorPurchaseOrderDto> vendorPos,
        IReadOnlyList<VendorOutletDto> vendorOutlets,
        IReadOnlyList<VendorSkuDto> vendorSkus)
    {
        var invoiceNumber = ExtractInvoiceNumber(rawText);
        var invoiceDate = ExtractInvoiceDate(rawText);
        var poNumber = ExtractPoNumber(rawText);
        var grandTotal = ExtractGrandTotal(rawText);

        VendorPurchaseOrderDto? matchedPo = null;
        if (!string.IsNullOrWhiteSpace(poNumber))
        {
            matchedPo = vendorPos.FirstOrDefault(p =>
                string.Equals(p.PoNumber, poNumber, StringComparison.OrdinalIgnoreCase) ||
                p.PoId.ToString(CultureInfo.InvariantCulture) == poNumber);
        }

        if (matchedPo is null)
        {
            // Fallback: check if any line/token matches one of the vendor's PO numbers
            foreach (var po in vendorPos)
            {
                if (lines.Any(l => l.Contains(po.PoNumber, StringComparison.OrdinalIgnoreCase)))
                {
                    matchedPo = po;
                    poNumber = po.PoNumber;
                    break;
                }
            }
        }

        int? matchedOutletId = matchedPo?.OutletId ?? MatchOutletId(rawText, vendorOutlets);
        var items = ExtractLineItems(lines, vendorSkus);

        var remarkParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(poNumber)) remarkParts.Add($"PO {poNumber}");
        if (grandTotal.HasValue) remarkParts.Add($"Extracted Total ₹{grandTotal.Value:0.00}");

        return new ExtractedInvoiceDto(
            invoiceNumber,
            invoiceDate,
            poNumber,
            matchedPo?.PoId,
            matchedOutletId,
            grandTotal,
            remarkParts.Count > 0 ? string.Join(" • ", remarkParts) : null,
            items,
            rawText);
    }

    private static int? MatchOutletId(string rawText, IReadOnlyList<VendorOutletDto> outlets)
    {
        if (string.IsNullOrWhiteSpace(rawText) || outlets.Count == 0)
            return null;

        foreach (var o in outlets.OrderByDescending(x => x.OutletName.Length))
        {
            if (!string.IsNullOrWhiteSpace(o.OutletName) &&
                rawText.Contains(o.OutletName, StringComparison.OrdinalIgnoreCase))
            {
                return o.OutletId;
            }
        }

        foreach (var o in outlets)
        {
            if (!string.IsNullOrWhiteSpace(o.ShortCode) &&
                o.ShortCode.Length >= 2 &&
                Regex.IsMatch(rawText, $@"\b{Regex.Escape(o.ShortCode)}\b", RegexOptions.IgnoreCase))
            {
                return o.OutletId;
            }
        }

        foreach (var o in outlets)
        {
            if (!string.IsNullOrWhiteSpace(o.CityName) &&
                rawText.Contains(o.CityName, StringComparison.OrdinalIgnoreCase))
            {
                return o.OutletId;
            }
        }

        return null;
    }

    private static List<ExtractedInvoiceItemDto> ExtractLineItems(
        IReadOnlyList<string> lines,
        IReadOnlyList<VendorSkuDto> vendorSkus)
    {
        var results = new List<ExtractedInvoiceItemDto>();
        if (lines.Count == 0 || vendorSkus.Count == 0)
            return results;

        var matchedRmIds = new HashSet<int>();

        foreach (var line in lines)
        {
            // Skip obvious header/summary lines
            if (line.Contains("Grand Total", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Subtotal", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Total Tax", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Invoice Number", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Invoice Date", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("PO Number", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = FindBestSkuMatch(line, vendorSkus, matchedRmIds);
            if (match is null) continue;

            var (sku, matchEndIndex) = match.Value;
            matchedRmIds.Add(sku.RmId);

            var tail = matchEndIndex >= 0 && matchEndIndex < line.Length
                ? line[matchEndIndex..]
                : line;

            var (qty, rate, taxPercent) = ParseQtyRateTaxFromTail(tail, sku);
            results.Add(new ExtractedInvoiceItemDto(
                sku.RmId,
                sku.RmCode,
                sku.RmName,
                qty,
                rate,
                sku.RmPrice,
                taxPercent));
        }

        return results;
    }

    private static (VendorSkuDto Sku, int MatchEndIndex)? FindBestSkuMatch(
        string line,
        IReadOnlyList<VendorSkuDto> skus,
        HashSet<int> alreadyMatched)
    {
        var normalizedLine = NormalizeOcrCode(line);

        // 1. Try matching by RmName (prefer longest name first)
        foreach (var sku in skus.OrderByDescending(s => s.RmName.Length))
        {
            if (alreadyMatched.Contains(sku.RmId)) continue;
            if (string.IsNullOrWhiteSpace(sku.RmName) || sku.RmName.Length < 3) continue;

            var idx = line.IndexOf(sku.RmName, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return (sku, idx + sku.RmName.Length);
            }

            // Strip leading code from RmName if RmName starts with RmCode (e.g., "A01 SESAME BURGER BUN 3.8")
            var nameWithoutCode = sku.RmName;
            if (!string.IsNullOrWhiteSpace(sku.RmCode) &&
                sku.RmName.StartsWith(sku.RmCode, StringComparison.OrdinalIgnoreCase))
            {
                nameWithoutCode = sku.RmName[sku.RmCode.Length..].Trim();
            }

            if (nameWithoutCode.Length >= 4)
            {
                var idx2 = line.IndexOf(nameWithoutCode, StringComparison.OrdinalIgnoreCase);
                if (idx2 >= 0)
                {
                    return (sku, idx2 + nameWithoutCode.Length);
                }
            }
        }

        // 2. Try matching by RmCode (exact or OCR-normalized, e.g., A01 vs AOI)
        foreach (var sku in skus.OrderByDescending(s => s.RmCode.Length))
        {
            if (alreadyMatched.Contains(sku.RmId)) continue;
            if (string.IsNullOrWhiteSpace(sku.RmCode) || sku.RmCode.Length < 2) continue;

            var normCode = NormalizeOcrCode(sku.RmCode);
            var m = Regex.Match(normalizedLine, $@"\b{Regex.Escape(normCode)}\b", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                return (sku, m.Index + m.Length);
            }
        }

        return null;
    }

    private static string NormalizeOcrCode(string input) =>
        input.Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1');

    private static (decimal Qty, decimal Rate, decimal TaxPercent) ParseQtyRateTaxFromTail(string tail, VendorSkuDto sku)
    {
        decimal taxPercent = sku.TaxPercent;
        var pctMatch = Regex.Match(tail, @"(\d+(?:\.\d+)?)\s*%");
        if (pctMatch.Success &&
            decimal.TryParse(pctMatch.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedPct))
        {
            taxPercent = parsedPct;
        }

        var tailWithoutPct = pctMatch.Success
            ? tail.Remove(pctMatch.Index, pctMatch.Length)
            : tail;

        var numbers = new List<decimal>();
        foreach (Match m in Regex.Matches(tailWithoutPct, @"\b\d+(?:,\d{3})*(?:\.\d+)?\b"))
        {
            if (decimal.TryParse(m.Value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
            {
                numbers.Add(num);
            }
        }

        decimal qty = 1m;
        decimal rate = sku.RmPrice;

        if (numbers.Count >= 3)
        {
            // Typically: Qty, Rate, Amount (e.g. 3, 20.00, 60.00)
            qty = numbers[0] > 0 ? numbers[0] : 1m;
            rate = numbers[1] >= 0 ? numbers[1] : sku.RmPrice;
        }
        else if (numbers.Count == 2)
        {
            qty = numbers[0] > 0 ? numbers[0] : 1m;
            rate = numbers[1] >= 0 ? numbers[1] : sku.RmPrice;
        }
        else if (numbers.Count == 1 && numbers[0] > 0)
        {
            qty = numbers[0];
        }

        return (qty, rate, taxPercent);
    }

    private static string? ExtractInvoiceNumber(string text)
    {
        var m = InvoiceNumberRegex().Match(text);
        if (m.Success)
        {
            var val = m.Groups[1].Value.Trim();
            if (!val.Equals("Date", StringComparison.OrdinalIgnoreCase) &&
                !val.Equals("Number", StringComparison.OrdinalIgnoreCase))
            {
                return val;
            }
        }

        var invCode = InvTokenRegex().Match(text);
        return invCode.Success ? invCode.Groups[1].Value.Trim() : null;
    }

    private static string? ExtractInvoiceDate(string text)
    {
        var labeled = LabeledDateRegex().Match(text);
        if (labeled.Success && TryNormalizeDate(labeled.Groups[1].Value, out var iso))
            return iso;

        foreach (Match m in AnyDateRegex().Matches(text))
        {
            if (TryNormalizeDate(m.Groups[1].Value, out var iso2))
                return iso2;
        }

        return null;
    }

    private static string? ExtractPoNumber(string text)
    {
        var m = PoNumberRegex().Match(text);
        if (!m.Success) return null;
        var val = m.Groups[1].Value.Trim();
        return val.Equals("Number", StringComparison.OrdinalIgnoreCase) ||
               val.Equals("No", StringComparison.OrdinalIgnoreCase) ||
               val.Equals("Date", StringComparison.OrdinalIgnoreCase)
            ? null
            : val;
    }

    private static decimal? ExtractGrandTotal(string text)
    {
        var labeled = GrandTotalRegex().Match(text);
        if (labeled.Success && decimal.TryParse(labeled.Groups[1].Value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
            return val;

        var currency = CurrencyRegex().Matches(text);
        if (currency.Count > 0 &&
            decimal.TryParse(currency[^1].Groups[1].Value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var curVal))
        {
            return curVal;
        }

        return null;
    }

    private static bool TryNormalizeDate(string raw, out string iso)
    {
        string[] formats = ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "d-M-yyyy", "d/M/yyyy"];
        if (DateTime.TryParseExact(raw.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            iso = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }
        iso = string.Empty;
        return false;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore temp file cleanup errors
        }
    }

    [GeneratedRegex(@"(?:Invoice\s*(?:No\.?|Number|#|ID)|Inv\.?\s*(?:No\.?|#)|Voucher\s*(?:No\.?|#))\s*[:\-]?\s*([A-Za-z0-9][A-Za-z0-9\-\/]{1,})", RegexOptions.IgnoreCase)]
    private static partial Regex InvoiceNumberRegex();

    [GeneratedRegex(@"\b(INV[-\/][A-Za-z0-9\-\/]{2,})\b", RegexOptions.IgnoreCase)]
    private static partial Regex InvTokenRegex();

    [GeneratedRegex(@"(?:Invoice\s*Date|Date)\s*[:\-]?\s*(\d{1,4}[-/]\d{1,2}[-/]\d{2,4})", RegexOptions.IgnoreCase)]
    private static partial Regex LabeledDateRegex();

    [GeneratedRegex(@"\b(\d{2}[-/]\d{2}[-/]\d{4}|\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex AnyDateRegex();

    [GeneratedRegex(@"(?:P\.?O\.?\s*(?:No\.?|Number|#)?)\s*[:\-]?\s*([A-Za-z0-9][A-Za-z0-9\-]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex PoNumberRegex();

    [GeneratedRegex(@"(?:Grand\s*Total|Total\s*Amount|Net\s*Amount)\s*[:\-]?\s*(?:Rs\.?|INR|₹)?\s*([\d,]+(?:\.\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex GrandTotalRegex();

    [GeneratedRegex(@"(?:Rs\.?|INR|₹)\s*([\d,]+(?:\.\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex CurrencyRegex();
}
