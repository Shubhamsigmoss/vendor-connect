using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VendorConnect.Api.Data;
using VendorConnect.Api.Modules.VendorPortal;

namespace VendorConnect.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/vendor")]
[Authorize(Roles = RoleCodes.Vendor)]
public sealed class VendorPortalController(
    VendorConnectDbContext db,
    VendorPortalService vendorService,
    InvoiceOcrService ocrService,
    IWebHostEnvironment env) : ControllerBase
{
    [HttpGet("dashboard-summary")]
    public async Task<IActionResult> GetDashboardSummary(CancellationToken ct)
    {
        var vendorId = GetVendorId();
        var vendorName = User.FindFirstValue("vendor_name") ?? User.FindFirstValue(ClaimTypes.Name);
        if (!vendorId.HasValue)
        {
            return Ok(new
            {
                vendorId = (int?)null,
                vendorName = vendorName ?? string.Empty,
                summary = new
                {
                    totalInvoicesSubmitted = 0,
                    pendingProcurementApproval = 0,
                    pendingGoodsReceiptVerification = 0,
                    pendingAccountsProcessing = 0,
                    approvedInvoices = 0,
                    invoicesOnHoldOrRejected = 0,
                    totalOutstandingAmount = 0m,
                    paymentsCompleted = 0
                }
            });
        }

        var result = await vendorService.GetDashboardSummaryAsync(vendorId.Value, vendorName, ct);
        return Ok(result);
    }

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (vendorId.HasValue)
        {
            var masterProfile = await vendorService.GetVendorProfileAsync(vendorId.Value, ct);
            if (masterProfile is not null)
            {
                return Ok(masterProfile);
            }
        }

        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var user = await db.VcUsers.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return Unauthorized();

        return Ok(new
        {
            vendorId = user.VendorId,
            vendorName = user.VendorName ?? user.FullName,
            contactPerson = user.FullName,
            email = user.Email,
            portalEmail = user.Email,
            gstin = (string?)null,
            status = user.IsActive ? "Active" : "Inactive"
        });
    }

    [HttpGet("outlets")]
    public async Task<IActionResult> GetAuthorisedOutlets(CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue) return Ok(Array.Empty<VendorOutletDto>());
        return Ok(await vendorService.GetAuthorisedOutletsAsync(vendorId.Value, ct));
    }

    [HttpGet("indents")]
    public async Task<IActionResult> GetAvailableIndents(
        [FromQuery] int? outletId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorIndentDto>(Array.Empty<VendorIndentDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetAvailableIndentsPagedAsync(vendorId.Value, outletId, page, pageSize, ct));
    }

    [HttpGet("invoices")]
    public async Task<IActionResult> GetInvoices(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorInvoiceDto>(Array.Empty<VendorInvoiceDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetInvoicesPagedAsync(vendorId.Value, search, status, page, pageSize, ct));
    }

    [HttpGet("invoices/{id:long}")]
    public async Task<IActionResult> GetInvoiceDetail(long id, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue) return NotFound();
        var detail = await vendorService.GetInvoiceDetailAsync(vendorId.Value, id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost("invoices")]
    public async Task<IActionResult> CreateInvoice([FromBody] CreateVendorInvoiceRequest request, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return BadRequest(new { message = "Your account is not linked to a vendor profile." });

        var actorEmail = User.FindFirstValue(ClaimTypes.Email) ?? "vendor";
        var (success, error, id) = await vendorService.CreateInvoiceAsync(vendorId.Value, actorEmail, request, ct);
        await vendorService.LogAuditAsync(
            vendorId.Value,
            GetUserId(),
            actorEmail,
            "SubmitInvoice",
            "PurchaseVoucher",
            id?.ToString(),
            new { request.VoucherNo, request.OutletId, request.PoId, itemCount = request.Items?.Count ?? 0, error },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            success ? "Success" : "Failed",
            ct);
        if (!success)
            return BadRequest(new { message = error });

        return Ok(new { purchaseVoucherId = id, message = "Invoice submitted successfully." });
    }

    [HttpGet("grn-status")]
    public async Task<IActionResult> GetGrnStatus(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorGrnStatusDto>(Array.Empty<VendorGrnStatusDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetGrnStatusPagedAsync(vendorId.Value, page, pageSize, ct));
    }

    [HttpGet("documents")]
    public async Task<IActionResult> GetDocuments(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorDocumentDto>(Array.Empty<VendorDocumentDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetDocumentsPagedAsync(vendorId.Value, search, page, pageSize, ct));
    }

    [HttpPost("invoices/{id:long}/document")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadInvoiceDocument(long id, IFormFile file, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return BadRequest(new { message = "Your account is not linked to a vendor profile." });

        var actorEmail = User.FindFirstValue(ClaimTypes.Email) ?? "vendor";
        var (success, error, url) = await vendorService.AttachInvoiceDocumentAsync(
            vendorId.Value, id, actorEmail, file, env.ContentRootPath, ct);

        await vendorService.LogAuditAsync(
            vendorId.Value,
            GetUserId(),
            actorEmail,
            "UploadInvoiceDocument",
            "PurchaseVoucher",
            id.ToString(),
            new { fileName = file?.FileName, sizeBytes = file?.Length, url, error },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            success ? "Success" : "Failed",
            ct);

        return success ? Ok(new { fileUrl = url }) : BadRequest(new { message = error });
    }

    [HttpGet("invoices/{id:long}/document")]
    public async Task<IActionResult> GetInvoiceDocument(long id, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue) return NotFound();

        var detail = await vendorService.GetInvoiceDetailAsync(vendorId.Value, id, ct);
        if (detail is null || string.IsNullOrWhiteSpace(detail.Header.File1Url))
            return NotFound(new { message = "No document attached to this invoice." });

        var relative = detail.Header.File1Url
            .TrimStart('/', '\\')
            .Replace("uploads/vendor-invoices/", "Uploads/VendorInvoices/", StringComparison.OrdinalIgnoreCase)
            .Replace('/', Path.DirectorySeparatorChar);
        var rootFull = Path.GetFullPath(env.ContentRootPath);
        var uploadsRoot = Path.GetFullPath(Path.Combine(rootFull, "Uploads"));
        var targetFull = Path.GetFullPath(Path.Combine(rootFull, relative));

        if (!targetFull.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(targetFull))
            return NotFound(new { message = "Document file not found on server." });

        var ext = Path.GetExtension(targetFull).ToLowerInvariant();
        var contentType = ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        return PhysicalFile(targetFull, contentType);
    }

    [HttpPost("invoices/extract")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> ExtractInvoiceFromImage(IFormFile file, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return BadRequest(new { message = "Your account is not linked to a vendor profile." });

        var (success, error, rawText, lines) = await ocrService.ExtractTextAsync(file, ct);
        if (!success)
            return BadRequest(new { message = error });

        var vendorPos = await vendorService.GetPurchaseOrdersAsync(vendorId.Value, ct);
        var vendorOutlets = await vendorService.GetAuthorisedOutletsAsync(vendorId.Value, ct);
        var vendorSkus = await vendorService.GetVendorSkusAsync(vendorId.Value, null, ct);
        var extracted = InvoiceOcrService.ParseInvoiceFields(rawText, lines, vendorPos, vendorOutlets, vendorSkus);
        return Ok(extracted);
    }

    [HttpPost("sync")]
    [HttpPost("payments/sync")]
    public async Task<IActionResult> SyncFromErp(CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return BadRequest(new { message = "Your account is not linked to a vendor profile." });

        var result = await vendorService.SyncFromErpAsync(vendorId.Value, ct);
        await vendorService.LogAuditAsync(
            vendorId.Value,
            GetUserId(),
            User.FindFirstValue(ClaimTypes.Email),
            "SyncPayments",
            "VendorPayment",
            null,
            new { result.SyncedPayments },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            "Success",
            ct);
        return Ok(result);
    }

    [HttpGet("brands")]
    public async Task<IActionResult> GetBrands(CancellationToken ct)
    {
        return Ok(await vendorService.GetBrandsAsync(ct));
    }

    [HttpGet("payments")]
    public async Task<IActionResult> GetPayments(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
        {
            return Ok(new VendorPaymentsPagedDto(
                Array.Empty<VendorPaymentDto>(),
                0,
                page,
                pageSize,
                1,
                new VendorPaymentSummaryDto(0m, 0m, 0m)));
        }
        return Ok(await vendorService.GetPaymentsPagedAsync(vendorId.Value, search, status, page, pageSize, ct));
    }

    [HttpGet("payments/{id:long}/transactions")]
    public async Task<IActionResult> GetPaymentTransactions(long id, CancellationToken ct)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue) return Ok(Array.Empty<VendorPaymentTransactionDto>());
        return Ok(await vendorService.GetPaymentTransactionsAsync(vendorId.Value, id, ct));
    }

    [HttpGet("pos")]
    public async Task<IActionResult> GetPurchaseOrders(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorPurchaseOrderDto>(Array.Empty<VendorPurchaseOrderDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetPurchaseOrdersPagedAsync(vendorId.Value, search, page, pageSize, ct));
    }

    [HttpGet("skus")]
    public async Task<IActionResult> GetSkus(
        [FromQuery] int? outletId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorSkuDto>(Array.Empty<VendorSkuDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetVendorSkusPagedAsync(vendorId.Value, outletId, search, page, pageSize, ct));
    }

    [HttpGet("dashboard-overview")]
    public async Task<IActionResult> GetDashboardOverview(
        [FromQuery] int? outletId,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken ct)
    {
        var vendorId = GetVendorId();
        var vendorName = User.FindFirstValue("vendor_name") ?? User.FindFirstValue(ClaimTypes.Name);
        if (!vendorId.HasValue)
        {
            return Ok(new
            {
                vendorId = (int?)null,
                vendorName = vendorName ?? string.Empty,
                kpis = new
                {
                    totalPos = 0,
                    totalSupplies = 0,
                    totalSkus = 0,
                    totalRevenue = 0m,
                    paidAmount = 0m,
                    pendingAmount = 0m
                },
                alerts = new
                {
                    openPosCount = 0,
                    returnedSuppliesCount = 0,
                    pendingVerificationCount = 0
                },
                revenueTrend = Array.Empty<VendorTrendPointDto>(),
                recentSupplies = Array.Empty<VendorInvoiceDto>(),
                topSkus = Array.Empty<VendorSkuDto>()
            });
        }

        return Ok(await vendorService.GetDashboardOverviewAsync(vendorId.Value, vendorName, outletId, fromDate, toDate, ct));
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var vendorId = GetVendorId();
        if (!vendorId.HasValue)
            return Ok(new PagedResult<VendorAuditLogDto>(Array.Empty<VendorAuditLogDto>(), 0, page, pageSize, 1));
        return Ok(await vendorService.GetAuditLogsPagedAsync(vendorId.Value, action, page, pageSize, ct));
    }

    private int? GetVendorId() =>
        int.TryParse(User.FindFirstValue("vendor_id"), out var vid) ? vid : null;

    private int? GetUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
}
