export interface FormattedInvoiceLine {
  rmCode: string
  rmName: string
  quantity: number
  unitPrice: number
  taxable: number
  tax: number
  total: number
}

export interface FormattedInvoiceData {
  voucherNo: string
  invoiceDate: string
  poNumber?: string | null
  vendorName: string
  vendorId?: number | null
  vendorGstin?: string | null
  vendorAddress?: string | null
  outletName: string
  status?: string
  remarks?: string | null
  items: FormattedInvoiceLine[]
}

function esc(value: string | number | null | undefined): string {
  return String(value ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}

function money(val: number): string {
  return val.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

export function openFormattedInvoicePrint(data: FormattedInvoiceData): boolean {
  const win = window.open('', '_blank', 'width=900,height=720')
  if (!win) return false

  const subtotal = data.items.reduce((s, i) => s + i.taxable, 0)
  const totalTax = data.items.reduce((s, i) => s + i.tax, 0)
  const grandTotal = data.items.reduce((s, i) => s + i.total, 0)

  const rowsHtml = data.items
    .map(
      (item, idx) => `
      <tr>
        <td style="text-align:center;">${idx + 1}</td>
        <td>${esc(item.rmCode)}</td>
        <td><strong>${esc(item.rmName)}</strong></td>
        <td style="text-align:right;">${esc(item.quantity)}</td>
        <td style="text-align:right;">₹ ${money(item.unitPrice)}</td>
        <td style="text-align:right;">₹ ${money(item.taxable)}</td>
        <td style="text-align:right;">₹ ${money(item.tax)}</td>
        <td style="text-align:right;"><strong>₹ ${money(item.total)}</strong></td>
      </tr>`,
    )
    .join('')

  const html = `<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <title>Tax Invoice - ${esc(data.voucherNo)}</title>
  <style>
    * { box-sizing: border-box; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
    body {
      font-family: 'Segoe UI', Arial, sans-serif;
      color: #1f2937;
      margin: 0;
      padding: 24px;
      background: #f3f4f6;
    }
    .sheet {
      max-width: 820px;
      margin: 0 auto;
      background: #ffffff;
      border: 1px solid #d1d5db;
      border-radius: 8px;
      padding: 28px;
    }
    .top-bar {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      border-bottom: 2px solid #173d35;
      padding-bottom: 14px;
      margin-bottom: 18px;
    }
    .title { font-size: 24px; font-weight: 800; color: #173d35; margin: 0; letter-spacing: 0.04em; }
    .sub { font-size: 12px; color: #6b7280; margin-top: 4px; }
    .meta-grid {
      display: grid;
      grid-template-columns: 1fr 1fr 1fr;
      gap: 14px;
      margin-bottom: 20px;
    }
    .box {
      border: 1px solid #e5e7eb;
      border-radius: 6px;
      padding: 12px;
      font-size: 13px;
      line-height: 1.5;
    }
    .box-title {
      font-size: 11px;
      font-weight: 700;
      text-transform: uppercase;
      color: #6b7280;
      margin-bottom: 6px;
      letter-spacing: 0.04em;
    }
    table { width: 100%; border-collapse: collapse; margin-bottom: 18px; font-size: 13px; }
    th {
      background: #173d35;
      color: #ffffff;
      padding: 9px 8px;
      text-align: left;
      font-weight: 600;
    }
    td { padding: 9px 8px; border-bottom: 1px solid #e5e7eb; }
    .summary-row {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 20px;
      margin-top: 10px;
    }
    .remarks-box { flex: 1; font-size: 12.5px; color: #4b5563; }
    .totals-box { width: 280px; border: 1px solid #d1d5db; border-radius: 6px; padding: 12px; font-size: 13px; }
    .totals-line { display: flex; justify-content: space-between; padding: 4px 0; }
    .totals-grand {
      display: flex;
      justify-content: space-between;
      padding-top: 8px;
      margin-top: 6px;
      border-top: 2px solid #173d35;
      font-size: 16px;
      font-weight: 700;
      color: #173d35;
    }
    .footer {
      display: flex;
      justify-content: space-between;
      align-items: flex-end;
      margin-top: 36px;
      padding-top: 16px;
      border-top: 1px dashed #d1d5db;
      font-size: 12px;
      color: #6b7280;
    }
    .sign { text-align: right; color: #111827; font-weight: 600; }
    .actions { text-align: center; margin-bottom: 14px; }
    .print-btn {
      background: #173d35;
      color: #fff;
      border: none;
      padding: 9px 18px;
      border-radius: 6px;
      font-size: 14px;
      font-weight: 600;
      cursor: pointer;
    }
    @media print {
      body { background: #fff; padding: 0; }
      .sheet { border: none; border-radius: 0; padding: 0; }
      .actions { display: none; }
    }
  </style>
</head>
<body>
  <div class="actions">
    <button class="print-btn" onclick="window.print()">Print / Save as PDF</button>
  </div>
  <div class="sheet">
    <div class="top-bar">
      <div>
        <h1 class="title">TAX INVOICE</h1>
        <div class="sub">Agave Vendor Connect • Standardized Supplier Invoice</div>
      </div>
      <div style="text-align:right;font-size:13px;">
        <div><strong>Invoice #:</strong> ${esc(data.voucherNo)}</div>
        <div><strong>Date:</strong> ${esc(data.invoiceDate)}</div>
        ${data.poNumber ? `<div><strong>PO #:</strong> ${esc(data.poNumber)}</div>` : ''}
      </div>
    </div>

    <div class="meta-grid">
      <div class="box">
        <div class="box-title">Supplier / Vendor</div>
        <div><strong>${esc(data.vendorName)}</strong></div>
        ${data.vendorId ? `<div>Vendor ID: #${esc(data.vendorId)}</div>` : ''}
        ${data.vendorGstin ? `<div>GSTIN: ${esc(data.vendorGstin)}</div>` : ''}
        ${data.vendorAddress ? `<div>${esc(data.vendorAddress)}</div>` : ''}
      </div>
      <div class="box">
        <div class="box-title">Bill To / Outlet</div>
        <div><strong>${esc(data.outletName)}</strong></div>
        <div>Agave Supply Network</div>
      </div>
      <div class="box">
        <div class="box-title">Document Info</div>
        <div>Status: <strong>${esc(data.status || 'Draft / Submitted')}</strong></div>
        <div>Currency: INR (₹)</div>
      </div>
    </div>

    <table>
      <thead>
        <tr>
          <th style="text-align:center;width:40px;">#</th>
          <th>SKU Code</th>
          <th>Description</th>
          <th style="text-align:right;">Qty</th>
          <th style="text-align:right;">Rate</th>
          <th style="text-align:right;">Taxable</th>
          <th style="text-align:right;">Tax</th>
          <th style="text-align:right;">Total</th>
        </tr>
      </thead>
      <tbody>
        ${rowsHtml}
      </tbody>
    </table>

    <div class="summary-row">
      <div class="remarks-box">
        <strong>Remarks / Notes:</strong><br/>
        ${esc(data.remarks || 'No remarks')}
      </div>
      <div class="totals-box">
        <div class="totals-line"><span>Subtotal</span><span>₹ ${money(subtotal)}</span></div>
        <div class="totals-line"><span>Total Tax</span><span>₹ ${money(totalTax)}</span></div>
        <div class="totals-grand"><span>Grand Total</span><span>₹ ${money(grandTotal)}</span></div>
      </div>
    </div>

    <div class="footer">
      <div>Generated via Agave Vendor Connect</div>
      <div class="sign">
        <div style="margin-bottom:24px;">For ${esc(data.vendorName)}</div>
        <div>Authorized Signatory</div>
      </div>
    </div>
  </div>
</body>
</html>`

  win.document.open()
  win.document.write(html)
  win.document.close()
  return true
}
