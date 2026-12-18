import { Fragment, useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { ChevronDown, ChevronRight, ClipboardList, PlusCircle, Search } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { apiRequest, buildQuery, type PagedResult } from '../../services/api'

interface VendorPoItem {
  poItemId: number
  rmId: number
  rmName: string
  quantity: number
  rate: number
  taxPercent: number
  tax: number
  lineTotal: number
}

interface VendorPo {
  poId: number
  poNumber: string
  poDate: string | null
  deliveryDate: string | null
  outletId: number | null
  outletName: string
  poStatus: string
  poModel: string | null
  totalAmount: number
  supplyCount?: number
  suppliedAmount?: number
  items: VendorPoItem[]
}

export function VendorPosPage() {
  const navigate = useNavigate()
  const [pos, setPos] = useState<VendorPo[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const [expandedId, setExpandedId] = useState<number | null>(null)

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 250)
    return () => clearTimeout(timer)
  }, [search])

  useEffect(() => {
    let active = true
    setLoading(true)
    apiRequest<PagedResult<VendorPo>>(
      `/api/vendor/pos${buildQuery({ search: debouncedSearch, page, pageSize })}`,
    )
      .then((res) => {
        if (!active) return
        setPos(res.items)
        setTotalCount(res.totalCount)
      })
      .catch(() => {
        if (!active) return
        setPos([])
        setTotalCount(0)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [debouncedSearch, page, pageSize])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Purchase Orders</h1>
          <p className="ag-muted">Track purchase orders issued to your account and their item details.</p>
        </div>
      </div>

      <section className="ag-card">
        <div className="ag-toolbar">
          <div className="ag-search-box">
            <Search size={16} />
            <input
              type="text"
              placeholder="Search PO number, outlet, or status..."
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
            />
          </div>
          <span className="ag-muted" style={{ margin: 0 }}>
            {totalCount} PO{totalCount === 1 ? '' : 's'}
          </span>
        </div>

        {loading ? (
          <p className="ag-muted">Loading purchase orders...</p>
        ) : pos.length === 0 ? (
          <div style={{ textAlign: 'center', padding: '2rem 1rem', color: 'var(--ag-muted)' }}>
            <ClipboardList size={28} />
            <p className="ag-muted">No purchase orders found.</p>
          </div>
        ) : (
          <>
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th style={{ width: 36 }} />
                  <th>PO Number</th>
                  <th>PO Date</th>
                  <th>Delivery Date</th>
                  <th>Outlet</th>
                  <th>Status</th>
                  <th>Supply Status</th>
                  <th style={{ textAlign: 'right' }}>Total Amount</th>
                  <th style={{ textAlign: 'right' }}>Action</th>
                </tr>
              </thead>
              <tbody>
                {pos.map((po) => {
                  const isOpen = expandedId === po.poId
                  return (
                    <Fragment key={po.poId}>
                      <tr
                        style={{ cursor: 'pointer' }}
                        onClick={() => setExpandedId(isOpen ? null : po.poId)}
                      >
                        <td>{isOpen ? <ChevronDown size={16} /> : <ChevronRight size={16} />}</td>
                        <td><strong>{po.poNumber}</strong></td>
                        <td>{po.poDate ? po.poDate.slice(0, 10) : '-'}</td>
                        <td>{po.deliveryDate ? po.deliveryDate.slice(0, 10) : '-'}</td>
                        <td>{po.outletName}</td>
                        <td>
                          <span
                            className="ag-badge"
                            style={{ background: '#e0f2fe', color: '#075985', borderColor: '#7dd3fc' }}
                          >
                            {po.poStatus}
                          </span>
                        </td>
                        <td>
                          {(po.supplyCount ?? 0) > 0 ? (
                            <span
                              className="ag-badge"
                              style={{ background: '#dcfce7', color: '#166534', borderColor: '#86efac' }}
                              title={`Supplied ₹${(po.suppliedAmount ?? 0).toLocaleString('en-IN')}`}
                            >
                              Supplied ({po.supplyCount})
                            </span>
                          ) : (
                            <span
                              className="ag-badge"
                              style={{ background: '#fef3c7', color: '#92400e', borderColor: '#fde68a' }}
                            >
                              Pending Supply
                            </span>
                          )}
                        </td>
                        <td style={{ textAlign: 'right' }}>
                          ₹{po.totalAmount.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                        </td>
                        <td style={{ textAlign: 'right' }}>
                          <button
                            type="button"
                            className="ag-btn ag-btn-gold ag-btn-sm"
                            onClick={(e) => {
                              e.stopPropagation()
                              navigate(`/vendor/submit-invoice?poId=${po.poId}`)
                            }}
                          >
                            <PlusCircle size={14} />
                            <span>Create Supply</span>
                          </button>
                        </td>
                      </tr>
                      {isOpen && (
                        <tr>
                          <td colSpan={9} style={{ background: '#f8faf9', padding: '0.75rem 1rem' }}>
                            {po.items.length === 0 ? (
                              <span className="ag-muted">No line items recorded for this PO.</span>
                            ) : (
                              <table className="ag-table" style={{ margin: 0 }}>
                                <thead>
                                  <tr>
                                    <th>RM ID</th>
                                    <th>Material Name</th>
                                    <th style={{ textAlign: 'right' }}>Qty</th>
                                    <th style={{ textAlign: 'right' }}>Rate</th>
                                    <th style={{ textAlign: 'right' }}>Tax %</th>
                                    <th style={{ textAlign: 'right' }}>Line Total</th>
                                  </tr>
                                </thead>
                                <tbody>
                                  {po.items.map((it) => (
                                    <tr key={it.poItemId}>
                                      <td>#{it.rmId}</td>
                                      <td>{it.rmName}</td>
                                      <td style={{ textAlign: 'right' }}>{it.quantity}</td>
                                      <td style={{ textAlign: 'right' }}>₹{it.rate.toLocaleString('en-IN')}</td>
                                      <td style={{ textAlign: 'right' }}>{it.taxPercent}%</td>
                                      <td style={{ textAlign: 'right' }}>
                                        ₹{it.lineTotal.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                                      </td>
                                    </tr>
                                  ))}
                                </tbody>
                              </table>
                            )}
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  )
                })}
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
    </>
  )
}
