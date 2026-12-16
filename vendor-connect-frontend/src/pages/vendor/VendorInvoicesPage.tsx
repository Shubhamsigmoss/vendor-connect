import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { Eye, PlusCircle, RefreshCw, Search } from 'lucide-react'
import { StatusBadge } from '../../components/common/StatusBadge'
import { usePortalData } from '../../contexts/PortalDataContext'
import { apiRequest } from '../../services/api'

interface VendorInvoiceApi {
  purchaseVoucherId: number
  voucherNo: string
  purchaseDate: string | null
  invoiceDate: string | null
  outletId: number | null
  outletName: string
  poId: number | null
  invoiceValue: number
  totalPrice: number
  status: string
  verifiedBy: string | null
  verifiedDateTime: string | null
  remarks: string | null
  createdAt: string | null
}

const PAGE_SIZE = 10

export function VendorInvoicesPage() {
  const { notify } = usePortalData()
  const [invoices, setInvoices] = useState<VendorInvoiceApi[]>([])
  const [loading, setLoading] = useState(true)
  const [syncing, setSyncing] = useState(false)
  const [search, setSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('ALL')
  const [page, setPage] = useState(1)

  const loadInvoices = useCallback(() => {
    setLoading(true)
    apiRequest<VendorInvoiceApi[]>('/api/vendor/invoices')
      .then(setInvoices)
      .catch(() => setInvoices([]))
      .finally(() => setLoading(false))
  }, [])

  useEffect(() => {
    loadInvoices()
  }, [loadInvoices])

  async function handleSyncFromErp() {
    setSyncing(true)
    try {
      const res = await apiRequest<{ syncedInvoices: number; syncedItems: number; syncedPayments: number }>(
        '/api/vendor/sync',
        { method: 'POST' },
      )
      notify(
        `Synced ${res.syncedInvoices} invoice(s), ${res.syncedItems} item(s), ${res.syncedPayments} payment(s) from ERP.`,
        'success',
      )
      loadInvoices()
    } catch (err: unknown) {
      notify(err instanceof Error ? err.message : 'Failed to sync from ERP.', 'error')
    } finally {
      setSyncing(false)
    }
  }

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase()
    return invoices.filter((inv) => {
      const matchesSearch =
        !q ||
        inv.voucherNo.toLowerCase().includes(q) ||
        inv.outletName.toLowerCase().includes(q)
      const matchesStatus = statusFilter === 'ALL' || inv.status === statusFilter
      return matchesSearch && matchesStatus
    })
  }, [invoices, search, statusFilter])

  const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE))
  const safePage = Math.min(page, totalPages)
  const paginated = filtered.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE)

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Supplies &amp; Invoices</h1>
          <p className="ag-muted">Track submitted supplies, verification status, and invoice amounts.</p>
        </div>
        <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap' }}>
          <button
            type="button"
            className="ag-btn ag-btn-ghost"
            onClick={() => void handleSyncFromErp()}
            disabled={syncing}
          >
            <RefreshCw size={16} />
            <span>{syncing ? 'Syncing...' : 'Sync from ERP'}</span>
          </button>
          <Link to="/vendor/submit-invoice" className="ag-btn ag-btn-gold">
            <PlusCircle size={18} />
            <span>Submit Supply</span>
          </Link>
        </div>
      </div>

      <section className="ag-card">
        <div className="ag-toolbar">
          <div className="ag-search-box">
            <Search size={16} />
            <input
              type="text"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setPage(1)
              }}
              placeholder="Search Invoice / Voucher # or Outlet..."
            />
          </div>

          <div className="ag-filters">
            <select
              value={statusFilter}
              onChange={(e) => {
                setStatusFilter(e.target.value)
                setPage(1)
              }}
            >
              <option value="ALL">All Statuses</option>
              <option value="Pending Verification">Pending Verification</option>
              <option value="Approved">Approved</option>
              <option value="Returned to Vendor">Returned to Vendor</option>
            </select>
          </div>
        </div>

        {loading ? (
          <p className="ag-muted">Loading invoices...</p>
        ) : paginated.length === 0 ? (
          <p className="ag-muted" style={{ padding: '1.5rem 0', textAlign: 'center' }}>
            No invoices found.
          </p>
        ) : (
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>Voucher / Invoice #</th>
                  <th>Invoice Date</th>
                  <th>Outlet Name</th>
                  <th>Invoice Amount</th>
                  <th>Status</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {paginated.map((inv) => (
                  <tr key={inv.purchaseVoucherId}>
                    <td>
                      <strong>{inv.voucherNo}</strong>
                    </td>
                    <td>{inv.invoiceDate ?? inv.purchaseDate?.slice(0, 10) ?? '-'}</td>
                    <td>{inv.outletName}</td>
                    <td>₹ {(inv.totalPrice || inv.invoiceValue).toLocaleString('en-IN', { minimumFractionDigits: 2 })}</td>
                    <td>
                      <StatusBadge status={inv.status} />
                    </td>
                    <td>
                      <Link
                        to={`/vendor/invoices/${inv.purchaseVoucherId}`}
                        className="ag-btn ag-btn-ghost ag-btn-sm"
                      >
                        <Eye size={14} />
                        <span>View</span>
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: '1rem' }}>
          <span className="ag-muted">
            Showing {paginated.length} of {filtered.length} invoices
          </span>
          <div style={{ display: 'flex', gap: '0.5rem' }}>
            <button
              type="button"
              className="ag-btn ag-btn-ghost ag-btn-sm"
              disabled={safePage <= 1}
              onClick={() => setPage((p) => Math.max(1, p - 1))}
            >
              Previous
            </button>
            <span className="ag-muted" style={{ alignSelf: 'center' }}>
              Page {safePage} / {totalPages}
            </span>
            <button
              type="button"
              className="ag-btn ag-btn-ghost ag-btn-sm"
              disabled={safePage >= totalPages}
              onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
            >
              Next
            </button>
          </div>
        </div>
      </section>
    </>
  )
}
