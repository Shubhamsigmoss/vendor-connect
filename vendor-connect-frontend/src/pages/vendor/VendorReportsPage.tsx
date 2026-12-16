import { useEffect, useState } from 'react'
import { ClipboardList, Download, IndianRupee, Truck, Wallet } from 'lucide-react'
import { apiRequest } from '../../services/api'

interface DashboardOverview {
  kpis: {
    totalPos: number
    totalSupplies: number
    totalSkus: number
    totalRevenue: number
    paidAmount: number
    pendingAmount: number
  }
  revenueTrend: { month: string; revenue: number; poValue: number; supplyCount: number }[]
}

function downloadCsv(filename: string, rows: string[][]) {
  const csv = rows.map((r) => r.map((c) => `"${String(c ?? '').replace(/"/g, '""')}"`).join(',')).join('\n')
  const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  a.click()
  URL.revokeObjectURL(url)
}

export function VendorReportsPage() {
  const [data, setData] = useState<DashboardOverview | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    let active = true
    apiRequest<DashboardOverview>('/api/vendor/dashboard-overview')
      .then((res) => {
        if (active) setData(res)
      })
      .catch(() => {
        if (active) setData(null)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [])

  function exportMonthlyCsv() {
    if (!data) return
    const rows = [
      ['Month', 'Supply Revenue', 'PO Value', 'Supply Count'],
      ...data.revenueTrend.map((t) => [t.month, String(t.revenue), String(t.poValue), String(t.supplyCount)]),
    ]
    downloadCsv('vendor-monthly-report.csv', rows)
  }

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Reports</h1>
          <p className="ag-muted">Monthly supply, PO, and payment summary for your vendor account.</p>
        </div>
        {data && data.revenueTrend.length > 0 && (
          <button type="button" className="ag-btn ag-btn-primary" onClick={exportMonthlyCsv}>
            <Download size={16} />
            <span>Export CSV</span>
          </button>
        )}
      </div>

      {loading ? (
        <section className="ag-card"><p className="ag-muted">Loading report data...</p></section>
      ) : !data ? (
        <section className="ag-card"><p className="ag-muted">Unable to load report data.</p></section>
      ) : (
        <>
          <section className="ag-kpi-grid">
            <div className="ag-kpi-card">
              <div>
                <div className="ag-kpi-label">Total POs</div>
                <div className="ag-kpi-value">{data.kpis.totalPos}</div>
              </div>
              <div className="ag-kpi-icon">
                <ClipboardList size={18} />
              </div>
            </div>
            <div className="ag-kpi-card">
              <div>
                <div className="ag-kpi-label">Total Supplies</div>
                <div className="ag-kpi-value">{data.kpis.totalSupplies}</div>
              </div>
              <div className="ag-kpi-icon">
                <Truck size={18} />
              </div>
            </div>
            <div className="ag-kpi-card">
              <div>
                <div className="ag-kpi-label">Total Revenue</div>
                <div className="ag-kpi-value">₹{data.kpis.totalRevenue.toLocaleString('en-IN')}</div>
              </div>
              <div className="ag-kpi-icon">
                <IndianRupee size={18} />
              </div>
            </div>
            <div className="ag-kpi-card">
              <div>
                <div className="ag-kpi-label">Outstanding</div>
                <div className="ag-kpi-value">₹{data.kpis.pendingAmount.toLocaleString('en-IN')}</div>
              </div>
              <div className="ag-kpi-icon">
                <Wallet size={18} />
              </div>
            </div>
          </section>

          <section className="ag-card">
            <div className="ag-card-header">
              <h2>Monthly Breakdown</h2>
            </div>
            {data.revenueTrend.length === 0 ? (
              <p className="ag-muted">No monthly activity recorded yet.</p>
            ) : (
              <div className="ag-table-wrap">
                <table className="ag-table">
                  <thead>
                    <tr>
                      <th>Month</th>
                      <th style={{ textAlign: 'right' }}>Supplies</th>
                      <th style={{ textAlign: 'right' }}>PO Value</th>
                      <th style={{ textAlign: 'right' }}>Supply Revenue</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.revenueTrend.map((row) => (
                      <tr key={row.month}>
                        <td><strong>{row.month}</strong></td>
                        <td style={{ textAlign: 'right' }}>{row.supplyCount}</td>
                        <td style={{ textAlign: 'right' }}>₹{row.poValue.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</td>
                        <td style={{ textAlign: 'right' }}>₹{row.revenue.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}
    </>
  )
}
