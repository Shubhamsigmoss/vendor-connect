using Microsoft.EntityFrameworkCore;
using VendorConnect.Api.Data;

namespace VendorConnect.Api.Modules.Identity.Seed;

public static class IdentityBootstrapper
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VendorConnectDbContext>();

        // Keep only VC_Users and VC_AuthSessions in AGAVEWEBCLOUD; drop legacy role/audit/UI-control tables and remove any super admin records.
        const string syncSchemaSql = """
            IF OBJECT_ID(N'dbo.VC_Users', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_Users (
                    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    Email NVARCHAR(256) NOT NULL UNIQUE,
                    FullName NVARCHAR(200) NOT NULL,
                    PasswordHash NVARCHAR(256) NOT NULL,
                    VendorId INT NULL,
                    VendorName NVARCHAR(256) NULL,
                    IsActive BIT NOT NULL DEFAULT 1,
                    CreatedByUserId INT NULL,
                    CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    LastLoginAtUtc DATETIME2 NULL
                );
                CREATE INDEX IX_VC_Users_VendorId ON dbo.VC_Users(VendorId);
            END;

            IF OBJECT_ID(N'dbo.VC_AuthSessions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_AuthSessions (
                    SessionId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    UserId INT NOT NULL,
                    Email NVARCHAR(256) NOT NULL,
                    FullName NVARCHAR(200) NOT NULL,
                    VendorId INT NULL,
                    VendorName NVARCHAR(256) NULL,
                    RolesCsv NVARCHAR(500) NOT NULL,
                    CreatedAtUtc DATETIME2 NOT NULL,
                    ExpiresAtUtc DATETIME2 NOT NULL,
                    CurrentRefreshTokenHash BINARY(32) NOT NULL,
                    PreviousRefreshTokenHash BINARY(32) NULL
                );
                CREATE UNIQUE INDEX UX_VC_AuthSessions_CurrentRefreshTokenHash ON dbo.VC_AuthSessions(CurrentRefreshTokenHash);
                CREATE INDEX IX_VC_AuthSessions_UserId ON dbo.VC_AuthSessions(UserId);
                CREATE INDEX IX_VC_AuthSessions_ExpiresAtUtc ON dbo.VC_AuthSessions(ExpiresAtUtc);
            END;

            IF OBJECT_ID(N'dbo.VC_Vendor_Payments', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_Vendor_Payments (
                    PaymentId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    PurchaseVoucherId BIGINT NOT NULL,
                    VendorId INT NOT NULL,
                    BrandId INT NULL,
                    BrandName NVARCHAR(200) NULL,
                    VoucherNo NVARCHAR(100) NULL,
                    OutletId INT NULL,
                    OutletName NVARCHAR(200) NULL,
                    InvoiceAmount DECIMAL(18, 2) NULL,
                    PaidAmount DECIMAL(18, 2) NOT NULL,
                    PaymentType NVARCHAR(30) NOT NULL,
                    PaymentSource NVARCHAR(100) NOT NULL,
                    ReferenceNo NVARCHAR(100) NULL,
                    PaymentDate DATETIME2 NOT NULL,
                    Remarks NVARCHAR(500) NULL,
                    SourceSystem NVARCHAR(50) NOT NULL DEFAULT N'Portal',
                    CustomDataJson NVARCHAR(MAX) NULL,
                    CreatedBy NVARCHAR(256) NULL,
                    CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_VC_Vendor_Payments_PurchaseVoucherId ON dbo.VC_Vendor_Payments(PurchaseVoucherId);
                CREATE INDEX IX_VC_Vendor_Payments_Vendor_Date ON dbo.VC_Vendor_Payments(VendorId, PaymentDate DESC);
            END;

            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'BrandId') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD BrandId INT NULL;
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'VoucherNo') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD VoucherNo NVARCHAR(100) NULL;
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'OutletId') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD OutletId INT NULL;
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'OutletName') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD OutletName NVARCHAR(200) NULL;
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'InvoiceAmount') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD InvoiceAmount DECIMAL(18, 2) NULL;
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'SourceSystem') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD SourceSystem NVARCHAR(50) NOT NULL DEFAULT N'Portal';
            IF COL_LENGTH(N'dbo.VC_Vendor_Payments', N'CustomDataJson') IS NULL
                ALTER TABLE dbo.VC_Vendor_Payments ADD CustomDataJson NVARCHAR(MAX) NULL;

            -- Keep dbo.K_Purchase_Vouchers trigger-free; payment sync runs via API/backfill instead of DB trigger.
            IF OBJECT_ID(N'dbo.TR_K_Purchase_Vouchers_SyncVendorPayments', N'TR') IS NOT NULL
                DROP TRIGGER dbo.TR_K_Purchase_Vouchers_SyncVendorPayments;

            -- Backfill existing ERP paid amounts into dbo.VC_Vendor_Payments (idempotent).
            INSERT INTO dbo.VC_Vendor_Payments
            (
                PurchaseVoucherId, VendorId, BrandId, BrandName,
                VoucherNo, OutletId, OutletName, InvoiceAmount,
                PaidAmount, PaymentType, PaymentSource, ReferenceNo,
                PaymentDate, Remarks, SourceSystem, CreatedBy, CreatedAtUtc
            )
            SELECT
                pv.Purchase_Voucher_ID,
                pv.Vendor_ID,
                NULL,
                NULL,
                ISNULL(pv.Voucher_No, CONCAT(N'PV-', pv.Purchase_Voucher_ID)),
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN N'-' ELSE CONCAT(N'Outlet #', pv.Outlet_ID) END),
                ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)),
                CAST(ISNULL(pv.InvoiceReceipt_value, 0) - ISNULL(vp.LedgerPaid, 0) AS DECIMAL(18, 2)),
                CASE
                    WHEN ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)) > 0
                         AND ISNULL(pv.InvoiceReceipt_value, 0) >= ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0))
                    THEN N'Full'
                    ELSE N'Partial'
                END,
                N'ERP Sync',
                NULL,
                COALESCE(pv.ModifiedAt, pv.CreatedAt, SYSUTCDATETIME()),
                pv.Remarks,
                N'ERP Sync',
                ISNULL(pv.ModifiedBy, N'ERP'),
                SYSUTCDATETIME()
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            OUTER APPLY (
                SELECT ISNULL(SUM(PaidAmount), 0) AS LedgerPaid
                FROM dbo.VC_Vendor_Payments p
                WHERE p.PurchaseVoucherId = pv.Purchase_Voucher_ID
            ) vp
            WHERE pv.Vendor_ID IS NOT NULL
              AND ISNULL(pv.InvoiceReceipt_value, 0) > ISNULL(vp.LedgerPaid, 0);

            -- Enrich any existing VC_Vendor_Payments rows missing VoucherNo / OutletName / InvoiceAmount.
            UPDATE vp
            SET vp.VoucherNo = ISNULL(vp.VoucherNo, ISNULL(pv.Voucher_No, CONCAT(N'PV-', pv.Purchase_Voucher_ID))),
                vp.OutletId = ISNULL(vp.OutletId, pv.Outlet_ID),
                vp.OutletName = ISNULL(vp.OutletName, ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN N'-' ELSE CONCAT(N'Outlet #', pv.Outlet_ID) END)),
                vp.InvoiceAmount = ISNULL(vp.InvoiceAmount, ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)))
            FROM dbo.VC_Vendor_Payments vp
            INNER JOIN dbo.K_Purchase_Vouchers pv ON pv.Purchase_Voucher_ID = vp.PurchaseVoucherId
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE vp.VoucherNo IS NULL
               OR vp.OutletName IS NULL
               OR vp.InvoiceAmount IS NULL;

            DELETE FROM dbo.VC_AuthSessions
            WHERE RolesCsv LIKE '%VC_SUPER_ADMIN%'
               OR Email = N'superadmin@agave.local';

            DELETE FROM dbo.VC_Users
            WHERE Email = N'superadmin@agave.local'
               OR FullName = N'Agave Super Admin';

            IF OBJECT_ID(N'dbo.VC_Vendor_AuditLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_Vendor_AuditLogs (
                    AuditLogId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    VendorId INT NULL,
                    UserId INT NULL,
                    ActorEmail NVARCHAR(256) NULL,
                    Action NVARCHAR(100) NOT NULL,
                    EntityType NVARCHAR(100) NULL,
                    EntityId NVARCHAR(100) NULL,
                    DetailsJson NVARCHAR(MAX) NULL,
                    IpAddress NVARCHAR(64) NULL,
                    UserAgent NVARCHAR(500) NULL,
                    Status NVARCHAR(30) NOT NULL DEFAULT N'Success',
                    CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_VC_Vendor_AuditLogs_Vendor_Date ON dbo.VC_Vendor_AuditLogs(VendorId, CreatedAtUtc DESC);
                CREATE INDEX IX_VC_Vendor_AuditLogs_Action_Date ON dbo.VC_Vendor_AuditLogs(Action, CreatedAtUtc DESC);
            END;
            """;

        try
        {
            await db.Database.ExecuteSqlRawAsync(syncSchemaSql);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "IdentityBootstrapper skipped or failed to initialize VC_* tables. Check ConnectionStrings:AgaveDb.");
        }
    }
}
