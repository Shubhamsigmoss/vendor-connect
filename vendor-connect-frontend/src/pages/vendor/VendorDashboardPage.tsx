import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { AlertTriangle, ArrowRight, ClipboardList, IndianRupee, Package, PlusCircle, Truck } from 'lucide-react'
import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Legend,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts'
import { StatusBadge } from '../../components/common/StatusBadge'
import { useAuth } from '../../contexts/AuthContext'
import { apiRequest } from '../../services/api'

interface VendorOutlet {
  outletId: number
  outletName: string
  cityName: string | null
}

interface TrendPoint {
  month: string
  revenue: number
  poValue: number
  supplyCount: number
}

interface RecentSupply {
  purchaseVoucherId: number
  voucherNo: string
  outletName: string
  purchaseDate: string | null
  invoiceDate: string | null
  poId: number | null
  totalPrice: number
  invoiceValue: number
  status: string
}

interface TopSku {
  mappingId: number
  rmId: number
  rmCode: string
  rmName: string
  rmPrice: number
  taxPercent: number
  leadTimeDays: number | null
  isContractPrice: boolean
}

interface DashboardOverview {
  vendorId: number | null
  vendorName: string
  kpis: {
    totalPos: number
    totalSupplies: number
    totalSkus: number
    totalRevenue: number
    paidAmount: number
    pendingAmount: number
  }
  summary?: {
    totalInvoicesSubmitted: number
    pendingProcurementApproval: number
    pendingGoodsReceiptVerification: number
    pendingAccountsProcessing: number
    approvedInvoices: number
    invoicesOnHoldOrRejected: number
    totalOutstandingAmount: number
    paymentsCompletedCount: number
    paymentsCompletedAmount: number
  }
  alerts?: {
    openPosCount: number
    returnedSuppliesCount: number
    pendingVerificationCount: number
  }
  revenueTrend: TrendPoint[]
  recentSupplies: RecentSupply[]
  topSkus: TopSku[]
}

const formatMonthLabel = (month: string) => {
  const [year, m] = month.split('-')
  const date = new Date(Number(year), Number(m) - 1, 1)
  if (Number.isNaN(date.getTime())) return month
  return date.toLocaleDateString('en-IN', { month: 'short', year: 'numeric' })
}

const formatCompactCurrency = (value: number) => {
  if (value === 0) return '₹0'
  if (value >= 100000) return `₹${(value / 100000).toFixed(value % 100000 === 0 ? 0 : 1)}L`
  if (value >= 1000) return `₹${(value / 1000).toFixed(value % 1000 === 0 ? 0 : 1)}k`
  return `₹${value}`
}

