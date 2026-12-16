import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { PlusCircle } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { apiRequest } from '../../services/api'

interface VendorIndentSkuDto {
  rmId: number
  rmCode: string
  rmName: string
  requiredQty: number
  approvedRate: number | null
  taxPercent: number
}

interface VendorIndentDto {
  indentId: number
  outletId: number
  outletName: string
  indentDate: string | null
  remarks: string | null
  items: VendorIndentSkuDto[]
}

export function AvailableIndentsPage() {
  const [indents, setIndents] = useState<VendorIndentDto[]>([])
  const [loading, setLoading] = useState(true)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  const paginatedIndents = useMemo(() => {
    const start = (page - 1) * pageSize
    return indents.slice(start, start + pageSize)
  }, [indents, page, pageSize])

  useEffect(() => {
    apiRequest<VendorIndentDto[]>('/api/vendor/indents')
      .then(setIndents)
      .catch(() => setIndents([]))
      .finally(() => setLoading(false))
  }, [])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Available Indents</h1>
          <p className="ag-muted">Active purchase indents from your authorised outlets.</p>
        </div>
      </div>

      {loading ? (
        <section className="ag-card">
          <p className="ag-muted">Loading available indents...</p>
        </section>
      ) : indents.length === 0 ? (
        <section className="ag-card">
          <p className="ag-muted">No indents found for your authorised outlets.</p>
        </section>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          {paginatedIndents.map((ind) => (
            <section key={ind.indentId} className="ag-card">
              <div className="ag-card-header">
                <div>
                  <h2>Indent #{ind.indentId}</h2>
                  <p className="ag-muted">
                    {ind.outletName}
                    {ind.indentDate ? ` • Date: ${ind.indentDate.slice(0, 10)}` : ''}
                    {ind.remarks ? ` • ${ind.remarks}` : ''}
                  </p>
                </div>
                <Link
                  to={`/vendor/submit-invoice?outletId=${ind.outletId}&indentId=${ind.indentId}`}
                  className="ag-btn ag-btn-gold ag-btn-sm"
                >
                  <PlusCircle size={15} />
                  <span>Create Invoice</span>
                </Link>
              </div>

              <div className="ag-table-wrap">
                <table className="ag-table">
                  <thead>
                    <tr>
                      <th>SKU Code</th>
                      <th>SKU Item</th>
                      <th>Required Qty</th>
                      <th>Approved Rate</th>
                      <th>Tax %</th>
                    </tr>
                  </thead>
                  <tbody>
                    {ind.items.map((sku) => (
                      <tr key={sku.rmId}>
                        <td>{sku.rmCode}</td>
                        <td>
                          <strong>{sku.rmName}</strong>
                        </td>
                        <td>
                          <strong>{sku.requiredQty}</strong>
                        </td>
                        <td>₹ {(sku.approvedRate ?? 0).toLocaleString('en-IN')}</td>
                        <td>{sku.taxPercent}%</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </section>
          ))}
          <Pagination
            page={page}
            pageSize={pageSize}
            totalItems={indents.length}
            onPageChange={setPage}
            onPageSizeChange={(size) => {
              setPageSize(size)
              setPage(1)
            }}
          />
        </div>
      )}
    </>
  )
}
