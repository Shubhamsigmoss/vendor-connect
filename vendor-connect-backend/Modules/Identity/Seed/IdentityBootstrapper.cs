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

            IF OBJECT_ID(N'dbo.VC_User_Roles', N'U') IS NOT NULL
                DROP TABLE dbo.VC_User_Roles;

            IF OBJECT_ID(N'dbo.VC_Roles', N'U') IS NOT NULL
                DROP TABLE dbo.VC_Roles;

            IF OBJECT_ID(N'dbo.VC_Audit_Logs', N'U') IS NOT NULL
                DROP TABLE dbo.VC_Audit_Logs;

            IF OBJECT_ID(N'dbo.VC_Role_UiControls', N'U') IS NOT NULL
                DROP TABLE dbo.VC_Role_UiControls;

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

            IF OBJECT_ID(N'dbo.VC_Vendor_Invoices', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_Vendor_Invoices (
                    InvoiceId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    PurchaseVoucherId BIGINT NULL,
                    VendorId INT NOT NULL,
                    VoucherNo NVARCHAR(100) NOT NULL,
                    PurchaseDate DATETIME2 NULL,
                    InvoiceDate NVARCHAR(30) NULL,
                    OutletId INT NULL,
                    OutletName NVARCHAR(200) NULL,
                    PoId INT NULL,
                    InvoiceValue DECIMAL(18, 2) NOT NULL DEFAULT 0,
                    TotalPrice DECIMAL(18, 2) NOT NULL DEFAULT 0,
                    HeadVerified INT NOT NULL DEFAULT 0,
                    IsReturn INT NOT NULL DEFAULT 0,
                    VerifiedBy NVARCHAR(256) NULL,
                    VerifiedDateTime DATETIME2 NULL,
                    Remarks NVARCHAR(1000) NULL,
                    PriceVarianceReason NVARCHAR(300) NULL,
                    FileUrl NVARCHAR(500) NULL,
                    SourceSystem NVARCHAR(50) NOT NULL DEFAULT N'Portal',
                    CustomDataJson NVARCHAR(MAX) NULL,
                    CreatedBy NVARCHAR(256) NULL,
                    CreatedAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    ModifiedBy NVARCHAR(256) NULL,
                    ModifiedAtUtc DATETIME2 NULL,
                    LastSyncedAtUtc DATETIME2 NULL
                );
                CREATE UNIQUE INDEX UX_VC_Vendor_Invoices_PurchaseVoucherId
                    ON dbo.VC_Vendor_Invoices(PurchaseVoucherId)
                    WHERE PurchaseVoucherId IS NOT NULL;
                CREATE INDEX IX_VC_Vendor_Invoices_Vendor_Voucher
                    ON dbo.VC_Vendor_Invoices(VendorId, InvoiceId DESC);
            END;

            IF OBJECT_ID(N'dbo.VC_Vendor_Invoice_Items', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VC_Vendor_Invoice_Items (
                    InvoiceItemId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    InvoiceId BIGINT NOT NULL,
                    PurchaseId BIGINT NULL,
                    RmId INT NOT NULL,
                    RmCode NVARCHAR(50) NULL,
                    RmName NVARCHAR(250) NULL,
                    Quantity DECIMAL(18, 4) NOT NULL DEFAULT 0,
                    UnitPrice DECIMAL(18, 4) NOT NULL DEFAULT 0,
                    TaxableAmount DECIMAL(18, 2) NOT NULL DEFAULT 0,
                    TaxAmount DECIMAL(18, 2) NOT NULL DEFAULT 0,
                    LineTotal DECIMAL(18, 2) NOT NULL DEFAULT 0,
                    CustomNotes NVARCHAR(500) NULL
                );
                CREATE INDEX IX_VC_Vendor_Invoice_Items_InvoiceId
                    ON dbo.VC_Vendor_Invoice_Items(InvoiceId);
            END;

            -- Keep dbo.K_Purchase_Vouchers trigger-free; sync runs via API instead of DB trigger.
            IF OBJECT_ID(N'dbo.TR_K_Purchase_Vouchers_SyncVendorPayments', N'TR') IS NOT NULL
                DROP TRIGGER dbo.TR_K_Purchase_Vouchers_SyncVendorPayments;

            -- Backfill existing ERP vouchers into dbo.VC_Vendor_Invoices (idempotent).
            INSERT INTO dbo.VC_Vendor_Invoices
            (
                PurchaseVoucherId, VendorId, VoucherNo, PurchaseDate, InvoiceDate,
                OutletId, OutletName, PoId, InvoiceValue, TotalPrice,
                HeadVerified, IsReturn, VerifiedBy, VerifiedDateTime, Remarks,
                FileUrl, SourceSystem, CreatedBy, CreatedAtUtc, LastSyncedAtUtc
            )
            SELECT
                pv.Purchase_Voucher_ID,
                pv.Vendor_ID,
                ISNULL(pv.Voucher_No, CONCAT(N'PV-', pv.Purchase_Voucher_ID)),
                pv.Purchase_Date,
                pv.Invoice_Date,
                pv.Outlet_ID,
                ISNULL(o.Outlet_Name, CASE WHEN pv.Outlet_ID IS NULL THEN N'-' ELSE CONCAT(N'Outlet #', pv.Outlet_ID) END),
                pv.PO_ID,
                ISNULL(pv.Invoice_Value, 0),
                ISNULL(pv.Total_Price, ISNULL(pv.Invoice_Value, 0)),
                ISNULL(pv.Head_Verified, 0),
                ISNULL(pv.isReturn, 0),
                pv.Verified_By,
                pv.Verified_DateTime,
                pv.Remarks,
                pv.File1_URL,
                N'ERP Sync',
                pv.CreatedBy,
                ISNULL(pv.CreatedAt, SYSUTCDATETIME()),
                SYSUTCDATETIME()
            FROM dbo.K_Purchase_Vouchers pv
            LEFT JOIN dbo.Outlets o ON o.Outlet_ID = pv.Outlet_ID
            WHERE pv.Vendor_ID IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.VC_Vendor_Invoices vc
                  WHERE vc.PurchaseVoucherId = pv.Purchase_Voucher_ID
              );

            -- Backfill existing ERP line items into dbo.VC_Vendor_Invoice_Items (idempotent).
            INSERT INTO dbo.VC_Vendor_Invoice_Items
            (
                InvoiceId, PurchaseId, RmId, RmCode, RmName,
                Quantity, UnitPrice, TaxableAmount, TaxAmount, LineTotal
            )
            SELECT
                vc.InvoiceId,
                p.Purchase_ID,
                p.RM_ID,
                ISNULL(rm.RM_Code, CAST(p.RM_ID AS NVARCHAR(50))),
                ISNULL(rm.RM_Name, CONCAT(N'Material #', p.RM_ID)),
                CAST(ISNULL(p.Quantity, 0) AS DECIMAL(18, 4)),
                CAST(ISNULL(p.Unit_Price, 0) AS DECIMAL(18, 4)),
                CAST(ISNULL(p.Price, 0) AS DECIMAL(18, 2)),
                CAST(ISNULL(p.Tax, 0) AS DECIMAL(18, 2)),
                CAST(ISNULL(p.Total, 0) AS DECIMAL(18, 2))
            FROM dbo.VC_Vendor_Invoices vc
            INNER JOIN dbo.K_Purchases p ON p.Purchase_Voucher_ID = vc.PurchaseVoucherId
            LEFT JOIN dbo.K_RawMaterials_Master rm ON rm.RM_ID = p.RM_ID
            WHERE vc.PurchaseVoucherId IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.VC_Vendor_Invoice_Items vi
                  WHERE vi.InvoiceId = vc.InvoiceId
              );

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
            SET vp.VoucherNo = ISNULL(vp.VoucherNo, vc.VoucherNo),
                vp.OutletId = ISNULL(vp.OutletId, vc.OutletId),
                vp.OutletName = ISNULL(vp.OutletName, vc.OutletName),
                vp.InvoiceAmount = ISNULL(vp.InvoiceAmount, vc.TotalPrice)
            FROM dbo.VC_Vendor_Payments vp
            INNER JOIN dbo.VC_Vendor_Invoices vc ON vc.PurchaseVoucherId = vp.PurchaseVoucherId
            WHERE vp.VoucherNo IS NULL
               OR vp.OutletName IS NULL
               OR vp.InvoiceAmount IS NULL;

            DELETE FROM dbo.VC_AuthSessions
            WHERE RolesCsv LIKE '%VC_SUPER_ADMIN%'
               OR Email = N'superadmin@agave.local';

            DELETE FROM dbo.VC_Users
            WHERE Email = N'superadmin@agave.local'
               OR FullName = N'Agave Super Admin';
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
