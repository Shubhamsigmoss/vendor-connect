import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { Eye, PlusCircle, Search } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { StatusBadge } from '../../components/common/StatusBadge'
import { apiRequest, buildQuery, type PagedResult } from '../../services/api'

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

export function VendorInvoicesPage() {
  const [invoices, setInvoices] = useState<VendorInvoiceApi[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('ALL')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 250)
    return () => clearTimeout(timer)
  }, [search])

  useEffect(() => {
    let active = true
    setLoading(true)
    apiRequest<PagedResult<VendorInvoiceApi>>(
      `/api/vendor/invoices${buildQuery({
        search: debouncedSearch,
        status: statusFilter !== 'ALL' ? statusFilter : undefined,
        page,
        pageSize,
      })}`,
    )
      .then((res) => {
        if (!active) return
        setInvoices(res.items)
        setTotalCount(res.totalCount)
      })
      .catch(() => {
        if (!active) return
        setInvoices([])
        setTotalCount(0)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [debouncedSearch, statusFilter, page, pageSize])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Supplies &amp; Invoices</h1>
          <p className="ag-muted">Track submitted supplies, verification status, and invoice amounts.</p>
        </div>
        <Link to="/vendor/submit-invoice" className="ag-btn ag-btn-gold">
          <PlusCircle size={18} />
          <span>Submit Supply</span>
        </Link>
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
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault()
                  setDebouncedSearch(search.trim())
                  setPage(1)
                }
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
        ) : invoices.length === 0 ? (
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
                {invoices.map((inv) => (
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

        <Pagination
          page={page}
          pageSize={pageSize}
          totalItems={totalCount}
          onPageChange={setPage}
          onPageSizeChange={(size) => {
            setPageSize(size)
            setPage(1)
          }}
        />
      </section>
    </>
  )
}
