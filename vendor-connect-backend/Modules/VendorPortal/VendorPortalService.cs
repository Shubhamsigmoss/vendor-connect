using System.Data;
using Microsoft.Data.SqlClient;

namespace VendorConnect.Api.Modules.VendorPortal;

public sealed class VendorPortalService(IConfiguration configuration)
{
    private string ConnectionString =>
        configuration.GetConnectionString("AgaveDb")
        ?? throw new InvalidOperationException("ConnectionStrings:AgaveDb is not configured.");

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
                ISNULL(rm.Tax_Percent, 0) AS Tax_Percent
            FROM dbo.K_Outlet_RMIndents i
            INNER JOIN dbo.K_Vendor_Outlet_Mapping vom
                ON vom.Outlet_ID = i.Outlet_ID AND vom.Vendor_ID = @VendorId
            INNER JOIN dbo.K_Outlet_RMIndentItems it
                ON it.RMIndent_ID = i.RMIndent_ID
            LEFT JOIN dbo.Outlets o
                ON o.Outlet_ID = i.Outlet_ID
            LEFT JOIN dbo.K_RawMaterials_Master rm
                ON rm.RM_ID = it.RM_ID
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

        var grouped = new Dictionary<int, (VendorIndentDto Header, List<VendorIndentSkuDto> Items)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var indentId = r.GetInt32(0);
            if (!grouped.TryGetValue(indentId, out var entry))
            {
                var items = new List<VendorIndentSkuDto>();
                var header = new VendorIndentDto(
                    indentId,
                    r.GetInt32(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    items);
                entry = (header, items);
                grouped[indentId] = entry;
            }

            entry.Items.Add(new VendorIndentSkuDto(
                r.GetInt32(5),
                r.GetString(6),
                r.GetString(7),
                Convert.ToDecimal(r.GetValue(8)),
                Convert.ToDecimal(r.GetValue(9)),
                Convert.ToDecimal(r.GetValue(10))));
        }

