import { useEffect, useState } from 'react'
import { Download, Package, Search } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { apiRequest, buildQuery, type PagedResult } from '../../services/api'

interface VendorOutlet {
  outletId: number
  outletName: string
  cityName: string | null
}

interface VendorSku {
  mappingId: number
  rmId: number
  rmCode: string
  rmName: string
  rmPrice: number
  taxPercent: number
  leadTimeDays: number | null
  isContractPrice: boolean
}

function exportSkusCsv(rows: VendorSku[]) {
  const csv = [
    ['RM ID', 'SKU Code', 'Material Name', 'Approved Price', 'Tax %', 'Lead Time (Days)', 'Pricing Type'],
    ...rows.map((s) => [
      String(s.rmId),
      s.rmCode,
      s.rmName,
      String(s.rmPrice),
      String(s.taxPercent),
      s.leadTimeDays !== null ? String(s.leadTimeDays) : '',
      s.isContractPrice ? 'Contract' : 'Standard',
    ]),
  ]
    .map((r) => r.map((c) => `"${String(c).replace(/"/g, '""')}"`).join(','))
    .join('\n')

  const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = 'vendor-skus.csv'
  a.click()
  URL.revokeObjectURL(url)
}

export function VendorSkusPage() {
  const [skus, setSkus] = useState<VendorSku[]>([])
  const [totalCount, setTotalCount] = useState(0)
  const [outlets, setOutlets] = useState<VendorOutlet[]>([])
  const [selectedOutletId, setSelectedOutletId] = useState('')
  const [loading, setLoading] = useState(true)
  const [exporting, setExporting] = useState(false)
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 250)
    return () => clearTimeout(timer)
  }, [search])

  useEffect(() => {
    apiRequest<VendorOutlet[]>('/api/vendor/outlets')
      .then(setOutlets)
      .catch(() => setOutlets([]))
  }, [])

  useEffect(() => {
    let active = true
    setLoading(true)
    const path = `/api/vendor/skus${buildQuery({
      outletId: selectedOutletId || undefined,
      search: debouncedSearch,
      page,
      pageSize,
    })}`
    apiRequest<PagedResult<VendorSku>>(path)
      .then((res) => {
        if (!active) return
        setSkus(res.items)
        setTotalCount(res.totalCount)
      })
      .catch(() => {
        if (!active) return
        setSkus([])
        setTotalCount(0)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [selectedOutletId, debouncedSearch, page, pageSize])

  async function handleExportCsv() {
    setExporting(true)
    try {
      const path = `/api/vendor/skus${buildQuery({
        outletId: selectedOutletId || undefined,
        search: debouncedSearch,
        page: 1,
        pageSize: 10000,
      })}`
      const res = await apiRequest<PagedResult<VendorSku>>(path)
      exportSkusCsv(res.items)
    } finally {
      setExporting(false)
    }
  }

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Supplied Items (SKUs)</h1>
          <p className="ag-muted">Approved items and outlet-specific pricing for your account.</p>
        </div>
        {totalCount > 0 && (
          <button
            type="button"
            className="ag-btn ag-btn-primary"
            disabled={exporting}
            onClick={() => void handleExportCsv()}
          >
            <Download size={16} />
            <span>{exporting ? 'Exporting...' : 'Export CSV'}</span>
          </button>
        )}
      </div>

      <section className="ag-card">
        <div className="ag-toolbar">
          <div className="ag-search-box">
            <Search size={16} />
            <input
              type="text"
              placeholder="Search SKU code, material name, or SKU ID..."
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
          <div className="ag-filters">
            <select
              value={selectedOutletId}
              onChange={(e) => {
                setSelectedOutletId(e.target.value)
                setPage(1)
              }}
            >
              <option value="">All Outlets (Base Rates)</option>
              {outlets.map((o) => (
                <option key={o.outletId} value={String(o.outletId)}>
                  {o.outletName} {o.cityName ? `(${o.cityName})` : ''}
                </option>
              ))}
            </select>
            <span className="ag-muted" style={{ margin: 0 }}>
              {totalCount} SKU{totalCount === 1 ? '' : 's'}
            </span>
          </div>
        </div>

        {loading ? (
          <p className="ag-muted">Loading mapped SKUs...</p>
        ) : skus.length === 0 ? (
          <div style={{ textAlign: 'center', padding: '2rem 1rem', color: 'var(--ag-muted)' }}>
            <Package size={28} />
            <p className="ag-muted">No SKUs mapped to your vendor account.</p>
          </div>
        ) : (
          <>
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>RM ID</th>
                  <th>SKU Code</th>
                  <th>Material Name</th>
                  <th style={{ textAlign: 'right' }}>Approved Price</th>
                  <th style={{ textAlign: 'right' }}>Tax %</th>
                  <th style={{ textAlign: 'right' }}>Lead Time</th>
                  <th>Pricing Type</th>
                </tr>
              </thead>
              <tbody>
                {skus.map((sku) => (
                  <tr key={sku.mappingId}>
                    <td>#{sku.rmId}</td>
                    <td><strong>{sku.rmCode}</strong></td>
                    <td>{sku.rmName}</td>
                    <td style={{ textAlign: 'right' }}>
                      ₹{sku.rmPrice.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
                    </td>
                    <td style={{ textAlign: 'right' }}>{sku.taxPercent}%</td>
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
