import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ArrowLeft, Download, FileText, Printer, X } from 'lucide-react'
import { StatusBadge } from '../../components/common/StatusBadge'
import { useAuth } from '../../contexts/AuthContext'
import { usePortalData } from '../../contexts/PortalDataContext'
import { apiRequest, getAccessToken } from '../../services/api'
import { openFormattedInvoicePrint } from '../../utils/invoiceTemplate'

interface InvoiceDetailApi {
  header: {
    purchaseVoucherId: number
    voucherNo: string
    purchaseDate: string | null
    invoiceDate: string | null
    outletName: string
    invoiceValue: number
    totalPrice: number
    status: string
    verifiedBy: string | null
    verifiedDateTime: string | null
    remarks: string | null
    file1Url?: string | null
  }
  items: {
    purchaseId: number
    rmId: number
    rmCode: string
    rmName: string
    quantity: number
    unitPrice: number
    price: number
    tax: number
    total: number
  }[]
}

interface InvoicePaymentTransactionApi {
  paymentId: number
  purchaseVoucherId: number
  brandName: string | null
  paidAmount: number
  paymentType: string
  paymentSource: string
  referenceNo: string | null
  paymentDate: string
  remarks: string | null
}

export function InvoiceDetailsPage() {
  const { id } = useParams<{ id: string }>()
  const { user } = useAuth()
  const { notify } = usePortalData()
  const [detail, setDetail] = useState<InvoiceDetailApi | null>(null)
  const [transactions, setTransactions] = useState<InvoicePaymentTransactionApi[]>([])
  const [loading, setLoading] = useState(true)
  const [docPreview, setDocPreview] = useState<{ url: string; type: string; name: string } | null>(null)
  const [loadingDoc, setLoadingDoc] = useState(false)

  useEffect(() => {
    return () => {
      if (docPreview?.url) URL.revokeObjectURL(docPreview.url)
    }
  }, [docPreview])

  async function handleViewUploadedCopy(purchaseVoucherId: number, file1Url: string) {
    setLoadingDoc(true)
    try {
      const token = getAccessToken()
      const res = await fetch(`/api/vendor/invoices/${purchaseVoucherId}/document`, {
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
        credentials: 'include',
      })
      if (!res.ok) {
        const err = (await res.json().catch(() => null)) as { message?: string } | null
        throw new Error(err?.message ?? `Could not load document (HTTP ${res.status})`)
      }
      const blob = await res.blob()
      const url = URL.createObjectURL(blob)
      const fileName = file1Url.split('/').pop() ?? `invoice-${purchaseVoucherId}`
      setDocPreview({ url, type: blob.type || '', name: fileName })
    } catch (err: unknown) {
      notify(err instanceof Error ? err.message : 'Unable to open uploaded copy.', 'error')
    } finally {
      setLoadingDoc(false)
    }
  }

  useEffect(() => {
    if (!id) return
    Promise.all([
      apiRequest<InvoiceDetailApi>(`/api/vendor/invoices/${id}`).catch(() => null),
      apiRequest<InvoicePaymentTransactionApi[]>(`/api/vendor/payments/${id}/transactions`).catch(() => []),
    ])
      .then(([inv, txs]) => {
        setDetail(inv)
        setTransactions(txs)
      })
      .finally(() => setLoading(false))
  }, [id])

  if (loading) {
    return (
      <div className="ag-card">
        <p className="ag-muted">Loading invoice details...</p>
      </div>
    )
  }

  if (!detail) {
    return (
      <div className="ag-card">
        <h2>Invoice not found</h2>
        <Link to="/vendor/invoices" className="ag-btn ag-btn-ghost ag-btn-sm" style={{ marginTop: '0.75rem' }}>
          Back to My Invoices
        </Link>
      </div>
    )
  }

  const { header, items } = detail

  return (
    <>
      <div className="ag-page-header">
        <div>
          <Link to="/vendor/invoices" className="ag-btn ag-btn-ghost ag-btn-sm" style={{ marginBottom: '0.5rem' }}>
            <ArrowLeft size={14} />
            <span>Back to My Invoices</span>
          </Link>
          <h1>Invoice {header.voucherNo}</h1>
          <p className="ag-muted">
            {header.outletName} • Date: {header.invoiceDate ?? header.purchaseDate?.slice(0, 10) ?? '-'}
          </p>
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: '0.65rem', flexWrap: 'wrap' }}>
          <StatusBadge status={header.status} />
          {header.file1Url && (
            <button
              type="button"
              className="ag-btn ag-btn-ghost ag-btn-sm"
              disabled={loadingDoc}
              onClick={() => void handleViewUploadedCopy(header.purchaseVoucherId, header.file1Url!)}
            >
              <FileText size={15} />
              <span>{loadingDoc ? 'Loading...' : 'View Uploaded Copy'}</span>
            </button>
          )}
          <button
            type="button"
            className="ag-btn ag-btn-primary ag-btn-sm"
            onClick={() =>
              openFormattedInvoicePrint({
                voucherNo: header.voucherNo,
                invoiceDate: header.invoiceDate ?? header.purchaseDate?.slice(0, 10) ?? '-',
                vendorName: user?.vendorName ?? user?.fullName ?? 'Vendor',
                vendorId: user?.vendorId,
                outletName: header.outletName,
                status: header.status,
                remarks: header.remarks,
                items: items.map((i) => ({
                  rmCode: i.rmCode,
                  rmName: i.rmName,
                  quantity: i.quantity,
                  unitPrice: i.unitPrice,
                  taxable: i.price,
                  tax: i.tax,
                  total: i.total,
                })),
              })
            }
          >
            <Printer size={15} />
            <span>Generate / Print Invoice</span>
          </button>
        </div>
      </div>

      <div className="ag-grid-3">
        <section className="ag-card">
          <h3>Summary</h3>
          <p className="ag-muted">Total Price: ₹ {(header.totalPrice || header.invoiceValue).toLocaleString('en-IN')}</p>
          <p className="ag-muted">Verified By: {header.verifiedBy ?? 'Pending'}</p>
        </section>
        <section className="ag-card">
          <h3>Outlet</h3>
          <p className="ag-muted">{header.outletName}</p>
          <p className="ag-muted">Remarks: {header.remarks ?? '-'}</p>
        </section>
      </div>

      <section className="ag-card">
        <div className="ag-card-header">
          <h2>Invoice Line Items</h2>
        </div>
        {items.length === 0 ? (
          <p className="ag-muted">No line items found.</p>
        ) : (
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>SKU Code</th>
                  <th>SKU Name</th>
                  <th>Quantity</th>
                  <th>Unit Price</th>
                  <th>Taxable</th>
                  <th>Tax</th>
                  <th>Total</th>
                </tr>
              </thead>
              <tbody>
                {items.map((item) => (
                  <tr key={item.purchaseId}>
                    <td>{item.rmCode}</td>
                    <td>
                      <strong>{item.rmName}</strong>
                    </td>
                    <td>{item.quantity}</td>
                    <td>₹ {item.unitPrice}</td>
                    <td>₹ {item.price.toLocaleString('en-IN')}</td>
                    <td>₹ {item.tax.toLocaleString('en-IN')}</td>
                    <td>
                      <strong>₹ {item.total.toLocaleString('en-IN')}</strong>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="ag-card">
        <div className="ag-card-header">
          <h2>Payment History</h2>
          <span className="ag-muted" style={{ margin: 0 }}>
            {transactions.length} payment{transactions.length === 1 ? '' : 's'} recorded
          </span>
        </div>
        {transactions.length === 0 ? (
          <p className="ag-muted">No payment transactions recorded yet for this invoice.</p>
        ) : (
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>Date</th>
                  <th>Brand</th>
                  <th>Type</th>
                  <th>Source</th>
                  <th>Reference / UTR</th>
                  <th style={{ textAlign: 'right' }}>Paid Amount</th>
                  <th>Remarks</th>
                </tr>
              </thead>
              <tbody>
                {transactions.map((tx) => (
                  <tr key={tx.paymentId}>
                    <td>{tx.paymentDate.slice(0, 10)}</td>
                    <td>{tx.brandName ?? '-'}</td>
                    <td>
                      <StatusBadge status={tx.paymentType === 'Full' ? 'Paid' : 'Partially Paid'} />
                    </td>
                    <td>{tx.paymentSource}</td>
                    <td>{tx.referenceNo ?? '-'}</td>
                    <td style={{ textAlign: 'right' }}>
                      <strong>₹ {tx.paidAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                    </td>
                    <td className="ag-muted">{tx.remarks ?? '-'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {docPreview && (
        <div className="ag-modal-backdrop" onClick={() => setDocPreview(null)}>
          <div
            className="ag-modal"
            style={{ maxWidth: 860, width: '95vw', maxHeight: '90vh', display: 'flex', flexDirection: 'column', gap: '0.75rem' }}
            onClick={(e) => e.stopPropagation()}
          >
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem' }}>
              <h3 style={{ margin: 0 }}>Uploaded Invoice Copy</h3>
              <div style={{ display: 'flex', gap: '0.5rem' }}>
                <a href={docPreview.url} download={docPreview.name} className="ag-btn ag-btn-primary ag-btn-sm">
                  <Download size={14} />
                  <span>Download</span>
                </a>
                <button type="button" className="ag-btn ag-btn-ghost ag-btn-sm" onClick={() => setDocPreview(null)}>
                  <X size={15} />
                </button>
              </div>
            </div>
            <div style={{ flex: 1, minHeight: 420, overflow: 'auto', border: '1px solid var(--ag-border)', borderRadius: 8, background: '#f8faf9' }}>
              {docPreview.type.startsWith('image/') ? (
                <img src={docPreview.url} alt={docPreview.name} style={{ maxWidth: '100%', display: 'block', margin: '0 auto' }} />
              ) : (
                <iframe src={docPreview.url} title={docPreview.name} style={{ width: '100%', height: '70vh', border: 0 }} />
              )}
            </div>
          </div>
        </div>
      )}
    </>
  )
}
