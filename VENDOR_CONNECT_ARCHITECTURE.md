# Vendor Connect — Complete Architecture, Flow Diagrams & Database Tables

## 1. System Architecture & Data Flow Diagram

```mermaid
flowchart TD
    UI["Vendor Connect Frontend (React + Vite)"]
    API["Vendor Connect Backend (.NET 10 Web API)"]

    subgraph PortalDB["Portal-Owned Tables (VC_*)"]
        VCU["dbo.VC_Users"]
        VCS["dbo.VC_AuthSessions"]
        VCI["dbo.VC_Vendor_Invoices"]
        VCII["dbo.VC_Vendor_Invoice_Items"]
        VCP["dbo.VC_Vendor_Payments"]
    end

    subgraph ErpDB["Shared Agave ERP Tables"]
        KPV["dbo.K_Purchase_Vouchers"]
        KP["dbo.K_Purchases"]
        KGD["dbo.K_GRN_Documents"]
        KPO["dbo.K_Purchase_Orders / Items"]
        KIND["dbo.K_Outlet_RMIndents / Items"]
        KCAT["dbo.K_Vendors / Outlets / Brands / SKUs"]
    end

    UI <-->|HTTPS + JWT / Refresh Cookie| API
    API <-->|Login & Sessions| VCU
    API <-->|Refresh Tokens| VCS
    API <-->|Read / Write Invoices & Custom Columns| VCI
    API <-->|Read / Write Invoice Line Items| VCII
    API <-->|Read / Write Payment Installments| VCP

    API -->|Startup Backfill & Manual Sync| VCI
    KPV -->|Sync Vouchers & Receipt Value| API
    KP -->|Sync Line Items| API
    API -->|Push New Supplies & Sync Receipt| KPV
    API -->|Push New Line Items| KP
    API -->|Store Uploaded Invoice Docs| KGD
    KPO -->|Read Open POs| API
    KIND -->|Read Indents| API
    KCAT -->|Read Vendor, Outlets, Brands, SKUs| API
```

---

## 2. Supply Submission & PDF/Image OCR Auto-Fill Workflow

```mermaid
sequenceDiagram
    actor Vendor
    participant UI as SubmitInvoicePage.tsx
    participant API as VendorPortalController
    participant OCR as InvoiceOcrService (WinRT OCR + PDF)
    participant DB as SQL Server (VC_* + K_*)

    Vendor->>UI: Upload Invoice PDF or Image (without filling form)
    UI->>API: POST /api/vendor/invoices/extract (multipart file)
    API->>OCR: Render PDF pages (up to 5) / Load image & extract visual rows
    OCR-->>API: RawText + Visual Rows
    API->>DB: Load Vendor POs, Authorised Outlets, Vendor SKUs
    API->>OCR: Parse Invoice#, Date, PO#, Outlet, Line Items (Qty, Rate, Tax%)
    OCR-->>API: ExtractedInvoiceDto
    API-->>UI: Return extracted header + matched outlet + items
    UI-->>Vendor: Auto-fill Outlet, Voucher#, Date, Remarks & Items table

    Vendor->>UI: Review / Edit & Click Submit
    UI->>API: POST /api/vendor/invoices
    API->>DB: Insert into dbo.K_Purchase_Vouchers & dbo.K_Purchases
    API->>DB: Insert into dbo.VC_Vendor_Invoices & dbo.VC_Vendor_Invoice_Items
    UI->>API: POST /api/vendor/invoices/{id}/document
    API->>DB: Save file URL to VC_Vendor_Invoices, K_Purchase_Vouchers & K_GRN_Documents
```

---

## 3. Payment & ERP Sync Workflow

```mermaid
flowchart LR
    ERP["ERP Updates K_Purchase_Vouchers\n(New Vouchers / Head_Verified / InvoiceReceipt_value)"]
    BOOT["Startup Backfill\n(IdentityBootstrapper.cs)"]
    SYNC["Manual Sync Button\n(POST /api/vendor/sync)"]
    VCI["dbo.VC_Vendor_Invoices\n& VC_Vendor_Invoice_Items"]
    VCP["dbo.VC_Vendor_Payments\n(Partial / Full Installments)"]
    PAYUI["VendorPaymentsPage.tsx\n(Summary, History, Record Payment)"]

    ERP --> BOOT
    ERP --> SYNC
    BOOT -->|Idempotent Backfill| VCI
    BOOT -->|Idempotent Backfill| VCP
    SYNC -->|Upsert Vouchers & Payments| VCI
    SYNC -->|Insert ERP Sync Payment Diff| VCP
    VCI --> PAYUI
    VCP --> PAYUI
    PAYUI -->|POST /api/vendor/payments| VCP
    PAYUI -->|Sync Total Paid| ERP
```

---

## 4. Active Database Tables (Total: 21 Tables)

### A. Vendor Connect Portal Tables (`VC_*` — 5 Tables)

