# Vendor Connect — Complete Architecture, Flow Diagrams & Database Tables

## 1. System Architecture & Data Flow Diagram

```mermaid
flowchart TD
    UI["Vendor Connect Frontend (React + Vite)"]
    API["Vendor Connect Backend (.NET 10 Web API)"]

    subgraph PortalDB["Portal-Owned Tables (VC_*)"]
        VCU["dbo.VC_Users"]
        VCS["dbo.VC_AuthSessions"]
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
    API <-->|Read / Write Payment Installments| VCP

    API <-->|Read / Write Supply & Invoices| KPV
    API <-->|Read / Write Line Items| KP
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
    participant DB as SQL Server (ERP K_* Tables)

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
    UI->>API: POST /api/vendor/invoices/{id}/document
    API->>DB: Update K_Purchase_Vouchers.File1_URL & Insert into K_GRN_Documents
```

---

## 3. Payment & ERP Sync Workflow

```mermaid
flowchart LR
    ERP["ERP Updates K_Purchase_Vouchers.InvoiceReceipt_value"]
    BOOT["Startup Backfill\n(IdentityBootstrapper.cs)"]
    SYNC["Manual Sync Button\n(POST /api/vendor/payments/sync)"]
    VCP["dbo.VC_Vendor_Payments\n(Partial / Full Installments + Custom Columns)"]
    PAYUI["VendorPaymentsPage.tsx\n(Summary, History, Record Payment)"]

    ERP --> BOOT
    ERP --> SYNC
    BOOT -->|Idempotent Backfill| VCP
    SYNC -->|Insert ERP Sync Payment Diff| VCP
    VCP --> PAYUI
    PAYUI -->|POST /api/vendor/payments| VCP
    PAYUI -->|Sync Total Paid| ERP
```

---

## 4. Active Database Tables (Total: 19 Tables)

### A. Vendor Connect Portal Tables (`VC_*` — 3 Tables)

| Table | Purpose | Key Columns & Custom Fields |
| :--- | :--- | :--- |
| `dbo.VC_Users` | Portal user accounts | `Id`, `Email`, `FullName`, `PasswordHash`, `VendorId`, `VendorName`, `IsActive`, `LastLoginAtUtc` |
| `dbo.VC_AuthSessions` | Login & refresh token sessions | `SessionId`, `UserId`, `Email`, `RolesCsv`, `CurrentRefreshTokenHash`, `PreviousRefreshTokenHash`, `ExpiresAtUtc` |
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
| **Supply, Invoices & GRN** | `dbo.K_Purchase_Vouchers` | Supply / Invoice header (trigger-free; used directly for Supply, Invoices, GRN & Payment totals) |
| | `dbo.K_Purchases` | Supply / Invoice line items (`RM_ID`, `Quantity`, `Unit_Price`, `Tax`, `Total`) |
| | `dbo.K_GRN_Documents` | Stores uploaded invoice/GRN document metadata |

> **Note on Dropped Tables**: `dbo.VC_Vendor_Invoices`, `dbo.VC_Vendor_Invoice_Items`, `dbo.VC_Roles`, `dbo.VC_User_Roles`, `dbo.VC_Role_UiControls`, `dbo.VC_Audit_Logs`, and trigger `dbo.TR_K_Purchase_Vouchers_SyncVendorPayments` are dropped at startup in `IdentityBootstrapper.cs`.

---

## 5. End-to-End Working Summary

1. **Authentication**:
   - Users log in via `POST /api/auth/login`. Credentials are verified against `dbo.VC_Users`, issuing a short-lived JWT access token and an HttpOnly refresh cookie tracked in `dbo.VC_AuthSessions`.
2. **Supply / Invoice Submission & OCR Auto-Fill**:
   - Vendors select an **Authorised Outlet + PO / Indent** or directly upload an **Invoice PDF / Image**.
   - `InvoiceOcrService` extracts header fields and SKU line items to auto-fill the form.
   - On submit (`POST /api/vendor/invoices`), data is saved directly into `dbo.K_Purchase_Vouchers` and `dbo.K_Purchases`, and uploaded files are linked in `K_Purchase_Vouchers.File1_URL` and `dbo.K_GRN_Documents`.
3. **Invoices & GRN Tracking**:
   - `VendorInvoicesPage` and `InvoiceDetailsPage` read directly from `dbo.K_Purchase_Vouchers` and `dbo.K_Purchases`.
4. **Payments & ERP Sync**:
   - `VendorPaymentsPage` combines invoice totals from `dbo.K_Purchase_Vouchers` with installment records from `dbo.VC_Vendor_Payments`.
   - On backend startup (`IdentityBootstrapper`) and via **"Sync from ERP"** (`POST /api/vendor/payments/sync`), any `InvoiceReceipt_value` recorded in ERP is synced into `dbo.VC_Vendor_Payments` without needing any DB trigger.
   - Recording a payment in the portal inserts into `dbo.VC_Vendor_Payments` and updates `K_Purchase_Vouchers.InvoiceReceipt_value`.
