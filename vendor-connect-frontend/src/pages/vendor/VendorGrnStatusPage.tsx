import { useEffect, useState } from 'react'
import { Pagination } from '../../components/common/Pagination'
import { StatusBadge } from '../../components/common/StatusBadge'
import { apiRequest, buildQuery, type PagedResult } from '../../services/api'

interface VendorGrnStatusApi {
  purchaseVoucherId: number
  voucherNo: string
  outletName: string
  purchaseDate: string | null
  verificationStatus: string
  verifiedBy: string | null
  verifiedDateTime: string | null
  documentCount: number
  remarks: string | null
}

export function VendorGrnStatusPage() {
  const [grns, setGrns] = useState<VendorGrnStatusApi[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [loading, setLoading] = useState(true)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  useEffect(() => {
    let active = true
    setLoading(true)
    apiRequest<PagedResult<VendorGrnStatusApi>>(`/api/vendor/grn-status${buildQuery({ page, pageSize })}`)
      .then((res) => {
        if (!active) return
        setGrns(res.items)
        setTotalCount(res.totalCount)
      })
      .catch(() => {
        if (!active) return
        setGrns([])
        setTotalCount(0)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [page, pageSize])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>GRN Status</h1>
          <p className="ag-muted">Goods receipt verification status and attached GRN documents.</p>
        </div>
      </div>

      <section className="ag-card">
        {loading ? (
          <p className="ag-muted">Loading GRN status...</p>
        ) : grns.length === 0 ? (
          <p className="ag-muted">No GRN records found for your vendor account.</p>
        ) : (
          <>
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>Voucher / Invoice #</th>
                  <th>Outlet</th>
                  <th>Date</th>
                  <th>GRN Docs</th>
                  <th>Verification Status</th>
                  <th>Verified By</th>
                  <th>Remarks</th>
                </tr>
              </thead>
              <tbody>
                {grns.map((g) => (
                  <tr key={g.purchaseVoucherId}>
                    <td>
                      <strong>{g.voucherNo}</strong>
                    </td>
                    <td>{g.outletName}</td>
                    <td>{g.purchaseDate ? g.purchaseDate.slice(0, 10) : '-'}</td>
                    <td>{g.documentCount}</td>
                    <td>
                      <StatusBadge status={g.verificationStatus} />
                    </td>
                    <td>{g.verifiedBy ?? '-'}</td>
                    <td className="ag-muted">{g.remarks ?? '-'}</td>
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
    </>
  )
}