| Table | Purpose | Key Columns & Custom Fields |
| :--- | :--- | :--- |
| `dbo.VC_Users` | Portal user accounts | `Id`, `Email`, `FullName`, `PasswordHash`, `VendorId`, `VendorName`, `IsActive`, `LastLoginAtUtc` |
| `dbo.VC_AuthSessions` | Login & refresh token sessions | `SessionId`, `UserId`, `Email`, `RolesCsv`, `CurrentRefreshTokenHash`, `PreviousRefreshTokenHash`, `ExpiresAtUtc` |
| `dbo.VC_Vendor_Invoices` | Portal invoice header (primary read/write table for UI) | `InvoiceId`, `PurchaseVoucherId` (ERP link), `VendorId`, `VoucherNo`, `InvoiceDate`, `OutletId`, `OutletName`, `PoId`, `InvoiceValue`, `TotalPrice`, `HeadVerified`, `IsReturn`, `FileUrl`, `PriceVarianceReason`, `SourceSystem`, `CustomDataJson`, `LastSyncedAtUtc` |
| `dbo.VC_Vendor_Invoice_Items` | Portal invoice line items | `InvoiceItemId`, `InvoiceId`, `PurchaseId`, `RmId`, `RmCode`, `RmName`, `Quantity`, `UnitPrice`, `TaxableAmount`, `TaxAmount`, `LineTotal`, `CustomNotes` |
| `dbo.VC_Vendor_Payments` | Payment ledger (installments, brand, UTR) | `PaymentId`, `PurchaseVoucherId`, `VendorId`, `BrandId`, `BrandName`, `VoucherNo`, `OutletId`, `OutletName`, `InvoiceAmount`, `PaidAmount`, `PaymentType` (`Partial`/`Full`), `PaymentSource`, `ReferenceNo`, `PaymentDate`, `SourceSystem`, `CustomDataJson` |

### B. Shared Agave ERP Tables (16 Tables)

| Category | Table | Usage in Vendor Connect |
| :--- | :--- | :--- |
| **Vendor & Catalog** | `dbo.K_Vendors` | Vendor profile master |
| | `dbo.K_Vendor_Bank_Accounts` | Vendor bank account details |
| | `dbo.K_Vendor_Documents` | Vendor KYC & compliance documents |
| | `dbo.Outlets` | Outlet master (`Outlet_Name`, `ShortCode`, `CityName`) |
| | `dbo.K_Vendor_Outlet_Mapping` | Maps authorised outlets per vendor |
| | `dbo.K_RawMaterials_Master` | SKU master (`RM_Code`, `RM_Name`, `Tax_Percent`) |
| | `dbo.K_Vendor_RM_Mapping` | Maps SKUs and base rates per vendor |
| | `dbo.K_Vendor_Outlet_RM_Price` | Outlet-specific contract/approved SKU prices |
| | `dbo.Brands` | Brand list for payment attribution dropdown |
| **Indents & POs** | `dbo.K_Outlet_RMIndents` | Outlet purchase indents header |
| | `dbo.K_Outlet_RMIndentItems` | Indent SKU line items |
| | `dbo.K_Purchase_Orders` | Purchase Orders header |
| | `dbo.K_Purchase_Order_Items` | Purchase Order line items |
| **ERP Supply / GRN** | `dbo.K_Purchase_Vouchers` | Trigger-free ERP supply header; synced to `VC_Vendor_Invoices` and receives new supplies from Portal |
| | `dbo.K_Purchases` | ERP supply line items; synced to `VC_Vendor_Invoice_Items` |
| | `dbo.K_GRN_Documents` | Stores uploaded invoice/GRN document metadata |

> **Note on Dropped Legacy Objects**: `dbo.VC_Roles`, `dbo.VC_User_Roles`, `dbo.VC_Role_UiControls`, `dbo.VC_Audit_Logs`, and trigger `dbo.TR_K_Purchase_Vouchers_SyncVendorPayments` are automatically dropped at startup in `IdentityBootstrapper.cs` and are **not** used.

---

## 5. End-to-End Working Summary

1. **Authentication**:
   - Users log in via `POST /api/auth/login`. Credentials are verified against `dbo.VC_Users`, issuing a short-lived JWT access token and an HttpOnly refresh cookie tracked in `dbo.VC_AuthSessions`.
2. **Startup Backfill & ERP Sync**:
   - On backend startup (`IdentityBootstrapper.InitializeAsync`), all existing `dbo.K_Purchase_Vouchers`, `dbo.K_Purchases`, and `InvoiceReceipt_value` records are idempotently backfilled into `dbo.VC_Vendor_Invoices`, `dbo.VC_Vendor_Invoice_Items`, and `dbo.VC_Vendor_Payments`.
   - Vendors can also click **"Sync from ERP"** on the Invoices or Payments page (`POST /api/vendor/sync` or `POST /api/vendor/payments/sync`) to pull newly created ERP vouchers, verification updates, or ERP-recorded payments.
3. **Supply Submission & OCR Auto-Fill**:
   - Vendors can either select an **Authorised Outlet + PO / Indent**, or directly upload an **Invoice PDF / Image**.
   - `InvoiceOcrService` uses Windows WinRT OCR (`Windows.Media.Ocr.OcrEngine`) and `Windows.Data.Pdf.PdfDocument` to render pages, sort text into visual rows, match the PO/Outlet/SKUs, and auto-fill the form.
   - On submit, the invoice is saved to both `VC_Vendor_Invoices` / `VC_Vendor_Invoice_Items` (with custom columns) and `K_Purchase_Vouchers` / `K_Purchases` (for ERP GRN visibility).
4. **Payments & Custom Columns**:
   - `VendorPaymentsPage` reads from `dbo.VC_Vendor_Invoices` and `dbo.VC_Vendor_Payments` to display invoiced, paid, and outstanding amounts.
   - Recording a payment validates against overpayment, inserts an installment row into `dbo.VC_Vendor_Payments` (with Brand, Payment Source, UTR/Reference), and updates `K_Purchase_Vouchers.InvoiceReceipt_value` for ERP compatibility.
   - Custom fields can be added directly to `VC_Vendor_Invoices`, `VC_Vendor_Invoice_Items`, and `VC_Vendor_Payments` (or stored in `CustomDataJson`) without altering shared ERP tables.
