using System.Data;
using Microsoft.Data.SqlClient;

namespace VendorConnect.Api.Modules.VendorPortal;

public sealed class VendorPortalService(IConfiguration configuration)
{
    private string ConnectionString =>
        configuration.GetConnectionString("AgaveDb")
        ?? throw new InvalidOperationException("ConnectionStrings:AgaveDb is not configured.");

    private static (int Page, int PageSize, int Offset) NormalizePaging(int page, int pageSize, int maxPageSize = 200)
    {
        var p = page < 1 ? 1 : page;
        var ps = pageSize < 1 ? 10 : Math.Min(pageSize, maxPageSize);
        return (p, ps, (p - 1) * ps);
    }

    private static PagedResult<T> BuildPagedResult<T>(IReadOnlyList<T> items, int totalCount, int page, int pageSize)
    {
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
        return new PagedResult<T>(items, totalCount, page, pageSize, totalPages);
    }

    private static string? BuildSearchLike(string? search)
    {
        var trimmed = search?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : $"%{trimmed}%";
    }

    public async Task<object> GetDashboardSummaryAsync(int vendorId, string? vendorName, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT
                COUNT(*) AS TotalCount,
                SUM(CASE WHEN ISNULL(Head_Verified, 0) = 0 AND ISNULL(isReturn, 0) = 0 THEN 1 ELSE 0 END) AS PendingCount,
                SUM(CASE WHEN Head_Verified = 1 AND ISNULL(isReturn, 0) = 0 THEN 1 ELSE 0 END) AS ApprovedCount,
                SUM(CASE WHEN ISNULL(isReturn, 0) = 1 THEN 1 ELSE 0 END) AS HoldOrRejectedCount,
                ISNULL(SUM(CASE WHEN ISNULL(Head_Verified, 0) = 0 AND ISNULL(isReturn, 0) = 0 THEN ISNULL(Total_Price, Invoice_Value) ELSE 0 END), 0) AS PendingAmount,
                ISNULL(SUM(CASE WHEN Head_Verified = 1 AND ISNULL(isReturn, 0) = 0 THEN ISNULL(Total_Price, Invoice_Value) ELSE 0 END), 0) AS ApprovedAmount
            FROM dbo.K_Purchase_Vouchers
            WHERE Vendor_ID = @VendorId;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);

