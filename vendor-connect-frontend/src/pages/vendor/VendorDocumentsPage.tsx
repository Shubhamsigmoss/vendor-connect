import { useEffect, useMemo, useState } from 'react'
import { FileText, Search } from 'lucide-react'
import { Pagination } from '../../components/common/Pagination'
import { apiRequest } from '../../services/api'

interface VendorDocumentApi {
  source: string
  documentId: number
  documentType: string
  fileName: string
  mimeType: string | null
  sizeBytes: number | null
  createdAt: string | null
  purchaseVoucherId: number | null
}

export function VendorDocumentsPage() {
  const [docs, setDocs] = useState<VendorDocumentApi[]>([])
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)

  useEffect(() => {
    apiRequest<VendorDocumentApi[]>('/api/vendor/documents')
      .then(setDocs)
      .catch(() => setDocs([]))
      .finally(() => setLoading(false))
  }, [])

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase()
    return docs.filter((d) => {
      return (
        !q ||
        d.fileName.toLowerCase().includes(q) ||
        d.documentType.toLowerCase().includes(q) ||
        d.source.toLowerCase().includes(q)
      )
    })
  }, [docs, search])

  const paginatedDocs = useMemo(() => {
    const start = (page - 1) * pageSize
    return filtered.slice(start, start + pageSize)
  }, [filtered, page, pageSize])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>Documents</h1>
          <p className="ag-muted">All uploaded business and invoice documents in one place.</p>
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
              placeholder="Search file name or document type..."
            />
          </div>
        </div>

        {loading ? (
          <p className="ag-muted">Loading documents...</p>
        ) : filtered.length === 0 ? (
          <p className="ag-muted">No documents found.</p>
        ) : (
          <>
          <div className="ag-table-wrap">
            <table className="ag-table">
              <thead>
                <tr>
                  <th>Document</th>
                  <th>Source</th>
                  <th>Type</th>
                  <th>Size</th>
                  <th>Uploaded At</th>
                </tr>
              </thead>
              <tbody>
                {paginatedDocs.map((doc) => (
                  <tr key={`${doc.source}-${doc.documentId}`}>
                    <td>
                      <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                        <FileText size={16} color="#173D35" />
                        <strong>{doc.fileName}</strong>
                      </div>
                    </td>
                    <td>{doc.source}</td>
                    <td>{doc.documentType}</td>
                    <td>{doc.sizeBytes ? `${Math.round(doc.sizeBytes / 1024)} KB` : '-'}</td>
                    <td className="ag-muted">{doc.createdAt ? doc.createdAt.slice(0, 16).replace('T', ' ') : '-'}</td>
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