        return grouped.Values.Select(x => x.Header).ToList();
    }

    public async Task<VendorSyncResultDto> SyncFromErpAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);
        return await SyncVendorFromErpInternalAsync(conn, vendorId, ct);
    }

    private async Task EnsureSyncedIfEmptyAsync(SqlConnection conn, int vendorId, CancellationToken ct)
    {
        await using var chk = new SqlCommand(
            "SELECT COUNT(1) FROM dbo.VC_Vendor_Invoices WHERE VendorId = @VendorId;", conn);
        chk.Parameters.AddWithValue("@VendorId", vendorId);
        var count = Convert.ToInt32(await chk.ExecuteScalarAsync(ct));
        if (count == 0)
        {
            await SyncVendorFromErpInternalAsync(conn, vendorId, ct);
        }
    }

    private static async Task<VendorSyncResultDto> SyncVendorFromErpInternalAsync(
        SqlConnection conn,
        int vendorId,
        CancellationToken ct)
    {
        int syncedInvoices = 0;
        int syncedItems = 0;
        int syncedPayments = 0;

        const string erpSql = """
            SELECT
                pv.Purchase_Voucher_ID,
                ISNULL(pv.Voucher_No, CONCAT('PV-', pv.Purchase_Voucher_ID)) AS Voucher_No,
                pv.Purchase_Date,
                pv.Invoice_Date,
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN '-' ELSE CONCAT('Outlet #', pv.Outlet_ID) END) AS Outlet_Name,
                pv.PO_ID,
                ISNULL(pv.Invoice_Value, 0) AS Invoice_Value,
                ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) AS Total_Price,
                ISNULL(pv.Head_Verified, 0) AS Head_Verified,
                ISNULL(pv.isReturn, 0) AS IsReturn,
                pv.Verified_By,
                pv.Verified_DateTime,
                pv.Remarks,
                pv.File1_URL,
                ISNULL(pv.InvoiceReceipt_value, 0) AS PaidAmount,
                pv.CreatedBy,
                pv.CreatedAt,
                pv.ModifiedBy,
                pv.ModifiedAt
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID = @VendorId
            ORDER BY pv.Purchase_Voucher_ID;
            """;

        var vouchers = new List<(
            long VoucherId, string VoucherNo, DateTime? PurchaseDate, string? InvoiceDate,
            int? OutletId, string OutletName, int? PoId, decimal InvoiceValue, decimal TotalPrice,
            int HeadVerified, int IsReturn, string? VerifiedBy, DateTime? VerifiedDateTime,
            string? Remarks, string? FileUrl, decimal ErpPaid, string? CreatedBy, DateTime? CreatedAt,
            string? ModifiedBy, DateTime? ModifiedAt)>();

        await using (var cmd = new SqlCommand(erpSql, conn))
        {
            cmd.Parameters.AddWithValue("@VendorId", vendorId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                vouchers.Add((
                    r.GetInt64(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetDateTime(2),
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetInt32(4),
                    r.GetString(5),
                    r.IsDBNull(6) ? null : r.GetInt32(6),
                    Convert.ToDecimal(r.GetValue(7)),
                    Convert.ToDecimal(r.GetValue(8)),
                    r.GetInt32(9),
                    r.GetInt32(10),
                    r.IsDBNull(11) ? null : r.GetString(11),
                    r.IsDBNull(12) ? null : r.GetDateTime(12),
                    r.IsDBNull(13) ? null : r.GetString(13),
                    r.IsDBNull(14) ? null : r.GetString(14),
                    Convert.ToDecimal(r.GetValue(15)),
                    r.IsDBNull(16) ? null : r.GetString(16),
                    r.IsDBNull(17) ? null : r.GetDateTime(17),
                    r.IsDBNull(18) ? null : r.GetString(18),
                    r.IsDBNull(19) ? null : r.GetDateTime(19)));
            }
        }

        foreach (var v in vouchers)
        {
            long? existingInvoiceId = null;
            await using (var findCmd = new SqlCommand(
                "SELECT TOP 1 InvoiceId FROM dbo.VC_Vendor_Invoices WHERE PurchaseVoucherId = @VoucherId;", conn))
            {
                findCmd.Parameters.AddWithValue("@VoucherId", v.VoucherId);
                var obj = await findCmd.ExecuteScalarAsync(ct);
                if (obj is not null && obj != DBNull.Value)
                    existingInvoiceId = Convert.ToInt64(obj);
            }

            if (existingInvoiceId is null)
            {
                const string insertVcInvSql = """
                    INSERT INTO dbo.VC_Vendor_Invoices
                    (
                        PurchaseVoucherId, VendorId, VoucherNo, PurchaseDate, InvoiceDate,
                        OutletId, OutletName, PoId, InvoiceValue, TotalPrice,
                        HeadVerified, IsReturn, VerifiedBy, VerifiedDateTime, Remarks,
                        FileUrl, SourceSystem, CreatedBy, CreatedAtUtc, LastSyncedAtUtc
                    )
                    OUTPUT INSERTED.InvoiceId
                    VALUES
                    (
                        @VoucherId, @VendorId, @VoucherNo, @PurchaseDate, @InvoiceDate,
                        @OutletId, @OutletName, @PoId, @InvoiceValue, @TotalPrice,
                        @HeadVerified, @IsReturn, @VerifiedBy, @VerifiedDateTime, @Remarks,
                        @FileUrl, N'ERP Sync', @CreatedBy, ISNULL(@CreatedAt, SYSUTCDATETIME()), SYSUTCDATETIME()
                    );
                    """;

                long newInvoiceId;
                await using (var insCmd = new SqlCommand(insertVcInvSql, conn))
                {
                    insCmd.Parameters.AddWithValue("@VoucherId", v.VoucherId);
                    insCmd.Parameters.AddWithValue("@VendorId", vendorId);
                    insCmd.Parameters.AddWithValue("@VoucherNo", v.VoucherNo);
                    insCmd.Parameters.AddWithValue("@PurchaseDate", (object?)v.PurchaseDate ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@InvoiceDate", (object?)v.InvoiceDate ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@OutletId", (object?)v.OutletId ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@OutletName", v.OutletName);
                    insCmd.Parameters.AddWithValue("@PoId", (object?)v.PoId ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@InvoiceValue", v.InvoiceValue);
                    insCmd.Parameters.AddWithValue("@TotalPrice", v.TotalPrice);
                    insCmd.Parameters.AddWithValue("@HeadVerified", v.HeadVerified);
                    insCmd.Parameters.AddWithValue("@IsReturn", v.IsReturn);
                    insCmd.Parameters.AddWithValue("@VerifiedBy", (object?)v.VerifiedBy ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@VerifiedDateTime", (object?)v.VerifiedDateTime ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@Remarks", (object?)v.Remarks ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@FileUrl", (object?)v.FileUrl ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@CreatedBy", (object?)v.CreatedBy ?? DBNull.Value);
                    insCmd.Parameters.AddWithValue("@CreatedAt", (object?)v.CreatedAt ?? DBNull.Value);
                    newInvoiceId = Convert.ToInt64(await insCmd.ExecuteScalarAsync(ct));
                }
                syncedInvoices++;

                const string copyItemsSql = """
                    INSERT INTO dbo.VC_Vendor_Invoice_Items
                    (
                        InvoiceId, PurchaseId, RmId, RmCode, RmName,
                        Quantity, UnitPrice, TaxableAmount, TaxAmount, LineTotal
                    )
                    SELECT
                        @InvoiceId,
                        p.Purchase_ID,
                        p.RM_ID,
                        ISNULL(rm.RM_Code, CAST(p.RM_ID AS varchar(20))),
                        ISNULL(rm.RM_Name, CONCAT('Material #', p.RM_ID)),
                        CAST(ISNULL(p.Quantity, 0) AS DECIMAL(18, 4)),
                        CAST(ISNULL(p.Unit_Price, 0) AS DECIMAL(18, 4)),
                        CAST(ISNULL(p.Price, 0) AS DECIMAL(18, 2)),
                        CAST(ISNULL(p.Tax, 0) AS DECIMAL(18, 2)),
                        CAST(ISNULL(p.Total, 0) AS DECIMAL(18, 2))
                    FROM dbo.K_Purchases p
                    LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = p.RM_ID
                    WHERE p.Purchase_Voucher_ID = @VoucherId;
                    """;
                await using (var copyCmd = new SqlCommand(copyItemsSql, conn))
                {
                    copyCmd.Parameters.AddWithValue("@InvoiceId", newInvoiceId);
                    copyCmd.Parameters.AddWithValue("@VoucherId", v.VoucherId);
                    syncedItems += await copyCmd.ExecuteNonQueryAsync(ct);
                }
            }
            else
            {
                const string updateVcInvSql = """
                    UPDATE dbo.VC_Vendor_Invoices
                    SET HeadVerified = @HeadVerified,
                        IsReturn = @IsReturn,
                        VerifiedBy = @VerifiedBy,
                        VerifiedDateTime = @VerifiedDateTime,
                        FileUrl = COALESCE(FileUrl, @FileUrl),
                        LastSyncedAtUtc = SYSUTCDATETIME()
                    WHERE InvoiceId = @InvoiceId;
                    """;
                await using var updCmd = new SqlCommand(updateVcInvSql, conn);
                updCmd.Parameters.AddWithValue("@HeadVerified", v.HeadVerified);
                updCmd.Parameters.AddWithValue("@IsReturn", v.IsReturn);
                updCmd.Parameters.AddWithValue("@VerifiedBy", (object?)v.VerifiedBy ?? DBNull.Value);
                updCmd.Parameters.AddWithValue("@VerifiedDateTime", (object?)v.VerifiedDateTime ?? DBNull.Value);
                updCmd.Parameters.AddWithValue("@FileUrl", (object?)v.FileUrl ?? DBNull.Value);
                updCmd.Parameters.AddWithValue("@InvoiceId", existingInvoiceId.Value);
                await updCmd.ExecuteNonQueryAsync(ct);
            }

            if (v.ErpPaid > 0m)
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
        }

        return new VendorSyncResultDto(syncedInvoices, syncedItems, syncedPayments, DateTime.UtcNow);
    }

    public async Task<IReadOnlyList<VendorInvoiceDto>> GetInvoicesAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        await EnsureSyncedIfEmptyAsync(conn, vendorId, ct);

        const string sql = """
            SELECT TOP 200
                ISNULL(PurchaseVoucherId, InvoiceId) AS EffectiveId,
                VoucherNo,
                PurchaseDate,
                InvoiceDate,
                OutletId,
                ISNULL(OutletName, CASE WHEN OutletId IS NULL THEN '-' ELSE CONCAT('Outlet #', OutletId) END) AS OutletName,
                PoId,
                InvoiceValue,
                TotalPrice,
                HeadVerified,
                IsReturn,
                VerifiedBy,
                VerifiedDateTime,
                Remarks,
                FileUrl,
                CreatedAtUtc
            FROM dbo.VC_Vendor_Invoices
            WHERE VendorId = @VendorId
            ORDER BY InvoiceId DESC;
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
                ISNULL(i.PurchaseId, i.InvoiceItemId) AS LineId,
                i.RmId,
                ISNULL(i.RmCode, CAST(i.RmId AS varchar(20))) AS RmCode,
                ISNULL(i.RmName, CONCAT('Material #', i.RmId)) AS RmName,
                i.Quantity,
                i.UnitPrice,
                i.TaxableAmount,
                i.TaxAmount,
                i.LineTotal
            FROM dbo.VC_Vendor_Invoice_Items i
            INNER JOIN dbo.VC_Vendor_Invoices h ON h.InvoiceId = i.InvoiceId
            WHERE h.VendorId = @VendorId
              AND (h.PurchaseVoucherId = @VoucherId OR h.InvoiceId = @VoucherId)
            ORDER BY i.InvoiceItemId;
            """;

        await using var cmd = new SqlCommand(linesSql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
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

    public async Task<(bool Success, string? Error, long? PurchaseVoucherId)> CreateInvoiceAsync(
        int vendorId,
        string actorEmail,
        CreateVendorInvoiceRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.VoucherNo) || req.Items is null || req.Items.Count == 0)
            return (false, "Invoice number and at least one item are required.", null);

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        // 1. Validate vendor is active in dbo.K_Vendors
        await using (var vCmd = new SqlCommand("SELECT Status FROM dbo.K_Vendors WHERE Vendor_ID = @VendorId;", conn))
        {
            vCmd.Parameters.AddWithValue("@VendorId", vendorId);
            var statusObj = await vCmd.ExecuteScalarAsync(ct);
            if (statusObj is null || statusObj == DBNull.Value)
                return (false, "Vendor record not found in dbo.K_Vendors.", null);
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
                    priceChanges.Add($"RM#{item.RmId}: ₹{poRate:0.##} -> ₹{item.UnitPrice:0.##}");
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
                    Invoice_Date, Invoice_Value, CreatedBy, CreatedAt
                )
                OUTPUT INSERTED.Purchase_Voucher_ID INTO @InsertedVoucherIds (Purchase_Voucher_ID)
                VALUES
                (
                    @VoucherNo, @VendorId, @PurchaseDate, @TotalPrice, 0,
                    @PoId, @Remarks, 0, @OutletId, 0,
                    @InvoiceDate, @InvoiceValue, @CreatedBy, SYSUTCDATETIME()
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

            const string insertVcHeaderSql = """
                INSERT INTO dbo.VC_Vendor_Invoices
                (
                    PurchaseVoucherId, VendorId, VoucherNo, PurchaseDate, InvoiceDate,
                    OutletId, OutletName, PoId, InvoiceValue, TotalPrice,
                    HeadVerified, IsReturn, Remarks, PriceVarianceReason,
                    SourceSystem, CreatedBy, CreatedAtUtc, LastSyncedAtUtc
                )
                OUTPUT INSERTED.InvoiceId
                VALUES
                (
                    @VoucherId, @VendorId, @VoucherNo, @PurchaseDate, @InvoiceDate,
                    @OutletId,
                    ISNULL((SELECT TOP 1 Outlet_Name FROM dbo.Outlets WHERE Outlet_ID = @OutletId), CONCAT('Outlet #', @OutletId)),
                    @PoId, @InvoiceValue, @TotalPrice,
                    0, 0, @Remarks, @PriceVarianceReason,
                    N'Portal', @CreatedBy, SYSUTCDATETIME(), SYSUTCDATETIME()
                );
                """;

            long vcInvoiceId;
            await using (var vcCmd = new SqlCommand(insertVcHeaderSql, conn, (SqlTransaction)tx))
            {
                vcCmd.Parameters.AddWithValue("@VoucherId", voucherId);
                vcCmd.Parameters.AddWithValue("@VendorId", vendorId);
                vcCmd.Parameters.AddWithValue("@VoucherNo", req.VoucherNo.Trim());
                vcCmd.Parameters.AddWithValue("@PurchaseDate", DateTime.UtcNow);
                vcCmd.Parameters.AddWithValue("@InvoiceDate", req.InvoiceDate);
                vcCmd.Parameters.AddWithValue("@OutletId", req.OutletId);
                vcCmd.Parameters.AddWithValue("@PoId", (object?)req.PoId ?? DBNull.Value);
                vcCmd.Parameters.AddWithValue("@InvoiceValue", totalPrice);
                vcCmd.Parameters.AddWithValue("@TotalPrice", totalPrice);
                vcCmd.Parameters.AddWithValue("@Remarks", (object?)finalRemarks ?? DBNull.Value);
                vcCmd.Parameters.AddWithValue("@PriceVarianceReason", string.IsNullOrWhiteSpace(req.PriceVarianceReason) ? DBNull.Value : req.PriceVarianceReason.Trim());
                vcCmd.Parameters.AddWithValue("@CreatedBy", actorEmail);
                vcInvoiceId = Convert.ToInt64(await vcCmd.ExecuteScalarAsync(ct));
            }

            const string insertVcLineSql = """
                INSERT INTO dbo.VC_Vendor_Invoice_Items
                (
                    InvoiceId, PurchaseId, RmId, RmCode, RmName,
                    Quantity, UnitPrice, TaxableAmount, TaxAmount, LineTotal
                )
                SELECT
                    @InvoiceId, NULL, @RmId,
                    ISNULL(rm.RM_Code, CAST(@RmId AS varchar(20))),
                    ISNULL(rm.RM_Name, CONCAT('Material #', @RmId)),
                    @Qty, @UnitPrice, @Taxable, @Tax, @Total
                FROM (SELECT @RmId AS RmId) x
                LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = x.RmId;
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

                await using var vclCmd = new SqlCommand(insertVcLineSql, conn, (SqlTransaction)tx);
                vclCmd.Parameters.AddWithValue("@InvoiceId", vcInvoiceId);
                vclCmd.Parameters.AddWithValue("@RmId", item.RmId);
                vclCmd.Parameters.AddWithValue("@Qty", item.Quantity);
                vclCmd.Parameters.AddWithValue("@UnitPrice", item.UnitPrice);
                vclCmd.Parameters.AddWithValue("@Taxable", taxable);
                vclCmd.Parameters.AddWithValue("@Tax", tax);
                vclCmd.Parameters.AddWithValue("@Total", total);
                await vclCmd.ExecuteNonQueryAsync(ct);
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
            """
            UPDATE dbo.VC_Vendor_Invoices
            SET FileUrl = @Url, ModifiedBy = @By, ModifiedAtUtc = SYSUTCDATETIME()
            WHERE VendorId = @VendorId AND (PurchaseVoucherId = @Id OR InvoiceId = @Id);

            UPDATE dbo.K_Purchase_Vouchers
            SET File1_URL = @Url, ModifiedBy = @By, ModifiedAt = SYSUTCDATETIME()
            WHERE Purchase_Voucher_ID = @Id AND Vendor_ID = @VendorId;
            """, conn))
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

        await EnsureSyncedIfEmptyAsync(conn, vendorId, ct);

        var txByVoucher = await LoadTransactionsByVendorAsync(conn, vendorId, null, ct);

        const string sql = """
            SELECT TOP 200
                ISNULL(PurchaseVoucherId, InvoiceId) AS EffectiveId,
                VoucherNo,
                ISNULL(OutletName, CASE WHEN OutletId IS NULL THEN '-' ELSE CONCAT('Outlet #', OutletId) END) AS OutletName,
                TotalPrice AS InvoiceAmount,
                ISNULL(ModifiedAtUtc, CreatedAtUtc) AS LastUpdatedAt,
                Remarks
            FROM dbo.VC_Vendor_Invoices
            WHERE VendorId = @VendorId
            ORDER BY InvoiceId DESC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@VendorId", vendorId);
        var list = new List<VendorPaymentDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var voucherId = r.GetInt64(0);
            var invAmt = Convert.ToDecimal(r.GetValue(3));
            var modifiedAt = r.IsDBNull(4) ? (DateTime?)null : r.GetDateTime(4);
            var remarks = r.IsDBNull(5) ? null : r.GetString(5);

            txByVoucher.TryGetValue(voucherId, out var txs);
            var hasLedger = txs is { Count: > 0 };
            var paidAmt = hasLedger ? txs!.Sum(t => t.PaidAmount) : 0m;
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
            return (false, "PurchaseVoucherId is required.", null);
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
            string voucherNo;
            int? outletId;
            string? outletName;

            const string voucherSql = """
                SELECT TOP 1
                    TotalPrice AS InvoiceAmount,
                    VoucherNo,
                    OutletId,
                    OutletName
                FROM dbo.VC_Vendor_Invoices
                WHERE VendorId = @VendorId
                  AND (PurchaseVoucherId = @VoucherId OR InvoiceId = @VoucherId);
                """;

            await using (var vCmd = new SqlCommand(voucherSql, conn, (SqlTransaction)tx))
            {
                vCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                vCmd.Parameters.AddWithValue("@VendorId", vendorId);
                await using var vr = await vCmd.ExecuteReaderAsync(ct);
                if (!await vr.ReadAsync(ct))
                    return (false, "Invoice not found for this vendor. Try syncing from ERP first.", null);

                invoiceAmount = Convert.ToDecimal(vr.GetValue(0));
                voucherNo = vr.GetString(1);
                outletId = vr.IsDBNull(2) ? null : vr.GetInt32(2);
                outletName = vr.IsDBNull(3) ? null : vr.GetString(3);
            }

            decimal alreadyPaid = 0m;
            const string sumSql = """
                SELECT ISNULL(SUM(PaidAmount), 0)
                FROM dbo.VC_Vendor_Payments
                WHERE PurchaseVoucherId = @VoucherId AND VendorId = @VendorId;
                """;
            await using (var sCmd = new SqlCommand(sumSql, conn, (SqlTransaction)tx))
            {
                sCmd.Parameters.AddWithValue("@VoucherId", req.PurchaseVoucherId);
                sCmd.Parameters.AddWithValue("@VendorId", vendorId);
                alreadyPaid = Convert.ToDecimal(await sCmd.ExecuteScalarAsync(ct));
            }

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

    public async Task<IReadOnlyList<VendorPurchaseOrderDto>> GetPurchaseOrdersAsync(int vendorId, CancellationToken ct)
    {
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT TOP 100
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
}
