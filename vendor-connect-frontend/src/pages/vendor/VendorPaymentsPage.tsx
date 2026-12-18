import { useCallback, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { CheckCircle2, Clock, History, IndianRupee, RefreshCw, Search, X } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { StatusBadge } from '../../components/common/StatusBadge'
import { usePortalData } from '../../contexts/PortalDataContext'
import { apiRequest, buildQuery, type PagedResult } from '../../services/api'

interface VendorPaymentsPagedApi extends PagedResult<VendorPaymentApi> {
  summary: {
    totalInvoiced: number
    totalPaid: number
    totalOutstanding: number
  }
}

interface VendorPaymentTransactionApi {
  paymentId: number
  purchaseVoucherId: number
  vendorId: number
  brandId?: number | null
  brandName: string | null
  paidAmount: number
  paymentType: string
  paymentSource: string
  referenceNo: string | null
  paymentDate: string
  remarks: string | null
  createdBy: string | null
  createdAtUtc: string
}

interface VendorPaymentApi {
  purchaseVoucherId: number
  voucherNo: string
  outletName: string
  invoiceAmount: number
  paidAmount: number
  outstandingAmount: number
  paymentDate: string | null
  paymentStatus: string
  remarks: string | null
  brandId?: number | null
  brandName?: string | null
  latestPaymentSource?: string | null
  latestReferenceNo?: string | null
  transactionCount?: number
  transactions?: VendorPaymentTransactionApi[]
}

export function VendorPaymentsPage() {
  const { notify } = usePortalData()
  const [payments, setPayments] = useState<VendorPaymentApi[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [summary, setSummary] = useState({ totalInvoiced: 0, totalPaid: 0, totalOutstanding: 0 })
  const [loading, setLoading] = useState(true)
  const [syncing, setSyncing] = useState(false)
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('ALL')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const [historyTarget, setHistoryTarget] = useState<VendorPaymentApi | null>(null)

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 250)
    return () => clearTimeout(timer)
  }, [search])

  const loadPayments = useCallback(() => {
    setLoading(true)
    apiRequest<VendorPaymentsPagedApi>(
      `/api/vendor/payments${buildQuery({
        search: debouncedSearch,
        status: statusFilter !== 'ALL' ? statusFilter : undefined,
        page,
        pageSize,
      })}`,
    )
      .then((res) => {
        setPayments(res.items)
        setTotalCount(res.totalCount)
        setSummary(res.summary)
      })
      .catch(() => {
        setPayments([])
        setTotalCount(0)
      })
      .finally(() => setLoading(false))
  }, [debouncedSearch, statusFilter, page, pageSize])

  const initialSyncPromiseRef = useRef<Promise<void> | null>(null)

  useEffect(() => {
    let active = true
    if (!initialSyncPromiseRef.current) {
      setSyncing(true)
      initialSyncPromiseRef.current = apiRequest<{ syncedInvoices: number; syncedItems: number; syncedPayments: number }>(
        '/api/vendor/payments/sync',
        { method: 'POST' },
      )
        .then((res) => {
          if (res.syncedPayments > 0) {
            notify(`Synced ${res.syncedPayments} payment(s).`, 'success')
          }
        })
        .catch(() => {
          // Proceed to load existing payments even if auto-sync fails
        })
    }

    void initialSyncPromiseRef.current.then(() => {
      if (active) {
        setSyncing(false)
        loadPayments()
      }
    })

    return () => {
      active = false
    }
  }, [loadPayments, notify])

  async function handleRefresh() {
    setSyncing(true)
    try {
      const res = await apiRequest<{ syncedInvoices: number; syncedItems: number; syncedPayments: number }>(
        '/api/vendor/payments/sync',
        { method: 'POST' },
      )
      notify(
        res.syncedPayments > 0
          ? `Refreshed and synced ${res.syncedPayments} payment(s).`
          : 'Payments refreshed.',
        'success',
      )
      loadPayments()
    } catch (err: unknown) {
      notify(err instanceof Error ? err.message : 'Failed to refresh payments.', 'error')
    } finally {
      setSyncing(false)
    }
  }

  const { totalInvoiced, totalPaid, totalOutstanding } = summary

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Payments</h1>
          <p className="ag-muted">Track brand payments, payment sources, and outstanding balances.</p>
        </div>
        <button
          type="button"
          className="ag-btn ag-btn-ghost"
          onClick={() => void handleRefresh()}
          disabled={syncing}
        >
          <RefreshCw size={16} />
          <span>{syncing ? 'Refreshing...' : 'Refresh'}</span>
        </button>
      </div>

      <section className="ag-kpi-grid">
        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Total Invoiced</div>
            <div className="ag-kpi-value">{loading ? '—' : `₹${totalInvoiced.toLocaleString('en-IN')}`}</div>
          </div>
          <div className="ag-kpi-icon">
            <IndianRupee size={18} />
          </div>
        </div>
        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Total Paid</div>
            <div className="ag-kpi-value">{loading ? '—' : `₹${totalPaid.toLocaleString('en-IN')}`}</div>
          </div>
          <div className="ag-kpi-icon">
            <CheckCircle2 size={18} />
          </div>
        </div>
        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Outstanding Balance</div>
            <div className="ag-kpi-value">{loading ? '—' : `₹${totalOutstanding.toLocaleString('en-IN')}`}</div>
          </div>
          <div className="ag-kpi-icon">
            <Clock size={18} />
          </div>
        </div>
      </section>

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
              placeholder="Search Voucher #, Outlet, Brand, Source, UTR..."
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
              <option value="Paid">Paid</option>
              <option value="Partially Paid">Partially Paid</option>
              <option value="Pending">Pending</option>
            </select>
            <span className="ag-muted" style={{ margin: 0 }}>
              {totalCount} record{totalCount === 1 ? '' : 's'}
            </span>
          </div>
        </div>

        {loading ? (
          <p className="ag-muted">Loading payments...</p>
        ) : payments.length === 0 ? (
          <p className="ag-muted">No payment records found.</p>
        ) : (
          <>
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th style={{ minWidth: 145 }}>Voucher / Invoice #</th>
                  <th style={{ minWidth: 135 }}>Outlet</th>
                  <th style={{ minWidth: 145 }}>Brand</th>
                  <th style={{ textAlign: 'right', minWidth: 120 }}>Invoice Amount</th>
                  <th style={{ textAlign: 'right', minWidth: 115 }}>Paid Amount</th>
                  <th style={{ textAlign: 'right', minWidth: 115 }}>Outstanding</th>
                  <th style={{ minWidth: 140 }}>Payment Source</th>
                  <th style={{ minWidth: 110 }}>Last Updated</th>
                  <th style={{ textAlign: 'center', minWidth: 130 }}>Payment Status</th>
                  <th style={{ minWidth: 150 }}>Remarks</th>
                  <th style={{ textAlign: 'right', minWidth: 190 }}>Actions</th>
                </tr>
              </thead>
              <tbody>
                {payments.map((p) => (
                  <tr key={p.purchaseVoucherId}>
                    <td style={{ whiteSpace: 'nowrap' }}>
                      <Link
                        to={`/vendor/invoices/${p.purchaseVoucherId}`}
                        style={{ color: 'var(--ag-primary)', fontWeight: 600, textDecoration: 'none' }}
                      >
                        {p.voucherNo}
                      </Link>
                    </td>
                    <td style={{ whiteSpace: 'nowrap' }}>{p.outletName}</td>
                    <td style={{ whiteSpace: 'nowrap' }}>{p.brandName ?? '-'}</td>
                    <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      ₹{p.invoiceAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                    </td>
                    <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      ₹{p.paidAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                    </td>
                    <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      <strong>₹{p.outstandingAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                    </td>
                    <td style={{ whiteSpace: 'nowrap' }}>
                      {p.latestPaymentSource ? (
                        <div>
                          <span>{p.latestPaymentSource}</span>
                          {p.latestReferenceNo && (
                            <div className="ag-muted" style={{ fontSize: '0.78rem' }}>
                              {p.latestReferenceNo}
                            </div>
                          )}
                          {(p.transactionCount ?? 0) > 1 && (
                            <div className="ag-muted" style={{ fontSize: '0.75rem' }}>
                              {p.transactionCount} installments
                            </div>
                          )}
                        </div>
                      ) : (
                        '-'
                      )}
                    </td>
                    <td style={{ whiteSpace: 'nowrap' }}>{p.paymentDate ? p.paymentDate.slice(0, 10) : '-'}</td>
                    <td style={{ textAlign: 'center', whiteSpace: 'nowrap' }}>
                      <StatusBadge status={p.paymentStatus} />
                    </td>
                    <td className="ag-muted" style={{ maxWidth: 240 }}>
                      {p.remarks ?? '-'}
                    </td>
                    <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      <button
                        type="button"
                        className="ag-btn ag-btn-ghost ag-btn-sm"
                        style={{ whiteSpace: 'nowrap' }}
                        onClick={() => setHistoryTarget(p)}
                        title="View payment installments"
                      >
                        <History size={14} />
                        <span>History ({p.transactionCount ?? 0})</span>
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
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
          </>
        )}
      </section>

      {historyTarget && (
        <div className="ag-modal-backdrop" onClick={() => setHistoryTarget(null)}>
          <div
            className="ag-modal"
            style={{ maxWidth: 780, width: '95vw', maxHeight: '85vh', overflow: 'auto' }}
            onClick={(e) => e.stopPropagation()}
          >
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.75rem' }}>
              <div>
                <h3 style={{ margin: 0 }}>Payment History — {historyTarget.voucherNo}</h3>
                <p className="ag-muted" style={{ margin: '0.2rem 0 0' }}>
                  Invoice: ₹{historyTarget.invoiceAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })} | Paid: ₹
                  {historyTarget.paidAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })} | Outstanding: ₹
                  {historyTarget.outstandingAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                </p>
              </div>
              <button type="button" className="ag-btn ag-btn-ghost ag-btn-sm" onClick={() => setHistoryTarget(null)}>
                <X size={16} />
              </button>
            </div>

            {!historyTarget.transactions || historyTarget.transactions.length === 0 ? (
              <p className="ag-muted">No ledger transactions recorded yet for this invoice.</p>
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
                      <th style={{ textAlign: 'right' }}>Amount</th>
                      <th>Remarks</th>
                    </tr>
                  </thead>
                  <tbody>
                    {historyTarget.transactions.map((tx) => (
                      <tr key={tx.paymentId}>
                        <td>{tx.paymentDate.slice(0, 10)}</td>
                        <td>{tx.brandName ?? '-'}</td>
                        <td>
                          <StatusBadge status={tx.paymentType === 'Full' ? 'Paid' : 'Partially Paid'} />
                        </td>
                        <td>{tx.paymentSource}</td>
                        <td>{tx.referenceNo ?? '-'}</td>
                        <td style={{ textAlign: 'right' }}>
                          <strong>₹{tx.paidAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                        </td>
                        <td className="ag-muted">{tx.remarks ?? '-'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </div>
      )}
    </>
  )
}