        int total = 0, pending = 0, approved = 0, holdOrRejected = 0;
        decimal pendingAmount = 0m;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            total = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
            pending = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
            approved = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
            holdOrRejected = reader.IsDBNull(3) ? 0 : reader.GetInt32(3);
            pendingAmount = reader.IsDBNull(4) ? 0m : Convert.ToDecimal(reader.GetValue(4));
        }

        return new
        {
            vendorId,
            vendorName = vendorName ?? string.Empty,
            summary = new
            {
                totalInvoicesSubmitted = total,
                pendingProcurementApproval = pending,
                pendingGoodsReceiptVerification = pending,
                pendingAccountsProcessing = 0,
                approvedInvoices = approved,
                invoicesOnHoldOrRejected = holdOrRejected,
                totalOutstandingAmount = pendingAmount,
                paymentsCompleted = approved
            }
        };
    }

    public async Task<object?> GetVendorProfileAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string vendorSql = """
            SELECT TOP 1
                Vendor_ID, Vendor_Name, Vendor_Address, Contact_Person, Mobile_No, Email_ID,
                PAN, GSTIN, MSME_Classification, Udyam_Registration_Number, MSME_Category, Status
            FROM dbo.K_Vendors
            WHERE Vendor_ID = @VendorId;
            """;

        await using var cmd = new SqlCommand(vendorSql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        var profile = new
        {
            vendorId = r.GetInt32(0),
            vendorName = r.IsDBNull(1) ? "" : r.GetString(1),
            address = r.IsDBNull(2) ? null : r.GetString(2),
            contactPerson = r.IsDBNull(3) ? null : r.GetString(3),
            mobile = r.IsDBNull(4) ? null : r.GetString(4),
            email = r.IsDBNull(5) ? null : r.GetString(5),
            pan = r.IsDBNull(6) ? null : r.GetString(6),
            gstin = r.IsDBNull(7) ? null : r.GetString(7),
            msmeClassification = r.IsDBNull(8) ? null : r.GetString(8),
            udyamNumber = r.IsDBNull(9) ? null : r.GetString(9),
            msmeCategory = r.IsDBNull(10) ? null : r.GetString(10),
            status = r.IsDBNull(11) ? "Active" : r.GetString(11)
        };
        await r.CloseAsync();

        string? bankBeneficiary = null, accountMasked = null, ifsc = null;
        const string bankSql = """
            SELECT TOP 1 Beneficiary_Name, Account_Number, IFSC_Code
            FROM dbo.K_Vendor_Bank_Accounts
            WHERE Vendor_ID = @VendorId
            ORDER BY IsPrimary DESC, Vendor_Bank_ID DESC;
            """;
        await using var bankCmd = new SqlCommand(bankSql, conn);
        bankCmd.Parameters.AddWithValue("@VendorId", vendorId);
        await using var br = await bankCmd.ExecuteReaderAsync(ct);
        if (await br.ReadAsync(ct))
        {
            bankBeneficiary = br.IsDBNull(0) ? null : br.GetString(0);
            var rawAcct = br.IsDBNull(1) ? null : br.GetString(1);
            if (!string.IsNullOrEmpty(rawAcct) && rawAcct.Length > 4)
                accountMasked = new string('X', rawAcct.Length - 4) + rawAcct[^4..];
            else
                accountMasked = rawAcct;
            ifsc = br.IsDBNull(2) ? null : br.GetString(2);
        }

        return new
        {
            profile.vendorId,
            profile.vendorName,
            profile.address,
            profile.contactPerson,
            profile.mobile,
            profile.email,
            profile.pan,
            profile.gstin,
            profile.msmeClassification,
            profile.udyamNumber,
            profile.msmeCategory,
            profile.status,
            bankBeneficiary,
            accountNumberMasked = accountMasked,
            ifscCode = ifsc
        };
    }

    public async Task<IReadOnlyList<VendorOutletDto>> GetAuthorisedOutletsAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT DISTINCT o.Outlet_ID, o.Outlet_Name, o.Short_Code, o.City_Name
            FROM dbo.K_Vendor_Outlet_Mapping m
            INNER JOIN dbo.Outlets o ON o.Outlet_ID = m.Outlet_ID
            WHERE m.Vendor_ID = @VendorId
              AND ISNULL(o.Outlet_Disabled, 0) = 0
            ORDER BY o.Outlet_Name;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorOutletDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorOutletDto(
                r.GetInt32(0),
                r.IsDBNull(1) ? $"Outlet #{r.GetInt32(0)}" : r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3)));
        }
        return list;
    }

    public async Task<IReadOnlyList<VendorIndentDto>> GetAvailableIndentsAsync(
        int vendorId,
        int? outletId,
        CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT TOP 50
                i.RMIndent_ID,
                i.Outlet_ID,
                ISNULL(o.Outlet_Name, CONCAT('Outlet #', i.Outlet_ID)) AS Outlet_Name,
                i.Date_Time,
                i.Remarks,
                it.RM_ID,
                ISNULL(rm.RM_Code, CAST(it.RM_ID AS varchar(20))) AS RM_Code,
                ISNULL(rm.RM_Name, CONCAT('Material #', it.RM_ID)) AS RM_Name,
                ISNULL(it.Required_Quantity, 0) AS Required_Quantity,
                COALESCE(vorp.Unit_Price, vrm.RM_Price, rm.Unit_Price, 0) AS ApprovedRate,
                ISNULL(rm.Tax_Percent, 0) AS Tax_Percent,
                ISNULL(u.RM_Unit, 'Unit') AS Uom,
                ISNULL((
                    SELECT SUM(ISNULL(p.Quantity, 0))
                    FROM dbo.K_Purchases p
                    INNER JOIN dbo.K_Purchase_Vouchers pv ON pv.Purchase_Voucher_ID = p.Purchase_Voucher_ID
                    WHERE pv.PO_ID = i.RMIndent_ID
                      AND pv.Vendor_ID = @VendorId
                      AND ISNULL(pv.isReturn, 0) = 0
                      AND p.RM_ID = it.RM_ID
                ), 0) AS SuppliedQty
            FROM dbo.K_Outlet_RMIndents i
            INNER JOIN dbo.K_Vendor_Outlet_Mapping vom
                ON vom.Outlet_ID = i.Outlet_ID AND vom.Vendor_ID = @VendorId
            INNER JOIN dbo.K_Outlet_RMIndentItems it
                ON it.RMIndent_ID = i.RMIndent_ID
            LEFT JOIN dbo.Outlets o
                ON o.Outlet_ID = i.Outlet_ID
            LEFT JOIN dbo.K_RawMaterials_Master rm
                ON rm.RM_ID = it.RM_ID
            LEFT JOIN dbo.K_Master_RM_Unit u
                ON u.RM_UNIT_ID = COALESCE(rm.Purchase_RM_Unit_ID, rm.RM_Unit_ID)
            LEFT JOIN dbo.K_Vendor_Outlet_RM_Price vorp
                ON vorp.Vendor_ID = @VendorId AND vorp.Outlet_ID = i.Outlet_ID AND vorp.RM_ID = it.RM_ID AND ISNULL(vorp.Status, 1) = 1
            LEFT JOIN dbo.K_Vendor_RM_Mapping vrm
                ON vrm.Vendor_ID = @VendorId AND vrm.RM_ID = it.RM_ID
            WHERE (@OutletId IS NULL OR i.Outlet_ID = @OutletId)
              AND ISNULL(it.Required_Quantity, 0) > 0
            ORDER BY i.RMIndent_ID DESC, it.RMIndentItems_ID ASC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);

        var grouped = new Dictionary<int, (VendorIndentDto Header, List<VendorIndentSkuDto> Items, decimal TotalSupplied)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var indentId = r.GetInt32(0);
            var reqQty = Convert.ToDecimal(r.GetValue(8));
            var suppliedQty = Convert.ToDecimal(r.GetValue(12));
            var pendingQty = Math.Max(0m, reqQty - suppliedQty);

            if (!grouped.TryGetValue(indentId, out var entry))
            {
                var items = new List<VendorIndentSkuDto>();
                var header = new VendorIndentDto(
                    indentId,
                    r.GetInt32(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    items,
                    "Open");
                entry = (header, items, 0m);
                grouped[indentId] = entry;
            }

            entry.Items.Add(new VendorIndentSkuDto(
                r.GetInt32(5),
                r.GetString(6),
                r.GetString(7),
                reqQty,
                Convert.ToDecimal(r.GetValue(9)),
                Convert.ToDecimal(r.GetValue(10)),
                r.GetString(11),
                pendingQty));

            grouped[indentId] = (entry.Header, entry.Items, entry.TotalSupplied + suppliedQty);
        }

        return grouped.Values.Select(x =>
        {
            var allDone = x.Items.Count > 0 && x.Items.All(i => i.PendingQty <= 0m);
            var status = allDone ? "Completed" : (x.TotalSupplied > 0m ? "Partially Supplied" : "Open");
            return x.Header with { IndentStatus = status };
        }).ToList();
    }

    public async Task<PagedResult<VendorIndentDto>> GetAvailableIndentsPagedAsync(
        int vendorId,
        int? outletId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string countSql = """
            SELECT COUNT(*)
            FROM dbo.K_Outlet_RMIndents i
            INNER JOIN dbo.K_Vendor_Outlet_Mapping vom
                ON vom.Outlet_ID = i.Outlet_ID AND vom.Vendor_ID = @VendorId
            WHERE (@OutletId IS NULL OR i.Outlet_ID = @OutletId)
              AND EXISTS (
                  SELECT 1
                  FROM dbo.K_Outlet_RMIndentItems it
                  WHERE it.RMIndent_ID = i.RMIndent_ID
                    AND ISNULL(it.Required_Quantity, 0) > 0
              );
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorIndentDto>(), 0, p, ps);

        const string sql = """
            ;WITH PagedIndents AS (
                SELECT i.RMIndent_ID
                FROM dbo.K_Outlet_RMIndents i
                INNER JOIN dbo.K_Vendor_Outlet_Mapping vom
                    ON vom.Outlet_ID = i.Outlet_ID AND vom.Vendor_ID = @VendorId
                WHERE (@OutletId IS NULL OR i.Outlet_ID = @OutletId)
                  AND EXISTS (
                      SELECT 1
                      FROM dbo.K_Outlet_RMIndentItems it
                      WHERE it.RMIndent_ID = i.RMIndent_ID
                        AND ISNULL(it.Required_Quantity, 0) > 0
                  )
                ORDER BY i.RMIndent_ID DESC
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            )
            SELECT
                i.RMIndent_ID,
                i.Outlet_ID,
                ISNULL(o.Outlet_Name, CONCAT('Outlet #', i.Outlet_ID)) AS Outlet_Name,
                i.Date_Time,
                i.Remarks,
                it.RM_ID,
                ISNULL(rm.RM_Code, CAST(it.RM_ID AS varchar(20))) AS RM_Code,
                ISNULL(rm.RM_Name, CONCAT('Material #', it.RM_ID)) AS RM_Name,
                ISNULL(it.Required_Quantity, 0) AS Required_Quantity,
                COALESCE(vorp.Unit_Price, vrm.RM_Price, rm.Unit_Price, 0) AS ApprovedRate,
                ISNULL(rm.Tax_Percent, 0) AS Tax_Percent,
                ISNULL(u.RM_Unit, 'Unit') AS Uom,
                ISNULL((
                    SELECT SUM(ISNULL(p.Quantity, 0))
                    FROM dbo.K_Purchases p
                    INNER JOIN dbo.K_Purchase_Vouchers pv ON pv.Purchase_Voucher_ID = p.Purchase_Voucher_ID
                    WHERE pv.PO_ID = i.RMIndent_ID
                      AND pv.Vendor_ID = @VendorId
                      AND ISNULL(pv.isReturn, 0) = 0
                      AND p.RM_ID = it.RM_ID
                ), 0) AS SuppliedQty
            FROM PagedIndents pi
            INNER JOIN dbo.K_Outlet_RMIndents i ON i.RMIndent_ID = pi.RMIndent_ID
            INNER JOIN dbo.K_Outlet_RMIndentItems it ON it.RMIndent_ID = i.RMIndent_ID
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = i.Outlet_ID
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = it.RM_ID
            LEFT JOIN dbo.K_Master_RM_Unit u ON u.RM_UNIT_ID = COALESCE(rm.Purchase_RM_Unit_ID, rm.RM_Unit_ID)
            LEFT JOIN dbo.K_Vendor_Outlet_RM_Price vorp
                ON vorp.Vendor_ID = @VendorId AND vorp.Outlet_ID = i.Outlet_ID AND vorp.RM_ID = it.RM_ID AND ISNULL(vorp.Status, 1) = 1
            LEFT JOIN dbo.K_Vendor_RM_Mapping vrm
                ON vrm.Vendor_ID = @VendorId AND vrm.RM_ID = it.RM_ID
            WHERE ISNULL(it.Required_Quantity, 0) > 0
            ORDER BY i.RMIndent_ID DESC, it.RMIndentItems_ID ASC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var grouped = new Dictionary<int, (VendorIndentDto Header, List<VendorIndentSkuDto> Items, decimal TotalSupplied)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var indentId = r.GetInt32(0);
            var reqQty = Convert.ToDecimal(r.GetValue(8));
            var suppliedQty = Convert.ToDecimal(r.GetValue(12));
            var pendingQty = Math.Max(0m, reqQty - suppliedQty);

            if (!grouped.TryGetValue(indentId, out var entry))
            {
                var items = new List<VendorIndentSkuDto>();
                var header = new VendorIndentDto(
                    indentId,
                    r.GetInt32(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    items,
                    "Open");
                entry = (header, items, 0m);
                grouped[indentId] = entry;
            }

            entry.Items.Add(new VendorIndentSkuDto(
                r.GetInt32(5),
                r.GetString(6),
                r.GetString(7),
                reqQty,
                Convert.ToDecimal(r.GetValue(9)),
                Convert.ToDecimal(r.GetValue(10)),
                r.GetString(11),
                pendingQty));

            grouped[indentId] = (entry.Header, entry.Items, entry.TotalSupplied + suppliedQty);
        }

        var itemsList = grouped.Values.Select(x =>
        {
            var allDone = x.Items.Count > 0 && x.Items.All(i => i.PendingQty <= 0m);
            var status = allDone ? "Completed" : (x.TotalSupplied > 0m ? "Partially Supplied" : "Open");
            return x.Header with { IndentStatus = status };
        }).ToList();

        return BuildPagedResult(itemsList, totalCount, p, ps);
    }

    public async Task<VendorSyncResultDto> SyncFromErpAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        return await SyncPaymentsFromErpInternalAsync(conn, vendorId, ct);
    }

    private static async Task<VendorSyncResultDto> SyncPaymentsFromErpInternalAsync(
        SqlConnection conn,
        int vendorId,
        CancellationToken ct)
    {
        int syncedPayments = 0;

        const string erpSql = """
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) AS Total_Price,
                ISNULL(pv.InvoiceReceipt_value, 0) AS PaidAmount,
                pv.Remarks,
                pv.CreatedAt,
                pv.ModifiedBy,
                pv.ModifiedAt
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
              AND ISNULL(pv.InvoiceReceipt_value, 0) > 0
            ORDER BY pv.Purchase_Voucher_ID;
            """;

        var vouchers = new List<(
            long VoucherId, string VoucherNo, int? OutletId, string OutletName,
            decimal TotalPrice, decimal ErpPaid, string? Remarks,
            DateTime? CreatedAt, string? ModifiedBy, DateTime? ModifiedAt)>();

        await using (var cmd = new SqlCommand(erpSql, conn))
        {
            cmd.Parameters.AddWithValue("@VendorId", vendorId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                vouchers.Add((
                    r.GetInt64(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetInt32(2),
                    r.GetString(3),
                    Convert.ToDecimal(r.GetValue(4)),
                    Convert.ToDecimal(r.GetValue(5)),
                    r.IsDBNull(6) ? null : r.GetString(6),
                    r.IsDBNull(7) ? null : r.GetDateTime(7),
                    r.IsDBNull(8) ? null : r.GetString(8),
                    r.IsDBNull(9) ? null : r.GetDateTime(9)));
            }
        }

        foreach (var v in vouchers)
        {
            decimal ledgerPaid = 0m;
            await using (var sumCmd = new SqlCommand(
                "SELECT ISNULL(SUM(PaidAmount), 0) FROM dbo.VC_Vendor_Payments WHERE PurchaseVoucherId = @VoucherId AND VendorId = @VendorId;",
                conn))
            {
                sumCmd.Parameters.AddWithValue("@VoucherId", v.VoucherId);
                sumCmd.Parameters.AddWithValue("@VendorId", vendorId);
                ledgerPaid = Convert.ToDecimal(await sumCmd.ExecuteScalarAsync(ct));
            }

            var diff = v.ErpPaid - ledgerPaid;
            if (diff > 0.009m)
            {
                var payType = DeterminePaymentType(v.TotalPrice, v.ErpPaid);
                const string insPaySql = """
                    INSERT INTO dbo.VC_Vendor_Payments
                    (
                        PurchaseVoucherId, VendorId, BrandId, BrandName,
                        VoucherNo, OutletId, OutletName, InvoiceAmount,
                        PaidAmount, PaymentType, PaymentSource, ReferenceNo,
                        PaymentDate, Remarks, SourceSystem, CreatedBy, CreatedAtUtc
                    )
                    VALUES
                    (
                        @VoucherId, @VendorId, NULL, NULL,
                        @VoucherNo, @OutletId, @OutletName, @InvoiceAmount,
                        @PaidAmount, @PaymentType, N'ERP Sync', NULL,
                        @PaymentDate, @Remarks, N'ERP Sync', @CreatedBy, SYSUTCDATETIME()
                    );
                    """;
                await using var payCmd = new SqlCommand(insPaySql, conn);
                payCmd.Parameters.AddWithValue("@VoucherId", v.VoucherId);
                payCmd.Parameters.AddWithValue("@VendorId", vendorId);
                payCmd.Parameters.AddWithValue("@VoucherNo", v.VoucherNo);
                payCmd.Parameters.AddWithValue("@OutletId", (object?)v.OutletId ?? DBNull.Value);
                payCmd.Parameters.AddWithValue("@OutletName", v.OutletName);
                payCmd.Parameters.AddWithValue("@InvoiceAmount", v.TotalPrice);
                payCmd.Parameters.AddWithValue("@PaidAmount", diff);
                payCmd.Parameters.AddWithValue("@PaymentType", payType);
                payCmd.Parameters.AddWithValue("@PaymentDate", v.ModifiedAt ?? v.CreatedAt ?? DateTime.UtcNow);
                payCmd.Parameters.AddWithValue("@Remarks", (object?)v.Remarks ?? DBNull.Value);
                payCmd.Parameters.AddWithValue("@CreatedBy", v.ModifiedBy ?? "ERP");
                await payCmd.ExecuteNonQueryAsync(ct);
                syncedPayments++;
            }
        }

        return new VendorSyncResultDto(0, 0, syncedPayments, DateTime.UtcNow);
    }

    public async Task<IReadOnlyList<VendorInvoiceDto>> GetInvoicesAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                pv.Purchase_Date,
                pv.Invoice_Date,
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                pv.PO_ID,
                ISNULL(pv.Invoice_Value, 0) AS Invoice_Value,
                ISNULL(pv.Total_Price, 0) AS Total_Price,
                ISNULL(pv.Head_Verified, 0) AS Head_Verified,
                ISNULL(pv.isReturn, 0) AS IsReturn,
                pv.Verified_By,
                pv.Verified_DateTime,
                pv.Remarks,
                pv.File1_URL,
                pv.CreatedAt
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
            ORDER BY pv.Purchase_Voucher_ID DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorInvoiceDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var headVerified = r.GetInt32(9);
            var isReturn = r.GetInt32(10);
            var status = isReturn == 1
                ? "Returned to Vendor"
                : headVerified == 1
                    ? "Approved"
                    : "Pending Verification";

            list.Add(new VendorInvoiceDto(
                r.GetInt64(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetDateTime(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetInt32(4),
                r.GetString(5),
                r.IsDBNull(6) ? null : r.GetInt32(6),
                Convert.ToDecimal(r.GetValue(7)),
                Convert.ToDecimal(r.GetValue(8)),
                status,
                r.IsDBNull(11) ? null : r.GetString(11),
                r.IsDBNull(12) ? null : r.GetDateTime(12),
                r.IsDBNull(13) ? null : r.GetString(13),
                r.IsDBNull(14) ? null : r.GetString(14),
                r.IsDBNull(15) ? null : r.GetDateTime(15)));
        }
        return list;
    }

    public async Task<PagedResult<VendorInvoiceDto>> GetInvoicesPagedAsync(
        int vendorId,
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        var searchLike = BuildSearchLike(search);
        var normalizedStatus = string.IsNullOrWhiteSpace(status) || status.Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? null
            : status.Trim();

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string whereClause = """
            WHERE pv.Vendor_ID = @VendorId
              AND (
                  @SearchLike IS NULL
                  OR ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) LIKE @SearchLike
                  OR ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) LIKE @SearchLike
              )
              AND (
                  @Status IS NULL
                  OR (@Status = 'Returned to Vendor' AND ISNULL(pv.isReturn, 0) = 1)
                  OR (@Status = 'Approved' AND ISNULL(pv.isReturn, 0) = 0 AND ISNULL(pv.Head_Verified, 0) = 1)
                  OR (@Status = 'Pending Verification' AND ISNULL(pv.isReturn, 0) = 0 AND ISNULL(pv.Head_Verified, 0) = 0)
              )
            """;

        var countSql = $"""
            SELECT COUNT(*)
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            {whereClause};
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            countCmd.Parameters.AddWithValue("@Status", (object?)normalizedStatus ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorInvoiceDto>(), 0, p, ps);

        var sql = $"""
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                pv.Purchase_Date,
                pv.Invoice_Date,
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                pv.PO_ID,
                ISNULL(pv.Invoice_Value, 0) AS Invoice_Value,
                ISNULL(pv.Total_Price, 0) AS Total_Price,
                ISNULL(pv.Head_Verified, 0) AS Head_Verified,
                ISNULL(pv.isReturn, 0) AS IsReturn,
                pv.Verified_By,
                pv.Verified_DateTime,
                pv.Remarks,
                pv.File1_URL,
                pv.CreatedAt
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            {whereClause}
            ORDER BY pv.Purchase_Voucher_ID DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Status", (object?)normalizedStatus ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var list = new List<VendorInvoiceDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var headVerified = r.GetInt32(9);
            var isReturn = r.GetInt32(10);
            var invStatus = isReturn == 1
                ? "Returned to Vendor"
                : headVerified == 1
                    ? "Approved"
                    : "Pending Verification";

            list.Add(new VendorInvoiceDto(
                r.GetInt64(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetDateTime(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetInt32(4),
                r.GetString(5),
                r.IsDBNull(6) ? null : r.GetInt32(6),
                Convert.ToDecimal(r.GetValue(7)),
                Convert.ToDecimal(r.GetValue(8)),
                invStatus,
                r.IsDBNull(11) ? null : r.GetString(11),
                r.IsDBNull(12) ? null : r.GetDateTime(12),
                r.IsDBNull(13) ? null : r.GetString(13),
                r.IsDBNull(14) ? null : r.GetString(14),
                r.IsDBNull(15) ? null : r.GetDateTime(15)));
        }

        return BuildPagedResult(list, totalCount, p, ps);
    }

    public async Task<VendorInvoiceDetailDto?> GetInvoiceDetailAsync(
        int vendorId,
        long purchaseVoucherId,
        CancellationToken ct)
    {
        var headers = await GetInvoicesAsync(vendorId, ct);
        var header = headers.FirstOrDefault(h => h.PurchaseVoucherId == purchaseVoucherId);
        if (header is null) return null;

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string linesSql = """
            SELECT
                p.Purchase_ID,
                p.RM_ID,
                ISNULL(rm.RM_Code, CAST(p.RM_ID AS varchar(20))) AS RM_Code,
                ISNULL(rm.RM_Name, CONCAT('Material #', p.RM_ID)) AS RM_Name,
                ISNULL(p.Quantity, 0) AS Quantity,
                ISNULL(p.Unit_Price, 0) AS Unit_Price,
                ISNULL(p.Price, 0) AS Price,
                ISNULL(p.Tax, 0) AS Tax,
                ISNULL(p.Total, 0) AS Total
            FROM dbo.K_Purchases p
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = p.RM_ID
            WHERE p.Purchase_Voucher_ID = @VoucherId
            ORDER BY p.Purchase_ID;
            """;

        await using var cmd = new SqlCommand(linesSql, conn);
        cmd.Parameters.AddWithValue("@VoucherId", purchaseVoucherId);
        var lines = new List<VendorInvoiceLineDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            lines.Add(new VendorInvoiceLineDto(
                r.GetInt64(0),
                r.GetInt32(1),
                r.GetString(2),
                r.GetString(3),
                Convert.ToDecimal(r.GetValue(4)),
                Convert.ToDecimal(r.GetValue(5)),
                Convert.ToDecimal(r.GetValue(6)),
                Convert.ToDecimal(r.GetValue(7)),
                Convert.ToDecimal(r.GetValue(8))));
        }

        return new VendorInvoiceDetailDto(header, lines);
    }

    public async Task<IReadOnlyList<VendorGrnStatusDto>> GetGrnStatusAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT TOP 100
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                pv.Purchase_Date,
                ISNULL(pv.Head_Verified, 0) AS Head_Verified,
                pv.Verified_By,
                pv.Verified_DateTime,
                (SELECT COUNT(*) FROM dbo.K_GRN_Documents d WHERE d.Purchase_Voucher_ID = pv.Purchase_Voucher_ID) AS DocCount,
                pv.Remarks
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
            ORDER BY pv.Purchase_Voucher_ID DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorGrnStatusDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var verified = r.GetInt32(4) == 1;
            list.Add(new VendorGrnStatusDto(
                r.GetInt64(0),
                r.GetString(1),
                r.GetString(2),
                r.IsDBNull(3) ? null : r.GetDateTime(3),
                verified ? "Verified" : "Pending",
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6),
                r.GetInt32(7),
                r.IsDBNull(8) ? null : r.GetString(8)));
        }
        return list;
    }

    public async Task<PagedResult<VendorGrnStatusDto>> GetGrnStatusPagedAsync(
        int vendorId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string countSql = """
            SELECT COUNT(*)
            FROM dbo.K_Purchase_Vouchers pv
            WHERE pv.Vendor_ID = @VendorId;
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorGrnStatusDto>(), 0, p, ps);

        const string sql = """
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                pv.Purchase_Date,
                ISNULL(pv.Head_Verified, 0) AS Head_Verified,
                pv.Verified_By,
                pv.Verified_DateTime,
                (SELECT COUNT(*) FROM dbo.K_GRN_Documents d WHERE d.Purchase_Voucher_ID = pv.Purchase_Voucher_ID) AS DocCount,
                pv.Remarks
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
            ORDER BY pv.Purchase_Voucher_ID DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var list = new List<VendorGrnStatusDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var verified = r.GetInt32(4) == 1;
            list.Add(new VendorGrnStatusDto(
                r.GetInt64(0),
                r.GetString(1),
                r.GetString(2),
                r.IsDBNull(3) ? null : r.GetDateTime(3),
                verified ? "Verified" : "Pending",
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6),
                r.GetInt32(7),
                r.IsDBNull(8) ? null : r.GetString(8)));
        }

        return BuildPagedResult(list, totalCount, p, ps);
    }

    public async Task<IReadOnlyList<VendorDocumentDto>> GetDocumentsAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT 'Vendor Master' AS Source, CAST(Document_ID AS bigint) AS Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, CAST(NULL AS bigint) AS Purchase_Voucher_ID
            FROM dbo.K_Vendor_Documents
            WHERE Vendor_ID = @VendorId
            UNION ALL
            SELECT 'GRN' AS Source, Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, Purchase_Voucher_ID
            FROM dbo.K_GRN_Documents
            WHERE Vendor_ID = @VendorId
            ORDER BY CreatedAt DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorDocumentDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorDocumentDto(
                r.GetString(0),
                r.GetInt64(1),
                r.IsDBNull(2) ? "Document" : r.GetString(2),
                r.IsDBNull(3) ? "-" : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.IsDBNull(5) ? null : r.GetInt64(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6),
                r.IsDBNull(7) ? null : r.GetInt64(7)));
        }
        return list;
    }

    public async Task<PagedResult<VendorDocumentDto>> GetDocumentsPagedAsync(
        int vendorId,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        var searchLike = BuildSearchLike(search);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string cte = """
            ;WITH AllDocs AS (
                SELECT 'Vendor Master' AS Source, CAST(Document_ID AS bigint) AS Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, CAST(NULL AS bigint) AS Purchase_Voucher_ID
                FROM dbo.K_Vendor_Documents
                WHERE Vendor_ID = @VendorId
                UNION ALL
                SELECT 'GRN' AS Source, Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, Purchase_Voucher_ID
                FROM dbo.K_GRN_Documents
                WHERE Vendor_ID = @VendorId
            ),
            FilteredDocs AS (
                SELECT Source, Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, Purchase_Voucher_ID
                FROM AllDocs
                WHERE @SearchLike IS NULL
                   OR ISNULL(FileName, '-') LIKE @SearchLike
                   OR ISNULL(DocumentType, 'Document') LIKE @SearchLike
                   OR Source LIKE @SearchLike
            )
            """;

        var countSql = $"""
            {cte}
            SELECT COUNT(*) FROM FilteredDocs;
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorDocumentDto>(), 0, p, ps);

        var sql = $"""
            {cte}
            SELECT Source, Document_ID, DocumentType, FileName, MimeType, SizeBytes, CreatedAt, Purchase_Voucher_ID
            FROM FilteredDocs
            ORDER BY CreatedAt DESC, Document_ID DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var list = new List<VendorDocumentDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorDocumentDto(
                r.GetString(0),
                r.GetInt64(1),
                r.IsDBNull(2) ? "Document" : r.GetString(2),
                r.IsDBNull(3) ? "-" : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.IsDBNull(5) ? null : r.GetInt64(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6),
                r.IsDBNull(7) ? null : r.GetInt64(7)));
        }

        return BuildPagedResult(list, totalCount, p, ps);
    }

    public async Task<(bool Success, string? Error, long? PurchaseVoucherId)> CreateInvoiceAsync(
        int vendorId,
        string actorEmail,
        CreateVendorInvoiceRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.VoucherNo) || req.Items is null || req.Items.Count == 0)
            return (false, "Invoice number and at least one item are required.", null);

        var serverToday = DateTime.Today;
        if (!string.IsNullOrWhiteSpace(req.InvoiceDate))
        {
            if (!DateTime.TryParse(req.InvoiceDate.Trim(), out var parsedInvoiceDate) || parsedInvoiceDate.Date != serverToday)
                return (false, $"Invoice date must be today's date ({serverToday:dd-MM-yyyy}).", null);
        }

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        // 1. Validate vendor is active in dbo.K_Vendors
        await using (var vCmd = new SqlCommand("SELECT Status FROM dbo.K_Vendors WHERE Vendor_ID = @VendorId;", conn))
        {
            vCmd.Parameters.AddWithValue("@VendorId", vendorId);
            var statusObj = await vCmd.ExecuteScalarAsync(ct);
            if (statusObj is null || statusObj == DBNull.Value)
                return (false, "Vendor profile not found.", null);
            var status = statusObj.ToString() ?? "";
            if (!status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                return (false, $"Vendor account status is '{status}', must be Active.", null);
        }

        // 2. Validate outlet is authorised for this vendor
        await using (var oCmd = new SqlCommand(
            "SELECT COUNT(1) FROM dbo.K_Vendor_Outlet_Mapping WHERE Vendor_ID = @VendorId AND Outlet_ID = @OutletId;", conn))
        {
            oCmd.Parameters.AddWithValue("@VendorId", vendorId);
            oCmd.Parameters.AddWithValue("@OutletId", req.OutletId);
            var count = Convert.ToInt32(await oCmd.ExecuteScalarAsync(ct));
            if (count == 0)
                return (false, "Selected outlet is not authorised for this vendor.", null);
        }

        // 3. Validate duplicate Voucher_No for same Vendor_ID
        await using (var dCmd = new SqlCommand(
            "SELECT COUNT(1) FROM dbo.K_Purchase_Vouchers WHERE Vendor_ID = @VendorId AND Voucher_No = @VoucherNo;", conn))
        {
            dCmd.Parameters.AddWithValue("@VendorId", vendorId);
            dCmd.Parameters.AddWithValue("@VoucherNo", req.VoucherNo.Trim());
            var dup = Convert.ToInt32(await dCmd.ExecuteScalarAsync(ct));
            if (dup > 0)
                return (false, $"Invoice number '{req.VoucherNo.Trim()}' is already submitted for your vendor account.", null);
        }

        // 4. Validate SKU is mapped to vendor/outlet and has an approved rate
        foreach (var item in req.Items)
        {
            await using var skuCmd = new SqlCommand("""
                SELECT
                    (SELECT COUNT(1) FROM dbo.K_Vendor_RM_Mapping WHERE Vendor_ID = @VendorId AND RM_ID = @RmId) +
                    (SELECT COUNT(1) FROM dbo.K_Vendor_Outlet_RM_Price WHERE Vendor_ID = @VendorId AND Outlet_ID = @OutletId AND RM_ID = @RmId AND ISNULL(Status, 1) = 1) AS MappingCount,
                    COALESCE(
                        (SELECT TOP 1 Unit_Price FROM dbo.K_Vendor_Outlet_RM_Price WHERE Vendor_ID = @VendorId AND Outlet_ID = @OutletId AND RM_ID = @RmId AND ISNULL(Status, 1) = 1),
                        (SELECT TOP 1 RM_Price FROM dbo.K_Vendor_RM_Mapping WHERE Vendor_ID = @VendorId AND RM_ID = @RmId),
                        (SELECT TOP 1 Unit_Price FROM dbo.K_RawMaterials_Master WHERE RM_ID = @RmId),
                        0
                    ) AS ApprovedRate;
                """, conn);
            skuCmd.Parameters.AddWithValue("@VendorId", vendorId);
            skuCmd.Parameters.AddWithValue("@OutletId", req.OutletId);
            skuCmd.Parameters.AddWithValue("@RmId", item.RmId);

            await using var sr = await skuCmd.ExecuteReaderAsync(ct);
            if (await sr.ReadAsync(ct))
            {
                var mapCount = sr.GetInt32(0);
                var approvedRate = Convert.ToDecimal(sr.GetValue(1));
                if (mapCount == 0 && !req.PoId.HasValue)
                    return (false, $"SKU #{item.RmId} is not mapped to your vendor account and selected outlet.", null);
                if (approvedRate <= 0m && item.UnitPrice <= 0m)
                    return (false, $"Approved SKU rate does not exist for SKU #{item.RmId}.", null);
            }
        }

        // 5. Validate Indent / PO belongs to selected outlet and quantity does not exceed pending indent qty
        if (req.PoId.HasValue)
        {
            await using var indentCheckCmd = new SqlCommand("""
                SELECT
                    (SELECT COUNT(1) FROM dbo.K_Outlet_RMIndents WHERE RMIndent_ID = @Id AND Outlet_ID = @OutletId) AS IndentMatch,
                    (SELECT COUNT(1) FROM dbo.K_Purchase_Orders WHERE PO_ID = @Id AND Vendor_ID = @VendorId AND (PO_Outlet_ID IS NULL OR PO_Outlet_ID = @OutletId)) AS PoMatch;
                """, conn);
            indentCheckCmd.Parameters.AddWithValue("@Id", req.PoId.Value);
            indentCheckCmd.Parameters.AddWithValue("@OutletId", req.OutletId);
            indentCheckCmd.Parameters.AddWithValue("@VendorId", vendorId);

            int indentMatch = 0, poMatch = 0;
            await using (var icr = await indentCheckCmd.ExecuteReaderAsync(ct))
            {
                if (await icr.ReadAsync(ct))
                {
                    indentMatch = icr.GetInt32(0);
                    poMatch = icr.GetInt32(1);
                }
            }

            if (indentMatch == 0 && poMatch == 0)
                return (false, "Selected Indent / PO ID is invalid or does not belong to the selected outlet.", null);

            if (indentMatch > 0 && !req.AllowQtyException)
            {
                foreach (var item in req.Items)
                {
                    await using var qtyCmd = new SqlCommand("""
                        SELECT
                            ISNULL((SELECT TOP 1 Required_Quantity FROM dbo.K_Outlet_RMIndentItems WHERE RMIndent_ID = @IndentId AND RM_ID = @RmId), 0) AS ReqQty,
                            ISNULL((
                                SELECT SUM(ISNULL(p.Quantity, 0))
                                FROM dbo.K_Purchases p
                                INNER JOIN dbo.K_Purchase_Vouchers pv ON pv.Purchase_Voucher_ID = p.Purchase_Voucher_ID
                                WHERE pv.PO_ID = @IndentId AND pv.Vendor_ID = @VendorId AND ISNULL(pv.isReturn, 0) = 0 AND p.RM_ID = @RmId
                            ), 0) AS SuppliedQty;
                        """, conn);
                    qtyCmd.Parameters.AddWithValue("@IndentId", req.PoId.Value);
                    qtyCmd.Parameters.AddWithValue("@RmId", item.RmId);
                    qtyCmd.Parameters.AddWithValue("@VendorId", vendorId);
                    await using var qr = await qtyCmd.ExecuteReaderAsync(ct);
                    if (await qr.ReadAsync(ct))
                    {
                        var reqQty = Convert.ToDecimal(qr.GetValue(0));
                        var supQty = Convert.ToDecimal(qr.GetValue(1));
                        var pending = Math.Max(0m, reqQty - supQty);
                        if (item.Quantity > pending)
                            return (false, $"Entered quantity ({item.Quantity:0.##}) for SKU #{item.RmId} exceeds pending indent quantity ({pending:0.##}).", null);
                    }
                }
            }
        }

        decimal totalPrice = 0m;
        foreach (var item in req.Items)
        {
            if (item.Quantity <= 0 || item.UnitPrice < 0)
                return (false, "Item quantity must be greater than zero.", null);
            var lineTaxable = item.Quantity * item.UnitPrice;
            var lineTax = lineTaxable * item.TaxPercent / 100m;
            totalPrice += lineTaxable + lineTax;
        }

        // Check for price increase against PO rates (if linked to a PO)
        var finalRemarks = req.Remarks?.Trim();
        if (req.PoId.HasValue)
        {
            var poRates = new Dictionary<int, decimal>();
            await using (var rCmd = new SqlCommand(
                "SELECT RM_ID, ISNULL(Rate, 0) FROM dbo.K_Purchase_Order_Items WHERE PO_ID = @PoId;", conn))
            {
                rCmd.Parameters.AddWithValue("@PoId", req.PoId.Value);
                await using var rr = await rCmd.ExecuteReaderAsync(ct);
                while (await rr.ReadAsync(ct))
                {
                    if (!rr.IsDBNull(0))
                        poRates[rr.GetInt32(0)] = Convert.ToDecimal(rr.GetValue(1));
                }
            }

            var priceChanges = new List<string>();
            foreach (var item in req.Items)
            {
                if (poRates.TryGetValue(item.RmId, out var poRate) && item.UnitPrice > poRate)
                {
                    priceChanges.Add($"RM#{item.RmId}: Rs.{poRate:0.##} -> Rs.{item.UnitPrice:0.##}");
                }
            }

            if (priceChanges.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(req.PriceVarianceReason))
                {
                    return (false, "Please provide a reason for the price increase.", null);
                }

                var varianceNote = $"[Price Increase: {string.Join(", ", priceChanges)} | Reason: {req.PriceVarianceReason.Trim()}]";
                finalRemarks = string.IsNullOrWhiteSpace(finalRemarks)
                    ? varianceNote
                    : $"{finalRemarks} {varianceNote}";
            }
        }

        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            const string insertHeaderSql = """
                DECLARE @InsertedVoucherIds TABLE (Purchase_Voucher_ID BIGINT);
                INSERT INTO dbo.K_Purchase_Vouchers
                (
                    Voucher_No, Vendor_ID, Purchase_Date, Total_Price, Additional_Charges,
                    PO_ID, Remarks, Head_Verified, Outlet_ID, isReturn,
                    Invoice_Date, Invoice_Value, Delivery_Slot, CreatedBy, CreatedAt
                )
                OUTPUT INSERTED.Purchase_Voucher_ID INTO @InsertedVoucherIds (Purchase_Voucher_ID)
                VALUES
                (
                    @VoucherNo, @VendorId, @PurchaseDate, @TotalPrice, 0,
                    @PoId, @Remarks, 0, @OutletId, 0,
                    @InvoiceDate, @InvoiceValue, @DeliverySlot, @CreatedBy, SYSUTCDATETIME()
                );
                SELECT TOP 1 Purchase_Voucher_ID FROM @InsertedVoucherIds;
                """;

            long voucherId;
            await using (var hCmd = new SqlCommand(insertHeaderSql, conn, (SqlTransaction)tx))
            {
                hCmd.Parameters.AddWithValue("@VoucherNo", req.VoucherNo.Trim());
                hCmd.Parameters.AddWithValue("@VendorId", vendorId);
                hCmd.Parameters.AddWithValue("@PurchaseDate", DateTime.UtcNow);
                hCmd.Parameters.AddWithValue("@TotalPrice", totalPrice);
                hCmd.Parameters.AddWithValue("@PoId", (object?)req.PoId ?? DBNull.Value);
                hCmd.Parameters.AddWithValue("@Remarks", (object?)finalRemarks ?? DBNull.Value);
                hCmd.Parameters.AddWithValue("@OutletId", req.OutletId);
                hCmd.Parameters.AddWithValue("@InvoiceDate", req.InvoiceDate);
                hCmd.Parameters.AddWithValue("@InvoiceValue", totalPrice);
                hCmd.Parameters.AddWithValue("@DeliverySlot", string.IsNullOrWhiteSpace(req.DeliveryDate) ? DBNull.Value : req.DeliveryDate.Trim());
                hCmd.Parameters.AddWithValue("@CreatedBy", actorEmail);
                voucherId = Convert.ToInt64(await hCmd.ExecuteScalarAsync(ct));
            }

            const string insertLineSql = """
                INSERT INTO dbo.K_Purchases
                (
                    RM_ID, Quantity, Unit_Price, Price, Tax, Other_Charges, Total, Purchase_Voucher_ID
                )
                VALUES
                (
                    @RmId, @Qty, @UnitPrice, @Price, @Tax, 0, @Total, @VoucherId
                );
                """;

            foreach (var item in req.Items)
            {
                var taxable = item.Quantity * item.UnitPrice;
                var tax = taxable * item.TaxPercent / 100m;
                var total = taxable + tax;

                await using var lCmd = new SqlCommand(insertLineSql, conn, (SqlTransaction)tx);
                lCmd.Parameters.AddWithValue("@RmId", item.RmId);
                lCmd.Parameters.AddWithValue("@Qty", Convert.ToDouble(item.Quantity));
                lCmd.Parameters.AddWithValue("@UnitPrice", item.UnitPrice);
                lCmd.Parameters.AddWithValue("@Price", taxable);
                lCmd.Parameters.AddWithValue("@Tax", tax);
                lCmd.Parameters.AddWithValue("@Total", total);
                lCmd.Parameters.AddWithValue("@VoucherId", voucherId);
                await lCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return (true, null, voucherId);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return (false, ex.Message, null);
        }
    }

    public async Task<(bool Success, string? Error, string? FileUrl)> AttachInvoiceDocumentAsync(
        int vendorId,
        long purchaseVoucherId,
        string actorEmail,
        IFormFile file,
        string contentRootPath,
        CancellationToken ct)
    {
        if (file.Length <= 0 || file.Length > 10 * 1024 * 1024)
            return (false, "File must be between 1 byte and 10 MB.", null);

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".pdf" or ".png" or ".jpg" or ".jpeg"))
            return (false, "Only PDF, PNG, or JPG files are allowed.", null);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        await using (var chk = new SqlCommand(
            "SELECT COUNT(1) FROM dbo.K_Purchase_Vouchers WHERE Purchase_Voucher_ID = @Id AND Vendor_ID = @VendorId;", conn))
        {
            chk.Parameters.AddWithValue("@Id", purchaseVoucherId);
            chk.Parameters.AddWithValue("@VendorId", vendorId);
            if (Convert.ToInt32(await chk.ExecuteScalarAsync(ct)) == 0)
                return (false, "Invoice not found for your vendor account.", null);
        }

        var folder = Path.Combine(contentRootPath, "Uploads", "VendorInvoices", vendorId.ToString());
        Directory.CreateDirectory(folder);
        var safeName = $"{purchaseVoucherId}_{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(folder, safeName);
        await using (var stream = File.Create(fullPath))
        {
            await file.CopyToAsync(stream, ct);
        }

        var relativeUrl = $"/uploads/vendor-invoices/{vendorId}/{safeName}";

        await using (var upd = new SqlCommand(
            "UPDATE dbo.K_Purchase_Vouchers SET File1_URL = @Url, ModifiedBy = @By, ModifiedAt = SYSUTCDATETIME() WHERE Purchase_Voucher_ID = @Id AND Vendor_ID = @VendorId;",
            conn))
        {
            upd.Parameters.AddWithValue("@Url", relativeUrl);
            upd.Parameters.AddWithValue("@By", actorEmail);
            upd.Parameters.AddWithValue("@Id", purchaseVoucherId);
            upd.Parameters.AddWithValue("@VendorId", vendorId);
            await upd.ExecuteNonQueryAsync(ct);
        }

        await using (var insDoc = new SqlCommand("""
            INSERT INTO dbo.K_GRN_Documents
            (Purchase_Voucher_ID, Vendor_ID, DocumentType, FileName, MimeType, SizeBytes, FileContent_URL, CreatedBy, CreatedAt)
            VALUES (@VoucherId, @VendorId, N'Vendor Invoice', @FileName, @Mime, @Size, @Url, @By, SYSUTCDATETIME());
            """, conn))
        {
            insDoc.Parameters.AddWithValue("@VoucherId", purchaseVoucherId);
            insDoc.Parameters.AddWithValue("@VendorId", vendorId);
            insDoc.Parameters.AddWithValue("@FileName", Path.GetFileName(file.FileName));
            insDoc.Parameters.AddWithValue("@Mime", file.ContentType ?? "application/octet-stream");
            insDoc.Parameters.AddWithValue("@Size", file.Length);
            insDoc.Parameters.AddWithValue("@Url", relativeUrl);
            insDoc.Parameters.AddWithValue("@By", actorEmail);
            await insDoc.ExecuteNonQueryAsync(ct);
        }

        return (true, null, relativeUrl);
    }

    public async Task<IReadOnlyList<BrandDto>> GetBrandsAsync(CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT Brand_ID, LTRIM(RTRIM(Brand)) AS Brand
            FROM dbo.Brands
            WHERE Brand IS NOT NULL AND LTRIM(RTRIM(Brand)) <> ''
            ORDER BY LTRIM(RTRIM(Brand));
            """;

        await using var cmd = new SqlCommand(sql, conn);
        var list = new List<BrandDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new BrandDto(r.GetInt32(0), r.GetString(1)));
        }
        return list;
    }

    public static (decimal OutstandingAmount, string PaymentStatus) ComputePaymentSummary(
        decimal invoiceAmount,
        decimal paidAmount)
    {
        var safePaid = Math.Max(0m, paidAmount);
        if (invoiceAmount <= 0m)
        {
            return (0m, safePaid > 0m ? "Paid" : "Pending");
        }

        var outstanding = Math.Max(0m, invoiceAmount - safePaid);
        var status = outstanding == 0m && safePaid > 0m
            ? "Paid"
            : safePaid > 0m
                ? "Partially Paid"
                : "Pending";
        return (outstanding, status);
    }

    public static string DeterminePaymentType(decimal invoiceAmount, decimal cumulativePaidAfter)
    {
        return invoiceAmount > 0m && cumulativePaidAfter >= invoiceAmount
            ? "Full"
            : "Partial";
    }

    public async Task<IReadOnlyList<VendorPaymentDto>> GetPaymentsAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        var txByVoucher = await LoadTransactionsByVendorAsync(conn, vendorId, null, ct);

        const string sql = """
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) AS InvoiceAmount,
                ISNULL(pv.InvoiceReceipt_value, 0) AS PaidAmount,
                pv.ModifiedAt,
                pv.Remarks
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
            ORDER BY pv.Purchase_Voucher_ID DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorPaymentDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var voucherId = r.GetInt64(0);
            var invAmt = Convert.ToDecimal(r.GetValue(3));
            var legacyPaidAmt = Convert.ToDecimal(r.GetValue(4));
            var modifiedAt = r.IsDBNull(5) ? (DateTime?)null : r.GetDateTime(5);
            var remarks = r.IsDBNull(6) ? null : r.GetString(6);

            txByVoucher.TryGetValue(voucherId, out var txs);
            var hasLedger = txs is { Count: > 0 };
            var paidAmt = hasLedger ? txs!.Sum(t => t.PaidAmount) : legacyPaidAmt;
            var (outstanding, status) = ComputePaymentSummary(invAmt, paidAmt);
            var latestTx = hasLedger ? txs![0] : null;

            list.Add(new VendorPaymentDto(
                voucherId,
                r.GetString(1),
                r.GetString(2),
                invAmt,
                paidAmt,
                outstanding,
                latestTx?.PaymentDate ?? modifiedAt,
                status,
                latestTx?.Remarks ?? remarks,
                latestTx?.BrandId,
                latestTx?.BrandName,
                latestTx?.PaymentSource,
                latestTx?.ReferenceNo,
                txs?.Count ?? 0,
                txs ?? []));
        }
        return list;
    }

    public async Task<VendorPaymentsPagedDto> GetPaymentsPagedAsync(
        int vendorId,
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        var searchLike = BuildSearchLike(search);
        var normalizedStatus = string.IsNullOrWhiteSpace(status) || status.Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? null
            : status.Trim();

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string baseCte = """
            ;WITH PaymentBase AS (
                SELECT
                    pv.Purchase_Voucher_ID,
                    ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                    ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                    ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) AS InvoiceAmount,
                    CASE
                        WHEN ISNULL(agg.TxCount, 0) > 0 THEN ISNULL(agg.TxPaid, 0)
                        ELSE ISNULL(pv.InvoiceReceipt_value, 0)
                    END AS PaidAmount,
                    COALESCE(latest.PaymentDate, pv.ModifiedAt) AS PaymentDate,
                    COALESCE(latest.Remarks, pv.Remarks) AS Remarks,
                    latest.BrandId,
                    latest.BrandName,
                    latest.PaymentSource,
                    latest.ReferenceNo,
                    ISNULL(agg.TxCount, 0) AS TransactionCount
                FROM dbo.K_Purchase_Vouchers pv
                LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
                OUTER APPLY (
                    SELECT COUNT(*) AS TxCount, SUM(PaidAmount) AS TxPaid
                    FROM dbo.VC_Vendor_Payments vp
                    WHERE vp.VendorId = @VendorId AND vp.PurchaseVoucherId = pv.Purchase_Voucher_ID
                ) agg
                OUTER APPLY (
                    SELECT TOP 1 BrandId, BrandName, PaymentSource, ReferenceNo, PaymentDate, Remarks
                    FROM dbo.VC_Vendor_Payments vp
                    WHERE vp.VendorId = @VendorId AND vp.PurchaseVoucherId = pv.Purchase_Voucher_ID
                    ORDER BY vp.PaymentDate DESC, vp.PaymentId DESC
                ) latest
                WHERE pv.Vendor_ID = @VendorId
            ),
            PaymentComputed AS (
                SELECT
                    Purchase_Voucher_ID,
                    Voucher_No,
                    Outlet_Name,
                    InvoiceAmount,
                    CASE WHEN PaidAmount < 0 THEN CAST(0 AS decimal(18, 2)) ELSE PaidAmount END AS PaidAmount,
                    CASE
                        WHEN InvoiceAmount <= 0 THEN CAST(0 AS decimal(18, 2))
                        WHEN InvoiceAmount - (CASE WHEN PaidAmount < 0 THEN 0 ELSE PaidAmount END) < 0 THEN CAST(0 AS decimal(18, 2))
                        ELSE InvoiceAmount - (CASE WHEN PaidAmount < 0 THEN 0 ELSE PaidAmount END)
                    END AS OutstandingAmount,
                    PaymentDate,
                    CASE
                        WHEN InvoiceAmount <= 0 THEN CASE WHEN PaidAmount > 0 THEN 'Paid' ELSE 'Pending' END
                        WHEN InvoiceAmount - (CASE WHEN PaidAmount < 0 THEN 0 ELSE PaidAmount END) <= 0 AND PaidAmount > 0 THEN 'Paid'
                        WHEN PaidAmount > 0 THEN 'Partially Paid'
                        ELSE 'Pending'
                    END AS PaymentStatus,
                    Remarks,
                    BrandId,
                    BrandName,
                    PaymentSource,
                    ReferenceNo,
                    TransactionCount
                FROM PaymentBase
            ),
            FilteredPayments AS (
                SELECT *
                FROM PaymentComputed
                WHERE (@Status IS NULL OR PaymentStatus = @Status)
                  AND (
                      @SearchLike IS NULL
                      OR Voucher_No LIKE @SearchLike
                      OR Outlet_Name LIKE @SearchLike
                      OR ISNULL(BrandName, '') LIKE @SearchLike
                      OR ISNULL(PaymentSource, '') LIKE @SearchLike
                      OR ISNULL(ReferenceNo, '') LIKE @SearchLike
                      OR EXISTS (
                          SELECT 1
                          FROM dbo.VC_Vendor_Payments vp
                          WHERE vp.VendorId = @VendorId
                            AND vp.PurchaseVoucherId = PaymentComputed.Purchase_Voucher_ID
                            AND (
                                ISNULL(vp.BrandName, '') LIKE @SearchLike
                                OR ISNULL(vp.PaymentSource, '') LIKE @SearchLike
                                OR ISNULL(vp.ReferenceNo, '') LIKE @SearchLike
                            )
                      )
                  )
            )
            """;

        var summaryAndCountSql = $"""
            {baseCte}
            SELECT
                (SELECT ISNULL(SUM(InvoiceAmount), 0) FROM PaymentComputed) AS TotalInvoiced,
                (SELECT ISNULL(SUM(PaidAmount), 0) FROM PaymentComputed) AS TotalPaid,
                (SELECT ISNULL(SUM(OutstandingAmount), 0) FROM PaymentComputed) AS TotalOutstanding,
                (SELECT COUNT(*) FROM FilteredPayments) AS FilteredCount;
            """;

        decimal totalInvoiced = 0m, totalPaid = 0m, totalOutstanding = 0m;
        int totalCount = 0;

        await using (var sumCmd = new SqlCommand(summaryAndCountSql, conn))
        {
            sumCmd.Parameters.AddWithValue("@VendorId", vendorId);
            sumCmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            sumCmd.Parameters.AddWithValue("@Status", (object?)normalizedStatus ?? DBNull.Value);
            await using var sr = await sumCmd.ExecuteReaderAsync(ct);
            if (await sr.ReadAsync(ct))
            {
                totalInvoiced = Convert.ToDecimal(sr.GetValue(0));
                totalPaid = Convert.ToDecimal(sr.GetValue(1));
                totalOutstanding = Convert.ToDecimal(sr.GetValue(2));
                totalCount = sr.GetInt32(3);
            }
        }

        var summary = new VendorPaymentSummaryDto(totalInvoiced, totalPaid, totalOutstanding);
        if (totalCount == 0)
            return new VendorPaymentsPagedDto(Array.Empty<VendorPaymentDto>(), 0, p, ps, 1, summary);

        var pageSql = $"""
            {baseCte}
            SELECT
                Purchase_Voucher_ID, Voucher_No, Outlet_Name, InvoiceAmount, PaidAmount,
                OutstandingAmount, PaymentDate, PaymentStatus, Remarks, BrandId, BrandName,
                PaymentSource, ReferenceNo, TransactionCount
            FROM FilteredPayments
            ORDER BY Purchase_Voucher_ID DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        var rows = new List<(
            long VoucherId, string VoucherNo, string OutletName, decimal InvAmt, decimal PaidAmt,
            decimal Outstanding, DateTime? PaymentDate, string Status, string? Remarks,
            int? BrandId, string? BrandName, string? PaymentSource, string? ReferenceNo, int TxCount)>();

        await using (var cmd = new SqlCommand(pageSql, conn))
        {
            cmd.Parameters.AddWithValue("@VendorId", vendorId);
            cmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Status", (object?)normalizedStatus ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Offset", offset);
            cmd.Parameters.AddWithValue("@PageSize", ps);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                rows.Add((
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetString(2),
                    Convert.ToDecimal(r.GetValue(3)),
                    Convert.ToDecimal(r.GetValue(4)),
                    Convert.ToDecimal(r.GetValue(5)),
                    r.IsDBNull(6) ? null : r.GetDateTime(6),
                    r.GetString(7),
                    r.IsDBNull(8) ? null : r.GetString(8),
                    r.IsDBNull(9) ? null : r.GetInt32(9),
                    r.IsDBNull(10) ? null : r.GetString(10),
                    r.IsDBNull(11) ? null : r.GetString(11),
                    r.IsDBNull(12) ? null : r.GetString(12),
                    r.GetInt32(13)));
            }
        }

        var voucherIds = rows.Where(x => x.TxCount > 0).Select(x => x.VoucherId).ToList();
        var txByVoucher = await LoadTransactionsByVoucherIdsAsync(conn, vendorId, voucherIds, ct);

        var items = rows.Select(x =>
        {
            txByVoucher.TryGetValue(x.VoucherId, out var txs);
            return new VendorPaymentDto(
                x.VoucherId,
                x.VoucherNo,
                x.OutletName,
                x.InvAmt,
                x.PaidAmt,
                x.Outstanding,
                x.PaymentDate,
                x.Status,
                x.Remarks,
                x.BrandId,
                x.BrandName,
                x.PaymentSource,
                x.ReferenceNo,
                x.TxCount,
                txs ?? []);
        }).ToList();

        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)ps));
        return new VendorPaymentsPagedDto(items, totalCount, p, ps, totalPages, summary);
    }

    public async Task<IReadOnlyList<VendorPaymentTransactionDto>> GetPaymentTransactionsAsync(
        int vendorId,
        long purchaseVoucherId,
        CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        var map = await LoadTransactionsByVendorAsync(conn, vendorId, purchaseVoucherId, ct);
        return map.TryGetValue(purchaseVoucherId, out var txs) ? txs : [];
    }

    public async Task<(bool Success, string? Error, VendorPaymentTransactionDto? Transaction)> RecordPaymentAsync(
        int vendorId,
        string actorEmail,
        RecordVendorPaymentRequest req,
        CancellationToken ct)
    {
        if (req.PurchaseVoucherId <= 0)
            return (false, "Invoice reference is required.", null);
        if (req.PaidAmount <= 0m)
            return (false, "Paid amount must be greater than zero.", null);
        if (string.IsNullOrWhiteSpace(req.PaymentSource))
            return (false, "Payment source is required (e.g. NEFT, UPI, RTGS, Cheque).", null);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            decimal invoiceAmount;
            decimal legacyPaid;
            string voucherNo;
            int? outletId;
            string? outletName;

            const string voucherSql = """
                SELECT TOP 1
                    ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) AS InvoiceAmount,
                    ISNULL(pv.InvoiceReceipt_value, 0) AS LegacyPaid,
                    ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS VoucherNo,
                    pv.Outlet_ID,
                    ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS OutletName
                FROM dbo.K_Purchase_Vouchers pv
                LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
                WHERE pv.Purchase_Voucher_ID = @VoucherId AND pv.Vendor_ID = @VendorId;
                """;

            await using (var vCmd = new SqlCommand(voucherSql, conn, (SqlTransaction)tx))
            {
                vCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                vCmd.Parameters.AddWithValue("@VendorId", vendorId);
                await using var vr = await vCmd.ExecuteReaderAsync(ct);
                if (!await vr.ReadAsync(ct))
                    return (false, "Invoice not found for this vendor.", null);

                invoiceAmount = Convert.ToDecimal(vr.GetValue(0));
                legacyPaid = Convert.ToDecimal(vr.GetValue(1));
                voucherNo = vr.GetString(2);
                outletId = vr.IsDBNull(3) ? null : vr.GetInt32(3);
                outletName = vr.IsDBNull(4) ? null : vr.GetString(4);
            }

            decimal ledgerSum = 0m;
            int ledgerCount = 0;
            const string sumSql = """
                SELECT ISNULL(SUM(PaidAmount), 0), COUNT(1)
                FROM dbo.VC_Vendor_Payments
                WHERE PurchaseVoucherId = @VoucherId AND VendorId = @VendorId;
                """;
            await using (var sCmd = new SqlCommand(sumSql, conn, (SqlTransaction)tx))
            {
                sCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                sCmd.Parameters.AddWithValue("@VendorId", vendorId);
                await using var sr = await sCmd.ExecuteReaderAsync(ct);
                if (await sr.ReadAsync(ct))
                {
                    ledgerSum = Convert.ToDecimal(sr.GetValue(0));
                    ledgerCount = sr.GetInt32(1);
                }
            }

            var alreadyPaid = ledgerCount > 0 ? ledgerSum : legacyPaid;

            var newTotalPaid = alreadyPaid + req.PaidAmount;

            if (invoiceAmount > 0m && newTotalPaid > invoiceAmount)
            {
                var remaining = Math.Max(0m, invoiceAmount - alreadyPaid);
                return (false, $"Payment amount ₹{req.PaidAmount:0.00} exceeds outstanding balance ₹{remaining:0.00}.", null);
            }

            var paymentType = DeterminePaymentType(invoiceAmount, newTotalPaid);
            var paymentDate = req.PaymentDate ?? DateTime.UtcNow;
            var brandId = req.BrandId;
            var brandName = string.IsNullOrWhiteSpace(req.BrandName) ? null : req.BrandName.Trim();

            if (brandId.HasValue && brandName is null)
            {
                await using var bCmd = new SqlCommand(
                    "SELECT TOP 1 LTRIM(RTRIM(Brand)) FROM dbo.Brands WHERE Brand_ID = @BrandId;",
                    conn,
                    (SqlTransaction)tx);
                bCmd.Parameters.AddWithValue("@BrandId", brandId.Value);
                var bObj = await bCmd.ExecuteScalarAsync(ct);
                if (bObj is not null && bObj != DBNull.Value)
                {
                    brandName = bObj.ToString();
                }
            }

            var source = req.PaymentSource.Trim();
            var referenceNo = string.IsNullOrWhiteSpace(req.ReferenceNo) ? null : req.ReferenceNo.Trim();
            var remarks = string.IsNullOrWhiteSpace(req.Remarks) ? null : req.Remarks.Trim();

            const string insertSql = """
                INSERT INTO dbo.VC_Vendor_Payments
                (
                    PurchaseVoucherId, VendorId, BrandId, BrandName,
                    VoucherNo, OutletId, OutletName, InvoiceAmount,
                    PaidAmount, PaymentType, PaymentSource, ReferenceNo,
                    PaymentDate, Remarks, SourceSystem, CreatedBy, CreatedAtUtc
                )
                OUTPUT INSERTED.PaymentId, INSERTED.CreatedAtUtc
                VALUES
                (
                    @VoucherId, @VendorId, @BrandId, @BrandName,
                    @VoucherNo, @OutletId, @OutletName, @InvoiceAmount,
                    @PaidAmount, @PaymentType, @PaymentSource, @ReferenceNo,
                    @PaymentDate, @Remarks, N'Portal', @CreatedBy, SYSUTCDATETIME()
                );
                """;

            long paymentId = 0;
            DateTime createdAtUtc = DateTime.UtcNow;
            await using (var iCmd = new SqlCommand(insertSql, conn, (SqlTransaction)tx))
            {
                iCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                iCmd.Parameters.AddWithValue("@VendorId", vendorId);
                iCmd.Parameters.AddWithValue("@BrandId", (object?)brandId ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@BrandName", (object?)brandName ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@VoucherNo", voucherNo);
                iCmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@OutletName", (object?)outletName ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@InvoiceAmount", invoiceAmount);
                iCmd.Parameters.AddWithValue("@PaidAmount", req.PaidAmount);
                iCmd.Parameters.AddWithValue("@PaymentType", paymentType);
                iCmd.Parameters.AddWithValue("@PaymentSource", source);
                iCmd.Parameters.AddWithValue("@ReferenceNo", (object?)referenceNo ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@PaymentDate", paymentDate);
                iCmd.Parameters.AddWithValue("@Remarks", (object?)remarks ?? DBNull.Value);
                iCmd.Parameters.AddWithValue("@CreatedBy", actorEmail);
                await using var ir = await iCmd.ExecuteReaderAsync(ct);
                if (await ir.ReadAsync(ct))
                {
                    paymentId = ir.GetInt64(0);
                    createdAtUtc = ir.GetDateTime(1);
                }
            }

            const string syncSql = """
                UPDATE dbo.K_Purchase_Vouchers
                SET InvoiceReceipt_value = @NewTotalPaid,
                    ModifiedBy = @By,
                    ModifiedAt = SYSUTCDATETIME()
                WHERE Purchase_Voucher_ID = @VoucherId AND Vendor_ID = @VendorId;
                """;
            await using (var uCmd = new SqlCommand(syncSql, conn, (SqlTransaction)tx))
            {
                uCmd.Parameters.AddWithValue("@NewTotalPaid", newTotalPaid);
                uCmd.Parameters.AddWithValue("@By", actorEmail);
                uCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                uCmd.Parameters.AddWithValue("@VendorId", vendorId);
                await uCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);

            return (true, null, new VendorPaymentTransactionDto(
                paymentId,
                req.PurchaseVoucherId,
                vendorId,
                brandId,
                brandName,
                req.PaidAmount,
                paymentType,
                source,
                referenceNo,
                paymentDate,
                remarks,
                actorEmail,
                createdAtUtc));
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return (false, ex.Message, null);
        }
    }

    private static async Task<Dictionary<long, List<VendorPaymentTransactionDto>>> LoadTransactionsByVendorAsync(
        SqlConnection conn,
        int vendorId,
        long? purchaseVoucherId,
        CancellationToken ct)
    {
        var result = new Dictionary<long, List<VendorPaymentTransactionDto>>();

        const string sql = """
            SELECT
                PaymentId, PurchaseVoucherId, VendorId, BrandId, BrandName, PaidAmount, PaymentType,
                PaymentSource, ReferenceNo, PaymentDate, Remarks, CreatedBy, CreatedAtUtc
            FROM dbo.VC_Vendor_Payments
            WHERE VendorId = @VendorId
              AND (@VoucherId IS NULL OR PurchaseVoucherId = @VoucherId)
            ORDER BY PaymentDate DESC, PaymentId DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@VoucherId", (object?)purchaseVoucherId ?? DBNull.Value);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var tx = new VendorPaymentTransactionDto(
                r.GetInt64(0),
                r.GetInt64(1),
                r.GetInt32(2),
                r.IsDBNull(3) ? null : r.GetInt32(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                Convert.ToDecimal(r.GetValue(5)),
                r.GetString(6),
                r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.GetDateTime(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.IsDBNull(11) ? null : r.GetString(11),
                r.GetDateTime(12));

            if (!result.TryGetValue(tx.PurchaseVoucherId, out var list))
            {
                list = [];
                result[tx.PurchaseVoucherId] = list;
            }
            list.Add(tx);
        }

        return result;
    }

    private static async Task<Dictionary<long, List<VendorPaymentTransactionDto>>> LoadTransactionsByVoucherIdsAsync(
        SqlConnection conn,
        int vendorId,
        IReadOnlyCollection<long> voucherIds,
        CancellationToken ct)
    {
        var result = new Dictionary<long, List<VendorPaymentTransactionDto>>();
        if (voucherIds.Count == 0) return result;

        var paramNames = new List<string>(voucherIds.Count);
        await using var cmd = new SqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var idx = 0;
        foreach (var id in voucherIds)
        {
            var paramName = $"@vid{idx++}";
            paramNames.Add(paramName);
            cmd.Parameters.AddWithValue(paramName, id);
        }

        cmd.CommandText = $"""
            SELECT
                PaymentId, PurchaseVoucherId, VendorId, BrandId, BrandName, PaidAmount, PaymentType,
                PaymentSource, ReferenceNo, PaymentDate, Remarks, CreatedBy, CreatedAtUtc
            FROM dbo.VC_Vendor_Payments
            WHERE VendorId = @VendorId
              AND PurchaseVoucherId IN ({string.Join(", ", paramNames)})
            ORDER BY PaymentDate DESC, PaymentId DESC;
            """;

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var tx = new VendorPaymentTransactionDto(
                r.GetInt64(0),
                r.GetInt64(1),
                r.GetInt32(2),
                r.IsDBNull(3) ? null : r.GetInt32(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                Convert.ToDecimal(r.GetValue(5)),
                r.GetString(6),
                r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.GetDateTime(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.IsDBNull(11) ? null : r.GetString(11),
                r.GetDateTime(12));

            if (!result.TryGetValue(tx.PurchaseVoucherId, out var list))
            {
                list = [];
                result[tx.PurchaseVoucherId] = list;
            }
            list.Add(tx);
        }

        return result;
    }

    public async Task<IReadOnlyList<VendorPurchaseOrderDto>> GetPurchaseOrdersAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT
                po.PO_ID,
                ISNULL(po.PO_Number, CONCAT('PO-', po.PO_ID)) AS PO_Number,
                po.PO_Date,
                po.Delivery_Date,
                po.PO_Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN po.PO_Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', po.PO_Outlet_ID) END) AS Outlet_Name,
                ISNULL(po.PO_Status, 'Open') AS PO_Status,
                po.PO_Model,
                it.PO_Item_ID,
                it.RM_ID,
                ISNULL(it.RM_Name, ISNULL(rm.RM_Name, CONCAT('Material #', it.RM_ID))) AS RM_Name,
                ISNULL(it.Quantity, 0) AS Quantity,
                ISNULL(it.Rate, 0) AS Rate,
                ISNULL(it.Tax_Percent, 0) AS Tax_Percent,
                ISNULL(it.Tax, 0) AS Tax
            FROM dbo.K_Purchase_Orders po
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = po.PO_Outlet_ID
            LEFT JOIN dbo.K_Purchase_Order_Items it ON it.PO_ID = po.PO_ID
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = it.RM_ID
            WHERE po.Vendor_ID = @VendorId
            ORDER BY po.PO_ID DESC, it.PO_Item_ID ASC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);

        var grouped = new Dictionary<long, (VendorPurchaseOrderDto Header, List<VendorPurchaseOrderItemDto> Items, decimal Total)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var poId = r.GetInt64(0);
                if (!grouped.TryGetValue(poId, out var entry))
                {
                    var items = new List<VendorPurchaseOrderItemDto>();
                    var header = new VendorPurchaseOrderDto(
                        poId,
                        r.GetString(1),
                        r.IsDBNull(2) ? null : r.GetDateTime(2),
                        r.IsDBNull(3) ? null : r.GetDateTime(3),
                        r.IsDBNull(4) ? null : r.GetInt32(4),
                        r.GetString(5),
                        r.GetString(6),
                        r.IsDBNull(7) ? null : r.GetString(7),
                        0m,
                        items);
                    entry = (header, items, 0m);
                    grouped[poId] = entry;
                }

                if (!r.IsDBNull(8))
                {
                    var qty = Convert.ToDecimal(r.GetValue(11));
                    var rate = Convert.ToDecimal(r.GetValue(12));
                    var taxPct = Convert.ToDecimal(r.GetValue(13));
                    var tax = Convert.ToDecimal(r.GetValue(14));
                    if (tax == 0m && taxPct > 0m)
                    {
                        tax = Math.Round(qty * rate * (taxPct / 100m), 2);
                    }
                    var lineTotal = Math.Round(qty * rate + tax, 2);

                    entry.Items.Add(new VendorPurchaseOrderItemDto(
                        r.GetInt64(8),
                        r.IsDBNull(9) ? 0 : r.GetInt32(9),
                        r.GetString(10),
                        qty,
                        rate,
                        taxPct,
                        tax,
                        lineTotal));

                    grouped[poId] = (entry.Header, entry.Items, entry.Total + lineTotal);
                }
            }
        }

        var poSupplyStats = new Dictionary<long, (int Count, decimal Amount)>();
        const string supplyStatsSql = """
            SELECT PO_ID, COUNT(*), ISNULL(SUM(ISNULL(Total_Price, Invoice_Value)), 0)
            FROM dbo.K_Purchase_Vouchers
            WHERE Vendor_ID = @VendorId
              AND PO_ID IS NOT NULL
              AND ISNULL(isReturn, 0) = 0
            GROUP BY PO_ID;
            """;
        await using (var sCmd = new SqlCommand(supplyStatsSql, conn))
        {
            sCmd.Parameters.AddWithValue("@VendorId", vendorId);
            await using var sr = await sCmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
            {
                var pid = Convert.ToInt64(sr.GetValue(0));
                var cnt = sr.GetInt32(1);
                var amt = Convert.ToDecimal(sr.GetValue(2));
                poSupplyStats[pid] = (cnt, amt);
            }
        }

        return grouped.Values
            .Select(x =>
            {
                poSupplyStats.TryGetValue(x.Header.PoId, out var stats);
                return x.Header with
                {
                    TotalAmount = x.Total,
                    SupplyCount = stats.Count,
                    SuppliedAmount = stats.Amount
                };
            })
            .ToList();
    }

    public async Task<PagedResult<VendorPurchaseOrderDto>> GetPurchaseOrdersPagedAsync(
        int vendorId,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        var searchLike = BuildSearchLike(search);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string whereClause = """
            WHERE po.Vendor_ID = @VendorId
              AND (
                  @SearchLike IS NULL
                  OR ISNULL(po.PO_Number, CONCAT('PO-', po.PO_ID)) LIKE @SearchLike
                  OR ISNULL(o.Outlet_Name, CASE WHEN po.PO_Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', po.PO_Outlet_ID) END) LIKE @SearchLike
                  OR ISNULL(po.PO_Status, 'Open') LIKE @SearchLike
              )
            """;

        var countSql = $"""
            SELECT COUNT(*)
            FROM dbo.K_Purchase_Orders po
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = po.PO_Outlet_ID
            {whereClause};
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorPurchaseOrderDto>(), 0, p, ps);

        var sql = $"""
            ;WITH PagedPos AS (
                SELECT po.PO_ID
                FROM dbo.K_Purchase_Orders po
                LEFT JOIN dbo.Outlets o ON o.Outlet_ID = po.PO_Outlet_ID
                {whereClause}
                ORDER BY po.PO_ID DESC
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            )
            SELECT
                po.PO_ID,
                ISNULL(po.PO_Number, CONCAT('PO-', po.PO_ID)) AS PO_Number,
                po.PO_Date,
                po.Delivery_Date,
                po.PO_Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN po.PO_Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', po.PO_Outlet_ID) END) AS Outlet_Name,
                ISNULL(po.PO_Status, 'Open') AS PO_Status,
                po.PO_Model,
                it.PO_Item_ID,
                it.RM_ID,
                ISNULL(it.RM_Name, ISNULL(rm.RM_Name, CONCAT('Material #', it.RM_ID))) AS RM_Name,
                ISNULL(it.Quantity, 0) AS Quantity,
                ISNULL(it.Rate, 0) AS Rate,
                ISNULL(it.Tax_Percent, 0) AS Tax_Percent,
                ISNULL(it.Tax, 0) AS Tax
            FROM PagedPos pp
            INNER JOIN dbo.K_Purchase_Orders po ON po.PO_ID = pp.PO_ID
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = po.PO_Outlet_ID
            LEFT JOIN dbo.K_Purchase_Order_Items it ON it.PO_ID = po.PO_ID
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = it.RM_ID
            ORDER BY po.PO_ID DESC, it.PO_Item_ID ASC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var grouped = new Dictionary<long, (VendorPurchaseOrderDto Header, List<VendorPurchaseOrderItemDto> Items, decimal Total)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var poId = r.GetInt64(0);
                if (!grouped.TryGetValue(poId, out var entry))
                {
                    var items = new List<VendorPurchaseOrderItemDto>();
                    var header = new VendorPurchaseOrderDto(
                        poId,
                        r.GetString(1),
                        r.IsDBNull(2) ? null : r.GetDateTime(2),
                        r.IsDBNull(3) ? null : r.GetDateTime(3),
                        r.IsDBNull(4) ? null : r.GetInt32(4),
                        r.GetString(5),
                        r.GetString(6),
                        r.IsDBNull(7) ? null : r.GetString(7),
                        0m,
                        items);
                    entry = (header, items, 0m);
                    grouped[poId] = entry;
                }

                if (!r.IsDBNull(8))
                {
                    var qty = Convert.ToDecimal(r.GetValue(11));
                    var rate = Convert.ToDecimal(r.GetValue(12));
                    var taxPct = Convert.ToDecimal(r.GetValue(13));
                    var tax = Convert.ToDecimal(r.GetValue(14));
                    if (tax == 0m && taxPct > 0m)
                    {
                        tax = Math.Round(qty * rate * (taxPct / 100m), 2);
                    }
                    var lineTotal = Math.Round(qty * rate + tax, 2);

                    entry.Items.Add(new VendorPurchaseOrderItemDto(
                        r.GetInt64(8),
                        r.IsDBNull(9) ? 0 : r.GetInt32(9),
                        r.GetString(10),
                        qty,
                        rate,
                        taxPct,
                        tax,
                        lineTotal));

                    grouped[poId] = (entry.Header, entry.Items, entry.Total + lineTotal);
                }
            }
        }

        var poSupplyStats = new Dictionary<long, (int Count, decimal Amount)>();
        if (grouped.Count > 0)
        {
            var poParamNames = new List<string>(grouped.Count);
            await using var sCmd = new SqlCommand { Connection = conn };
            sCmd.Parameters.AddWithValue("@VendorId", vendorId);
            var idx = 0;
            foreach (var poId in grouped.Keys)
            {
                var paramName = $"@poid{idx++}";
                poParamNames.Add(paramName);
                sCmd.Parameters.AddWithValue(paramName, poId);
            }

            sCmd.CommandText = $"""
                SELECT PO_ID, COUNT(*), ISNULL(SUM(ISNULL(Total_Price, Invoice_Value)), 0)
                FROM dbo.K_Purchase_Vouchers
                WHERE Vendor_ID = @VendorId
                  AND PO_ID IN ({string.Join(", ", poParamNames)})
                  AND ISNULL(isReturn, 0) = 0
                GROUP BY PO_ID;
                """;
            await using var sr = await sCmd.ExecuteReaderAsync(ct);
            while (await sr.ReadAsync(ct))
            {
                var pid = Convert.ToInt64(sr.GetValue(0));
                var cnt = sr.GetInt32(1);
                var amt = Convert.ToDecimal(sr.GetValue(2));
                poSupplyStats[pid] = (cnt, amt);
            }
        }

        var itemsList = grouped.Values
            .Select(x =>
            {
                poSupplyStats.TryGetValue(x.Header.PoId, out var stats);
                return x.Header with
                {
                    TotalAmount = x.Total,
                    SupplyCount = stats.Count,
                    SuppliedAmount = stats.Amount
                };
            })
            .ToList();

        return BuildPagedResult(itemsList, totalCount, p, ps);
    }

    public async Task<IReadOnlyList<VendorSkuDto>> GetVendorSkusAsync(
        int vendorId,
        int? outletId,
        CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT
                vrm.Vendor_RM_Mapping_ID,
                vrm.RM_ID,
                ISNULL(rm.RM_Code, CAST(vrm.RM_ID AS varchar(20))) AS RM_Code,
                ISNULL(rm.RM_Name, CONCAT('Material #', vrm.RM_ID)) AS RM_Name,
                COALESCE(vorp.Unit_Price, vrm.RM_Price, 0) AS RM_Price,
                ISNULL(rm.Tax_Percent, 0) AS Tax_Percent,
                COALESCE(vorp.Lead_Time, vrm.Lead_Time) AS Lead_Time,
                COALESCE(vorp.Is_Contract_Price, vrm.Is_Contract_Price, 0) AS Is_Contract_Price
            FROM dbo.K_Vendor_RM_Mapping vrm
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = vrm.RM_ID
            LEFT JOIN dbo.K_Vendor_Outlet_RM_Price vorp
                ON @OutletId IS NOT NULL
               AND vorp.Vendor_ID = @VendorId
               AND vorp.Outlet_ID = @OutletId
               AND vorp.RM_ID = vrm.RM_ID
               AND ISNULL(vorp.Status, 1) = 1
            WHERE vrm.Vendor_ID = @VendorId
            ORDER BY ISNULL(rm.RM_Name, ''), vrm.RM_ID;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);

        var list = new List<VendorSkuDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorSkuDto(
                r.GetInt32(0),
                r.GetInt32(1),
                r.GetString(2),
                r.GetString(3),
                Convert.ToDecimal(r.GetValue(4)),
                Convert.ToDecimal(r.GetValue(5)),
                r.IsDBNull(6) ? null : r.GetInt32(6),
                Convert.ToBoolean(r.GetValue(7))));
        }
        return list;
    }

    public async Task<PagedResult<VendorSkuDto>> GetVendorSkusPagedAsync(
        int vendorId,
        int? outletId,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize, maxPageSize: 10000);
        var searchLike = BuildSearchLike(search);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string whereClause = """
            WHERE vrm.Vendor_ID = @VendorId
              AND (
                  @SearchLike IS NULL
                  OR ISNULL(rm.RM_Code, CAST(vrm.RM_ID AS varchar(20))) LIKE @SearchLike
                  OR ISNULL(rm.RM_Name, CONCAT('Material #', vrm.RM_ID)) LIKE @SearchLike
                  OR CAST(vrm.RM_ID AS varchar(20)) LIKE @SearchLike
              )
            """;

        var countSql = $"""
            SELECT COUNT(*)
            FROM dbo.K_Vendor_RM_Mapping vrm
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = vrm.RM_ID
            {whereClause};
            """;

        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorSkuDto>(), 0, p, ps);

        var sql = $"""
            SELECT
                vrm.Vendor_RM_Mapping_ID,
                vrm.RM_ID,
                ISNULL(rm.RM_Code, CAST(vrm.RM_ID AS varchar(20))) AS RM_Code,
                ISNULL(rm.RM_Name, CONCAT('Material #', vrm.RM_ID)) AS RM_Name,
                COALESCE(vorp.Unit_Price, vrm.RM_Price, 0) AS RM_Price,
                ISNULL(rm.Tax_Percent, 0) AS Tax_Percent,
                COALESCE(vorp.Lead_Time, vrm.Lead_Time) AS Lead_Time,
                COALESCE(vorp.Is_Contract_Price, vrm.Is_Contract_Price, 0) AS Is_Contract_Price
            FROM dbo.K_Vendor_RM_Mapping vrm
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = vrm.RM_ID
            LEFT JOIN dbo.K_Vendor_Outlet_RM_Price vorp
                ON @OutletId IS NOT NULL
               AND vorp.Vendor_ID = @VendorId
               AND vorp.Outlet_ID = @OutletId
               AND vorp.RM_ID = vrm.RM_ID
               AND ISNULL(vorp.Status, 1) = 1
            {whereClause}
            ORDER BY ISNULL(rm.RM_Name, ''), vrm.RM_ID
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@OutletId", (object?)outletId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SearchLike", (object?)searchLike ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var list = new List<VendorSkuDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorSkuDto(
                r.GetInt32(0),
                r.GetInt32(1),
                r.GetString(2),
                r.GetString(3),
                Convert.ToDecimal(r.GetValue(4)),
                Convert.ToDecimal(r.GetValue(5)),
                r.IsDBNull(6) ? null : r.GetInt32(6),
                Convert.ToBoolean(r.GetValue(7))));
        }

        return BuildPagedResult(list, totalCount, p, ps);
    }

    public async Task<object> GetDashboardOverviewAsync(
        int vendorId,
        string? vendorName,
        int? outletId,
        DateTime? fromDate,
        DateTime? toDate,
        CancellationToken ct)
    {
        var allPos = await GetPurchaseOrdersAsync(vendorId, ct);
        var allInvoices = await GetInvoicesAsync(vendorId, ct);
        var skus = await GetVendorSkusAsync(vendorId, outletId, ct);
        var payments = await GetPaymentsAsync(vendorId, ct);

        var pos = allPos
            .Where(p => (!outletId.HasValue || p.OutletId == outletId.Value)
                     && (!fromDate.HasValue || (p.PoDate.HasValue && p.PoDate.Value.Date >= fromDate.Value.Date))
                     && (!toDate.HasValue || (p.PoDate.HasValue && p.PoDate.Value.Date <= toDate.Value.Date)))
            .ToList();

        var invoices = allInvoices
            .Where(i =>
            {
                if (outletId.HasValue && i.OutletId != outletId.Value) return false;
                var dt = i.PurchaseDate ?? i.CreatedAt;
                if (fromDate.HasValue && (!dt.HasValue || dt.Value.Date < fromDate.Value.Date)) return false;
                if (toDate.HasValue && (!dt.HasValue || dt.Value.Date > toDate.Value.Date)) return false;
                return true;
            })
            .ToList();

        var totalRevenue = invoices.Sum(i => i.TotalPrice > 0 ? i.TotalPrice : i.InvoiceValue);
        var paidAmount = payments.Sum(p => p.PaidAmount);
        var pendingAmount = payments.Sum(p => p.OutstandingAmount);

        var trendMap = new SortedDictionary<string, (decimal Revenue, decimal PoValue, int SupplyCount)>();

        foreach (var inv in invoices)
        {
            var dt = inv.PurchaseDate ?? inv.CreatedAt;
            if (!dt.HasValue) continue;
            var key = dt.Value.ToString("yyyy-MM");
            var val = inv.TotalPrice > 0 ? inv.TotalPrice : inv.InvoiceValue;
            trendMap.TryGetValue(key, out var cur);
            trendMap[key] = (cur.Revenue + val, cur.PoValue, cur.SupplyCount + 1);
        }

        foreach (var po in pos)
        {
            if (!po.PoDate.HasValue) continue;
            var key = po.PoDate.Value.ToString("yyyy-MM");
            trendMap.TryGetValue(key, out var cur);
            trendMap[key] = (cur.Revenue, cur.PoValue + po.TotalAmount, cur.SupplyCount);
        }

        var revenueTrend = trendMap
            .TakeLast(12)
            .Select(kvp => new VendorTrendPointDto(kvp.Key, kvp.Value.Revenue, kvp.Value.PoValue, kvp.Value.SupplyCount))
            .ToList();

        var openPosCount = pos.Count(p =>
            !string.Equals(p.PoStatus, "Closed", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(p.PoStatus, "Cancelled", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(p.PoStatus, "Completed", StringComparison.OrdinalIgnoreCase));

        var returnedSuppliesCount = invoices.Count(i => i.Status == "Returned to Vendor");
        var pendingVerificationCount = invoices.Count(i => i.Status == "Pending Verification");
        var approvedInvoicesCount = invoices.Count(i => i.Status == "Approved");
        var paymentByVoucher = payments.ToDictionary(p => p.PurchaseVoucherId, p => p);
        var pendingAccountsCount = invoices.Count(i =>
            i.Status == "Approved" &&
            (!paymentByVoucher.TryGetValue(i.PurchaseVoucherId, out var pay) || pay.OutstandingAmount > 0m));
        var paymentsCompletedCount = payments.Count(p => p.PaymentStatus == "Paid");

        return new
        {
            vendorId,
            vendorName = vendorName ?? string.Empty,
            kpis = new
            {
                totalPos = pos.Count,
                totalSupplies = invoices.Count,
                totalSkus = skus.Count,
                totalRevenue,
                paidAmount,
                pendingAmount
            },
            summary = new
            {
                totalInvoicesSubmitted = invoices.Count,
                pendingProcurementApproval = pendingVerificationCount,
                pendingGoodsReceiptVerification = pendingVerificationCount,
                pendingAccountsProcessing = pendingAccountsCount,
                approvedInvoices = approvedInvoicesCount,
                invoicesOnHoldOrRejected = returnedSuppliesCount,
                totalOutstandingAmount = pendingAmount,
                paymentsCompletedCount,
                paymentsCompletedAmount = paidAmount
            },
            alerts = new
            {
                openPosCount,
                returnedSuppliesCount,
                pendingVerificationCount
            },
            revenueTrend,
            recentSupplies = invoices.Take(6).ToList(),
            topSkus = skus.Take(8).ToList()
        };
    }

    public async Task LogAuditAsync(
        int? vendorId,
        int? userId,
        string? actorEmail,
        string action,
        string? entityType,
        string? entityId,
        object? details,
        string? ipAddress,
        string? userAgent,
        string status = "Success",
        CancellationToken ct = default)
    {
        try
        {
            var detailsJson = details is null
                ? null
                : System.Text.Json.JsonSerializer.Serialize(details);

            await using var conn = new SqlConnection(ConnectionString);
            await conn.OpenAsync(ct);

            const string sql = """
                INSERT INTO dbo.VC_Vendor_AuditLogs
                (VendorId, UserId, ActorEmail, Action, EntityType, EntityId, DetailsJson, IpAddress, UserAgent, Status, CreatedAtUtc)
                VALUES
                (@VendorId, @UserId, @ActorEmail, @Action, @EntityType, @EntityId, @DetailsJson, @IpAddress, @UserAgent, @Status, SYSUTCDATETIME());
                """;

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@VendorId", (object?)vendorId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserId", (object?)userId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ActorEmail", (object?)actorEmail ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Action", action);
            cmd.Parameters.AddWithValue("@EntityType", (object?)entityType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@EntityId", (object?)entityId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@DetailsJson", (object?)detailsJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IpAddress", (object?)ipAddress ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserAgent", userAgent is { Length: > 500 } ? userAgent[..500] : (object?)userAgent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Status", status);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch
        {
            // Audit logging should never break primary user actions.
        }
    }

    public async Task<PagedResult<VendorAuditLogDto>> GetAuditLogsPagedAsync(
        int vendorId,
        string? action,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var (p, ps, offset) = NormalizePaging(page, pageSize);
        var normalizedAction = string.IsNullOrWhiteSpace(action) ? null : action.Trim();

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string whereClause = """
            WHERE VendorId = @VendorId
              AND (@Action IS NULL OR Action = @Action)
            """;

        var countSql = $"SELECT COUNT(*) FROM dbo.VC_Vendor_AuditLogs {whereClause};";
        int totalCount;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countCmd.Parameters.AddWithValue("@VendorId", vendorId);
            countCmd.Parameters.AddWithValue("@Action", (object?)normalizedAction ?? DBNull.Value);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        if (totalCount == 0)
            return BuildPagedResult(Array.Empty<VendorAuditLogDto>(), 0, p, ps);

        var sql = $"""
            SELECT AuditLogId, VendorId, UserId, ActorEmail, Action, EntityType, EntityId, DetailsJson, IpAddress, Status, CreatedAtUtc
            FROM dbo.VC_Vendor_AuditLogs
            {whereClause}
            ORDER BY AuditLogId DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        cmd.Parameters.AddWithValue("@Action", (object?)normalizedAction ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Offset", offset);
        cmd.Parameters.AddWithValue("@PageSize", ps);

        var list = new List<VendorAuditLogDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new VendorAuditLogDto(
                r.GetInt64(0),
                r.IsDBNull(1) ? null : r.GetInt32(1),
                r.IsDBNull(2) ? null : r.GetInt32(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.GetString(9),
                r.GetDateTime(10)));
        }

        return BuildPagedResult(list, totalCount, p, ps);
    }
}