export function VendorDashboardPage() {
  const { user } = useAuth()
  const todayIso = new Date().toISOString().slice(0, 10)
  const [outlets, setOutlets] = useState<VendorOutlet[]>([])
  const [outletId, setOutletId] = useState('')
  const [fromDate, setFromDate] = useState(todayIso)
  const [toDate, setToDate] = useState(todayIso)
  const [appliedFilters, setAppliedFilters] = useState({
    outletId: '',
    fromDate: todayIso,
    toDate: todayIso,
  })
  const [overview, setOverview] = useState<DashboardOverview | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    apiRequest<VendorOutlet[]>('/api/vendor/outlets')
      .then(setOutlets)
      .catch(() => setOutlets([]))
  }, [])

  useEffect(() => {
    let active = true
    setLoading(true)

    const params = new URLSearchParams()
    if (appliedFilters.outletId) params.set('outletId', appliedFilters.outletId)
    if (appliedFilters.fromDate) params.set('fromDate', appliedFilters.fromDate)
    if (appliedFilters.toDate) params.set('toDate', appliedFilters.toDate)
    const qs = params.toString()

    apiRequest<DashboardOverview>(`/api/vendor/dashboard-overview${qs ? `?${qs}` : ''}`)
      .then((res) => {
        if (active) setOverview(res)
      })
      .catch(() => {
        if (active) setOverview(null)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [appliedFilters])

  const kpis = overview?.kpis
  const summary = overview?.summary
  const alerts = overview?.alerts

  const invoiceStatusChartData = [
    { name: 'Submitted', count: summary?.totalInvoicesSubmitted ?? kpis?.totalSupplies ?? 0, color: '#173d35' },
    { name: 'Pending', count: summary?.pendingProcurementApproval ?? 0, color: '#d97706' },
    { name: 'Approved', count: summary?.approvedInvoices ?? 0, color: '#1d6f54' },
    { name: 'Returned', count: summary?.invoicesOnHoldOrRejected ?? 0, color: '#dc2626' },
    { name: 'Paid', count: summary?.paymentsCompletedCount ?? 0, color: '#0f766e' },
  ]

  const paymentAmountChartData = [
    { name: 'Paid', amount: Math.round((summary?.paymentsCompletedAmount ?? kpis?.paidAmount ?? 0) * 100) / 100, color: '#1d6f54' },
    { name: 'Outstanding', amount: Math.round((summary?.totalOutstandingAmount ?? kpis?.pendingAmount ?? 0) * 100) / 100, color: '#d97706' },
  ]

  return (
    <>
      <div
        className="ag-page-header"
        style={{
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: '0.75rem',
          flexWrap: 'nowrap',
        }}
      >
        <div style={{ minWidth: 0, flex: '1 1 auto' }}>
          <h1 style={{ whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
            {overview?.vendorName || user?.vendorName || user?.fullName || 'Vendor Dashboard'}
          </h1>
          <p className="ag-muted" style={{ whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
            Overview of your purchase orders, supplies, and approved items.
          </p>
        </div>
        <form
          className="ag-filters"
          onSubmit={(e) => {
            e.preventDefault()
            setAppliedFilters({ outletId, fromDate, toDate })
          }}
          style={{
            flex: '0 0 auto',
            flexWrap: 'nowrap',
            justifyContent: 'flex-end',
            alignItems: 'center',
            gap: '0.45rem',
          }}
        >
          <select
            value={outletId}
            onChange={(e) => setOutletId(e.target.value)}
            aria-label="Filter by outlet"
            style={{ maxWidth: 145 }}
          >
            <option value="">All Outlets</option>
            {outlets.map((o) => (
              <option key={o.outletId} value={String(o.outletId)}>
                {o.outletName}
              </option>
            ))}
          </select>
          <input
            type="date"
            value={fromDate}
            onChange={(e) => setFromDate(e.target.value)}
            aria-label="From date"
            style={{ width: 134 }}
          />
          <input
            type="date"
            value={toDate}
            onChange={(e) => setToDate(e.target.value)}
            aria-label="To date"
            style={{ width: 134 }}
          />
          <button
            type="submit"
            className="ag-btn ag-btn-primary ag-btn-sm"
          >
            Apply
          </button>
          {(outletId ||
            fromDate !== todayIso ||
            toDate !== todayIso ||
            appliedFilters.outletId ||
            appliedFilters.fromDate !== todayIso ||
            appliedFilters.toDate !== todayIso) && (
            <button
              type="button"
              className="ag-btn ag-btn-ghost ag-btn-sm"
              onClick={() => {
                setOutletId('')
                setFromDate(todayIso)
                setToDate(todayIso)
                setAppliedFilters({ outletId: '', fromDate: todayIso, toDate: todayIso })
              }}
            >
              Reset
            </button>
          )}
          <Link to="/vendor/submit-invoice" className="ag-btn ag-btn-gold">
            <PlusCircle size={16} />
            <span>Submit Supply</span>
          </Link>
        </form>
      </div>

      {/* Quick Alerts */}
      {alerts && (alerts.openPosCount > 0 || alerts.returnedSuppliesCount > 0 || alerts.pendingVerificationCount > 0) && (
        <section
          className="ag-card"
          style={{
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
            gap: '0.75rem',
            flexWrap: 'wrap',
            background: '#fffbeb',
            borderColor: '#fde68a',
          }}
        >
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.55rem', fontSize: '0.88rem', color: '#92400e' }}>
            <AlertTriangle size={17} />
            <span>
              <strong>Action Summary:</strong> {alerts.openPosCount} Open POs • {alerts.pendingVerificationCount}{' '}
              Pending Verification • {alerts.returnedSuppliesCount} Returned Supplies
            </span>
          </div>
          <Link to="/vendor/pos" style={{ color: '#92400e', fontWeight: 600, fontSize: '0.84rem', textDecoration: 'none' }}>
            Review POs →
          </Link>
        </section>
      )}

      {/* KPI Strip */}
      <section className="ag-kpi-grid">
        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Total POs</div>
            <div className="ag-kpi-value">{loading ? '—' : kpis?.totalPos ?? 0}</div>
          </div>
          <div className="ag-kpi-icon">
            <ClipboardList size={18} />
          </div>
        </div>

        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Supplies</div>
            <div className="ag-kpi-value">{loading ? '—' : kpis?.totalSupplies ?? 0}</div>
          </div>
          <div className="ag-kpi-icon">
            <Truck size={18} />
          </div>
        </div>

        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Mapped SKUs</div>
            <div className="ag-kpi-value">{loading ? '—' : kpis?.totalSkus ?? 0}</div>
          </div>
          <div className="ag-kpi-icon">
            <Package size={18} />
          </div>
        </div>

        <div className="ag-kpi-card">
          <div>
            <div className="ag-kpi-label">Total Revenue</div>
            <div className="ag-kpi-value">
              {loading ? '—' : `₹${(kpis?.totalRevenue ?? 0).toLocaleString('en-IN')}`}
            </div>
          </div>
          <div className="ag-kpi-icon">
            <IndianRupee size={18} />
          </div>
        </div>
      </section>

      {/* Invoice & Payment Summary Bar Charts */}
      <section className="ag-card">
        <div className="ag-card-header">
          <h2>Invoice &amp; Payment Breakdown</h2>
          <Link
            to="/vendor/invoices"
            style={{
              color: 'var(--ag-secondary)',
              fontWeight: 600,
              fontSize: '0.84rem',
              textDecoration: 'none',
              display: 'inline-flex',
              alignItems: 'center',
              gap: '0.3rem',
            }}
          >
            <span>View All Invoices</span>
            <ArrowRight size={14} />
          </Link>
        </div>
        {loading ? (
          <p className="ag-muted">Loading breakdown...</p>
        ) : (
          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(280px, 1fr))',
              gap: '1.25rem',
              alignItems: 'center',
            }}
          >
            <div>
              <div className="ag-muted" style={{ fontSize: '0.82rem', fontWeight: 600, marginBottom: '0.4rem' }}>
                Invoice Status (Count)
              </div>
              <div style={{ width: '100%', height: 220 }}>
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={invoiceStatusChartData} margin={{ top: 8, right: 12, left: -12, bottom: 4 }}>
                    <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="rgba(23, 61, 53, 0.08)" />
                    <XAxis dataKey="name" tick={{ fontSize: 12, fill: '#4b5563' }} axisLine={false} tickLine={false} />
                    <YAxis allowDecimals={false} tick={{ fontSize: 12, fill: '#4b5563' }} axisLine={false} tickLine={false} />
                    <Tooltip
                      formatter={(value) => [Number(value ?? 0), 'Invoices']}
                      contentStyle={{
                        borderRadius: 8,
                        border: '1px solid rgba(23, 61, 53, 0.12)',
                        boxShadow: '0 4px 12px rgba(0, 0, 0, 0.06)',
                      }}
                    />
                    <Bar dataKey="count" radius={[6, 6, 0, 0]} maxBarSize={44}>
                      {invoiceStatusChartData.map((entry) => (
                        <Cell key={entry.name} fill={entry.color} />
                      ))}
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>

            <div>
              <div className="ag-muted" style={{ fontSize: '0.82rem', fontWeight: 600, marginBottom: '0.4rem' }}>
                Payment Summary (Paid vs Outstanding)
              </div>
              <div style={{ width: '100%', height: 220 }}>
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={paymentAmountChartData} margin={{ top: 8, right: 12, left: 4, bottom: 4 }}>
                    <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="rgba(23, 61, 53, 0.08)" />
                    <XAxis dataKey="name" tick={{ fontSize: 12, fill: '#4b5563' }} axisLine={false} tickLine={false} />
                    <YAxis
                      tickFormatter={formatCompactCurrency}
                      tick={{ fontSize: 12, fill: '#4b5563' }}
                      axisLine={false}
                      tickLine={false}
                      width={56}
                    />
                    <Tooltip
                      formatter={(value) => [
                        `₹${Number(value ?? 0).toLocaleString('en-IN', { maximumFractionDigits: 2 })}`,
                        'Amount',
                      ]}
                      contentStyle={{
                        borderRadius: 8,
                        border: '1px solid rgba(23, 61, 53, 0.12)',
                        boxShadow: '0 4px 12px rgba(0, 0, 0, 0.06)',
                      }}
                    />
                    <Bar dataKey="amount" radius={[6, 6, 0, 0]} maxBarSize={56}>
                      {paymentAmountChartData.map((entry) => (
                        <Cell key={entry.name} fill={entry.color} />
                      ))}
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>
          </div>
        )}
      </section>

      {/* Top Section: Revenues & POs Chart */}
      <section className="ag-card">
        <div className="ag-card-header">
          <h2>Revenues &amp; POs</h2>
          <Link
            to="/vendor/reports"
            style={{
              color: 'var(--ag-secondary)',
              fontWeight: 600,
              fontSize: '0.84rem',
              textDecoration: 'none',
              display: 'inline-flex',
              alignItems: 'center',
              gap: '0.3rem',
            }}
          >
            <span>View Reports</span>
            <ArrowRight size={14} />
          </Link>
        </div>
        {loading ? (
          <p className="ag-muted">Loading chart...</p>
        ) : !overview || overview.revenueTrend.length === 0 ? (
          <p className="ag-muted">No revenue or PO trend data available yet.</p>
        ) : (
          <div style={{ width: '100%', height: 280 }}>
            <ResponsiveContainer width="100%" height="100%">
              {overview.revenueTrend.length <= 2 ? (
                <BarChart
                  data={overview.revenueTrend}
                  margin={{ top: 12, right: 20, left: 4, bottom: 4 }}
                  barGap={10}
                  barCategoryGap="30%"
                >
                  <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="rgba(23, 61, 53, 0.08)" />
                  <XAxis
                    dataKey="month"
                    tickFormatter={formatMonthLabel}
                    tick={{ fontSize: 12, fill: '#4b5563' }}
                    axisLine={false}
                    tickLine={false}
                  />
                  <YAxis
                    tickFormatter={formatCompactCurrency}
                    tick={{ fontSize: 12, fill: '#4b5563' }}
                    axisLine={false}
                    tickLine={false}
                    width={56}
                  />
                  <Tooltip
                    labelFormatter={(label) => formatMonthLabel(String(label ?? ''))}
                    formatter={(value) => `₹${Number(value ?? 0).toLocaleString('en-IN')}`}
                    contentStyle={{
                      borderRadius: 8,
                      border: '1px solid rgba(23, 61, 53, 0.12)',
                      boxShadow: '0 4px 12px rgba(0, 0, 0, 0.06)',
                    }}
                  />
                  <Legend iconType="circle" wrapperStyle={{ paddingTop: 8 }} />
                  <Bar dataKey="poValue" name="PO Value" fill="#d6a536" radius={[6, 6, 0, 0]} maxBarSize={56} />
                  <Bar dataKey="revenue" name="Supply Revenue" fill="#1d6f54" radius={[6, 6, 0, 0]} maxBarSize={56} />
                </BarChart>
              ) : (
                <AreaChart data={overview.revenueTrend} margin={{ top: 12, right: 20, left: 4, bottom: 4 }}>
                  <defs>
                    <linearGradient id="revGrad" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="5%" stopColor="#1d6f54" stopOpacity={0.3} />
                      <stop offset="95%" stopColor="#1d6f54" stopOpacity={0.02} />
                    </linearGradient>
                    <linearGradient id="poGrad" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="5%" stopColor="#e8b84a" stopOpacity={0.3} />
                      <stop offset="95%" stopColor="#e8b84a" stopOpacity={0.02} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="rgba(23, 61, 53, 0.08)" />
                  <XAxis
                    dataKey="month"
                    tickFormatter={formatMonthLabel}
                    tick={{ fontSize: 12, fill: '#4b5563' }}
                    axisLine={false}
                    tickLine={false}
                    padding={{ left: 20, right: 20 }}
                  />
                  <YAxis
                    tickFormatter={formatCompactCurrency}
                    tick={{ fontSize: 12, fill: '#4b5563' }}
                    axisLine={false}
                    tickLine={false}
                    width={56}
                  />
                  <Tooltip
                    labelFormatter={(label) => formatMonthLabel(String(label ?? ''))}
                    formatter={(value) => `₹${Number(value ?? 0).toLocaleString('en-IN')}`}
                    contentStyle={{
                      borderRadius: 8,
                      border: '1px solid rgba(23, 61, 53, 0.12)',
                      boxShadow: '0 4px 12px rgba(0, 0, 0, 0.06)',
                    }}
                  />
                  <Legend iconType="circle" wrapperStyle={{ paddingTop: 8 }} />
                  <Area
                    type="monotone"
                    dataKey="revenue"
                    name="Supply Revenue"
                    stroke="#1d6f54"
                    strokeWidth={2}
                    dot={{ r: 3.5, fill: '#1d6f54' }}
                    activeDot={{ r: 5 }}
                    fillOpacity={1}
                    fill="url(#revGrad)"
                  />
                  <Area
                    type="monotone"
                    dataKey="poValue"
                    name="PO Value"
                    stroke="#d6a536"
                    strokeWidth={2}
                    dot={{ r: 3.5, fill: '#d6a536' }}
                    activeDot={{ r: 5 }}
                    fillOpacity={1}
                    fill="url(#poGrad)"
                  />
                </AreaChart>
              )}
            </ResponsiveContainer>
          </div>
        )}
      </section>

      {/* Middle Section: Supplies */}
      <section className="ag-card">
        <div className="ag-card-header">
          <h2>Supplies</h2>
          <Link
            to="/vendor/supplies"
            style={{
              color: 'var(--ag-secondary)',
              fontWeight: 600,
              fontSize: '0.84rem',
              textDecoration: 'none',
              display: 'inline-flex',
              alignItems: 'center',
              gap: '0.3rem',
            }}
          >
            <span>View All Supplies</span>
            <ArrowRight size={14} />
          </Link>
        </div>
        {loading ? (
          <p className="ag-muted">Loading supplies...</p>
        ) : !overview || overview.recentSupplies.length === 0 ? (
          <p className="ag-muted">No supplies submitted yet.</p>
        ) : (
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>Voucher / Invoice</th>
                  <th>Date</th>
                  <th>Outlet</th>
                  <th>PO #</th>
                  <th>Status</th>
                  <th style={{ textAlign: 'right' }}>Amount</th>
                </tr>
              </thead>
              <tbody>
                {overview.recentSupplies.map((s) => (
                  <tr key={s.purchaseVoucherId}>
                    <td>
                      <Link
                        to={`/vendor/invoices/${s.purchaseVoucherId}`}
                        style={{ color: 'var(--ag-primary)', fontWeight: 600, textDecoration: 'none' }}
                      >
                        {s.voucherNo}
                      </Link>
                    </td>
                    <td>{s.invoiceDate || (s.purchaseDate ? s.purchaseDate.slice(0, 10) : '-')}</td>
                    <td>{s.outletName}</td>
                    <td>{s.poId ? `PO-${s.poId}` : '-'}</td>
                    <td>
                      <StatusBadge status={s.status} />
                    </td>
                    <td style={{ textAlign: 'right' }}>
                      ₹{(s.totalPrice || s.invoiceValue).toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {/* Bottom Section: SKUs */}
      <section className="ag-card">
        <div className="ag-card-header">
          <h2>SKUs</h2>
          <Link
            to="/vendor/skus"
            style={{
              color: 'var(--ag-secondary)',
              fontWeight: 600,
              fontSize: '0.84rem',
              textDecoration: 'none',
              display: 'inline-flex',
              alignItems: 'center',
              gap: '0.3rem',
            }}
          >
            <span>View All SKUs</span>
            <ArrowRight size={14} />
          </Link>
        </div>
        {loading ? (
          <p className="ag-muted">Loading SKUs...</p>
        ) : !overview || overview.topSkus.length === 0 ? (
          <p className="ag-muted">No SKUs mapped to your vendor account.</p>
        ) : (
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>SKU Code</th>
                  <th>Material Name</th>
                  <th style={{ textAlign: 'right' }}>Approved Price</th>
                  <th style={{ textAlign: 'right' }}>Lead Time</th>
                  <th>Pricing</th>
                </tr>
              </thead>
              <tbody>
                {overview.topSkus.map((sku) => (
                  <tr key={sku.mappingId}>
                    <td><strong>{sku.rmCode}</strong></td>
                    <td>{sku.rmName}</td>
                    <td style={{ textAlign: 'right' }}>
                      ₹{sku.rmPrice.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                    </td>
                    <td style={{ textAlign: 'right' }}>
                      {sku.leadTimeDays !== null ? `${sku.leadTimeDays} days` : '-'}
                    </td>
                    <td>
                      <span
                        className="ag-badge"
                        style={
                          sku.isContractPrice
                            ? { background: '#dcfce7', color: '#166534', borderColor: '#86efac' }
                            : { background: '#e0f2fe', color: '#075985', borderColor: '#7dd3fc' }
                        }
                      >
                        {sku.isContractPrice ? 'Contract' : 'Standard'}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  )
}
