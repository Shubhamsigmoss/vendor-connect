import { useEffect, useMemo, useState } from 'react'
import { Download, Package, Search } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { apiRequest } from '../../services/api'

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
  const [outlets, setOutlets] = useState<VendorOutlet[]>([])
  const [selectedOutletId, setSelectedOutletId] = useState('')
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  useEffect(() => {
    apiRequest<VendorOutlet[]>('/api/vendor/outlets')
      .then(setOutlets)
      .catch(() => setOutlets([]))
  }, [])

  useEffect(() => {
    let active = true
    setLoading(true)
    const path = selectedOutletId ? `/api/vendor/skus?outletId=${selectedOutletId}` : '/api/vendor/skus'
    apiRequest<VendorSku[]>(path)
      .then((data) => {
        if (active) setSkus(data)
      })
      .catch(() => {
        if (active) setSkus([])
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [selectedOutletId])

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return skus
    return skus.filter(
      (s) =>
        s.rmCode.toLowerCase().includes(q) ||
        s.rmName.toLowerCase().includes(q) ||
        String(s.rmId).includes(q),
    )
  }, [skus, search])

  const paginatedSkus = useMemo(() => {
    const start = (page - 1) * pageSize
    return filtered.slice(start, start + pageSize)
  }, [filtered, page, pageSize])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Supplied Items (SKUs)</h1>
          <p className="ag-muted">Approved items and outlet-specific pricing for your account.</p>
        </div>
        {filtered.length > 0 && (
          <button type="button" className="ag-btn ag-btn-primary" onClick={() => exportSkusCsv(filtered)}>
            <Download size={16} />
            <span>Export CSV</span>
          </button>
        )}
      </div>

      <section className="ag-card">
        <div className="ag-toolbar">
          <div className="ag-search-box">
            <Search size={16} />
            <input
              type="text"
              placeholder="Search SKU code, material name, or RM ID..."
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setPage(1)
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
              {filtered.length} SKU{filtered.length === 1 ? '' : 's'}
            </span>
          </div>
        </div>

        {loading ? (
          <p className="ag-muted">Loading mapped SKUs...</p>
        ) : filtered.length === 0 ? (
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
                {paginatedSkus.map((sku) => (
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
            totalItems={filtered.length}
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
