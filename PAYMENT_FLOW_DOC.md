# Vendor Connect — Brand & Vendor Payment Ledger Documentation

## 1. Overview
Previously, payment tracking in Vendor Connect only read the single `InvoiceReceipt_value` column from `dbo.K_Purchase_Vouchers`, which meant multiple partial installments, brand attribution, and payment sources (NEFT, UPI, RTGS, Cheque, etc.) could not be tracked individually.

A dedicated payment ledger table **`dbo.VC_Vendor_Payments`** has been implemented in `AgaveDb` to record every full or partial payment transaction while keeping `dbo.K_Purchase_Vouchers.InvoiceReceipt_value` synchronized for backward compatibility.

---

## 2. Database Schema (`dbo.VC_Vendor_Payments`)
Created automatically at startup in `vendor-connect-backend/Modules/Identity/Seed/IdentityBootstrapper.cs`:

| Column | Type | Description |
| :--- | :--- | :--- |
| `PaymentId` | `BIGINT IDENTITY(1,1) PRIMARY KEY` | Unique transaction ID |
| `PurchaseVoucherId` | `BIGINT NOT NULL` | References `dbo.K_Purchase_Vouchers.Purchase_Voucher_ID` |
| `VendorId` | `INT NOT NULL` | References `dbo.K_Vendors.Vendor_ID` |
| `BrandId` | `INT NULL` | References `dbo.Brands.Brand_ID` |
| `BrandName` | `NVARCHAR(200) NULL` | Brand / paying entity name from `dbo.Brands` |
| `PaidAmount` | `DECIMAL(18, 2) NOT NULL` | Amount paid in this transaction |
| `PaymentType` | `NVARCHAR(30) NOT NULL` | `Partial` or `Full` (auto-calculated from cumulative paid vs invoice total) |
| `PaymentSource` | `NVARCHAR(100) NOT NULL` | `NEFT`, `RTGS`, `IMPS`, `UPI`, `Cheque`, `Bank Transfer`, `Brand Settlement` |
| `ReferenceNo` | `NVARCHAR(100) NULL` | UTR / Transaction ID / Cheque Number |
| `PaymentDate` | `DATETIME2 NOT NULL` | Date of payment |
| `Remarks` | `NVARCHAR(500) NULL` | Optional payment notes |
| `CreatedBy` | `NVARCHAR(256) NULL` | Actor email |
| `CreatedAtUtc` | `DATETIME2 NOT NULL` | UTC creation timestamp |

Indexes:
- `IX_VC_Vendor_Payments_PurchaseVoucherId` on `(PurchaseVoucherId)`
- `IX_VC_Vendor_Payments_Vendor_Date` on `(VendorId, PaymentDate DESC)`

---

## 3. Business Scenario Walkthrough (Partial Supply + Partial/Full Payments)
Example: **Agave** (Brand) places a PO/Indent for **5 units** (₹100/unit = ₹500) with **NDNI** (Dairy Vendor). NDNI supplies **4 units** and submits an invoice for **₹400**.

1. **Invoice Creation (`POST /api/vendor/invoices`):**
   - `dbo.K_Purchase_Vouchers` stores `Total_Price = 400`, `Invoice_Value = 400`, `Head_Verified = 0`.
   - `dbo.K_Purchases` stores line item `Quantity = 4`.
   - Payment status is **`Pending`** (`Paid = ₹0`, `Outstanding = ₹400`).
2. **1st Partial Payment (`POST /api/vendor/payments`):**
   - Brand `Agave` pays `₹250` via `UPI` (`ReferenceNo = UTR...`).
   - `VC_Vendor_Payments` records `PaidAmount = 250`, `PaymentType = Partial`, `PaymentSource = UPI`.
   - `K_Purchase_Vouchers.InvoiceReceipt_value` is synced to `250`.
   - Status becomes **`Partially Paid`** (`Paid = ₹250`, `Outstanding = ₹150`).
3. **Final Settlement (`POST /api/vendor/payments`):**
   - Brand `Agave` pays remaining `₹150` via `NEFT`.
   - `VC_Vendor_Payments` records `PaidAmount = 150`, `PaymentType = Full`, `PaymentSource = NEFT`.
   - `K_Purchase_Vouchers.InvoiceReceipt_value` is synced to `400`.
   - Status becomes **`Paid`** (`Paid = ₹400`, `Outstanding = ₹0`).
4. **Remaining 1 Unit (5 - 4 = 1):**
   - Remains open on the PO. If supplied later, NDNI submits a new invoice (`₹100`) which gets its own `Purchase_Voucher_ID` and separate payment ledger entries.

---

## 4. Backend Changes
- **`vendor-connect-backend/Modules/Identity/Seed/IdentityBootstrapper.cs`**: Added idempotent `dbo.VC_Vendor_Payments` table creation and `dbo.TR_K_Purchase_Vouchers_SyncVendorPayments` trigger (automatically inserts a ledger row when an external app updates `K_Purchase_Vouchers.InvoiceReceipt_value` in the shared DB, without duplicating entries made via Vendor Connect).
- **`vendor-connect-backend/Modules/VendorPortal/VendorPortalContracts.cs`**:
  - Added `VendorPaymentTransactionDto` and `RecordVendorPaymentRequest`.
  - Extended `VendorPaymentDto` with `BrandName`, `LatestPaymentSource`, `LatestReferenceNo`, `TransactionCount`, and `Transactions`.
- **`vendor-connect-backend/Modules/VendorPortal/VendorPortalService.cs`**:
  - Added `ComputePaymentSummary` and `DeterminePaymentType` helpers.
  - Updated `GetPaymentsAsync` to aggregate `dbo.VC_Vendor_Payments` (with fallback to `K_Purchase_Vouchers.InvoiceReceipt_value` for legacy records).
  - Added `GetPaymentTransactionsAsync` and `RecordPaymentAsync` (validates against overpayment, inserts into `VC_Vendor_Payments`, and syncs `K_Purchase_Vouchers.InvoiceReceipt_value`).
- **`vendor-connect-backend/Modules/Identity/Controllers/VendorPortalController.cs`**:
  - `GET /api/vendor/brands` — returns brand list (`Brand_ID`, `Brand`) from `dbo.Brands` for dropdown selection.
  - `GET /api/vendor/payments` — returns invoice payment summaries with latest brand, source, reference, and transaction list.
  - `GET /api/vendor/payments/{id}/transactions` — returns all payment installments for a specific invoice.
  - `POST /api/vendor/payments` — records a new partial or full payment transaction.

---

## 5. Frontend Changes
- **`vendor-connect-frontend/src/pages/vendor/VendorPaymentsPage.tsx`**:
  - Added **Brand**, **Payment Source** (with UTR/reference & installment count), and **Actions** columns.
  - Added **Payment History** modal to inspect all partial/full installments per invoice.
  - Added **Record Payment** modal to log a payment with a **Brand** dropdown populated from `dbo.Brands` (`GET /api/vendor/brands`), Amount, Payment Source, Reference/UTR, Date, and Remarks.
  - Updated search to match Voucher #, Outlet, Brand, Payment Source, and Reference/UTR.
- **`vendor-connect-frontend/src/pages/vendor/InvoiceDetailsPage.tsx`**:
  - Added a **Payment History** section showing all recorded transactions for the invoice.
