import { useEffect, useState, type FormEvent } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { Plus, Printer, Trash2, UploadCloud } from 'lucide-react'
import { useAuth } from '../../contexts/AuthContext'
import { usePortalData } from '../../contexts/PortalDataContext'
import { apiRequest, getAccessToken } from '../../services/api'
import { openFormattedInvoicePrint } from '../../utils/invoiceTemplate'

interface VendorOutletDto {
  outletId: number
  outletName: string
  shortCode: string | null
  cityName: string | null
}

interface VendorIndentSkuDto {
  rmId: number
  rmCode: string
  rmName: string
  requiredQty: number
  approvedRate: number | null
  taxPercent: number
  uom?: string
  pendingQty?: number
}

interface VendorIndentDto {
  indentId: number
  outletId: number
  outletName: string
  indentDate: string | null
  remarks: string | null
  items: VendorIndentSkuDto[]
  indentStatus?: string
}

interface InvoiceLineDraft {
  rmId: number
  rmCode: string
  rmName: string
  uom: string
  requiredQty: number
  pendingQty: number
  quantity: number
  approvedRate: number
  unitPrice: number
  taxPercent: number
}

function getLocalTodayIso(): string {
  const now = new Date()
  const y = now.getFullYear()
  const m = String(now.getMonth() + 1).padStart(2, '0')
  const d = String(now.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

export function SubmitInvoicePage() {
  const { user } = useAuth()
  const { notify } = usePortalData()
  const navigate = useNavigate()
  const [searchParams] = useSearchParams()

  const [outlets, setOutlets] = useState<VendorOutletDto[]>([])
  const [indents, setIndents] = useState<VendorIndentDto[]>([])
  const [selectedOutletId, setSelectedOutletId] = useState<string>(searchParams.get('outletId') ?? '')
  const [selectedIndentId, setSelectedIndentId] = useState<string>(searchParams.get('indentId') ?? '')
  const [linkedPoId, setLinkedPoId] = useState<string>(searchParams.get('poId') ?? '')
  const [linkedPoNumber, setLinkedPoNumber] = useState<string>('')
  const [poOutletId, setPoOutletId] = useState<string>('')
  const [poLines, setPoLines] = useState<InvoiceLineDraft[]>([])
  const [voucherNo, setVoucherNo] = useState('')
  const todayIso = getLocalTodayIso()
  const [invoiceDate, setInvoiceDate] = useState(todayIso)
  const [remarks, setRemarks] = useState('')
  const [priceVarianceReason, setPriceVarianceReason] = useState('')
  const [lines, setLines] = useState<InvoiceLineDraft[]>([])
  const [invoiceFile, setInvoiceFile] = useState<File | null>(null)
  const [extracting, setExtracting] = useState(false)
  const [extractedCheck, setExtractedCheck] = useState<{
    invoiceNumber: string | null
    grandTotal: number | null
    invoiceDate: string | null
  } | null>(null)
  const [submitting, setSubmitting] = useState(false)

  async function handleInvoiceFileChange(file: File | null) {
    setInvoiceFile(file)
    setExtractedCheck(null)
    if (!file) return

    const ext = file.name.split('.').pop()?.toLowerCase() ?? ''
    if (!['pdf', 'png', 'jpg', 'jpeg', 'bmp', 'tif', 'tiff'].includes(ext)) {
      return
    }

    setExtracting(true)
    try {
      const formData = new FormData()
      formData.append('file', file)
      const token = getAccessToken()
      const res = await fetch('/api/vendor/invoices/extract', {
        method: 'POST',
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
        body: formData,
        credentials: 'include',
      })
      if (!res.ok) {
        const errData = (await res.json().catch(() => null)) as { message?: string } | null
        throw new Error(errData?.message ?? 'Extraction failed.')
      }

      const extracted = (await res.json()) as {
        invoiceNumber: string | null
        invoiceDate: string | null
        poNumber: string | null
        matchedPoId: number | null
        matchedOutletId: number | null
        grandTotal: number | null
        remarks: string | null
        items?: {
          rmId: number
          rmCode: string
          rmName: string
          quantity: number
          unitPrice: number
          approvedRate: number
          taxPercent: number
        }[]
      }

      const effectiveVoucherNo = voucherNo.trim() || extracted.invoiceNumber || ''
      if (!voucherNo.trim() && extracted.invoiceNumber) {
        setVoucherNo(extracted.invoiceNumber)
      }
      if (extracted.remarks && !remarks) setRemarks(extracted.remarks)

      const extractedItems = extracted.items ?? []
      let effectiveLines = lines
      let poMatchedAndFilled = false

      if (extracted.matchedPoId && !linkedPoId) {
        interface PoPrefill {
          poId: number
          poNumber: string
          outletId: number | null
          items: { rmId: number; rmName: string; quantity: number; rate: number; taxPercent: number }[]
        }
        const pos = await apiRequest<PoPrefill[]>('/api/vendor/pos')
        const found = pos.find((p) => p.poId === extracted.matchedPoId)
        if (found) {
          poMatchedAndFilled = true
          setLinkedPoId(String(found.poId))
          setLinkedPoNumber(found.poNumber)
          if (found.outletId) setSelectedOutletId(String(found.outletId))
          if (lines.length === 0 && found.items.length > 0) {
            const byRmId = new Map(extractedItems.map((x) => [x.rmId, x]))
            effectiveLines = found.items.map((it) => {
              const extIt = byRmId.get(it.rmId)
              return {
                rmId: it.rmId,
                rmCode: extIt?.rmCode ?? `RM-${it.rmId}`,
                rmName: it.rmName,
                uom: 'Unit',
                requiredQty: it.quantity,
                pendingQty: it.quantity,
                quantity: extIt ? extIt.quantity : it.quantity,
                approvedRate: it.rate,
                unitPrice: extIt ? extIt.unitPrice : it.rate,
                taxPercent: extIt ? extIt.taxPercent : it.taxPercent,
              }
            })
            setLines(effectiveLines)
          }
        }
      }

      if (!poMatchedAndFilled) {
        if (extracted.matchedOutletId && !selectedIndentId && lines.length === 0) {
          setSelectedOutletId(String(extracted.matchedOutletId))
        }
        if (extractedItems.length > 0 && !selectedIndentId && lines.length === 0) {
          effectiveLines = extractedItems.map((it) => ({
            rmId: it.rmId,
            rmCode: it.rmCode,
            rmName: it.rmName,
            uom: 'Unit',
            requiredQty: it.quantity,
            pendingQty: it.quantity,
            quantity: it.quantity,
            approvedRate: it.approvedRate,
            unitPrice: it.unitPrice,
            taxPercent: it.taxPercent,
          }))
          setLines(effectiveLines)
        }
      }

      setExtractedCheck({
        invoiceNumber: extracted.invoiceNumber,
        grandTotal: extracted.grandTotal,
        invoiceDate: extracted.invoiceDate,
      })

      const effectiveTotal = effectiveLines.reduce((s, l) => {
        const base = l.quantity * l.unitPrice
        return s + base + (base * l.taxPercent) / 100
      }, 0)

      const immediateMismatches: string[] = []
      if (
        extracted.invoiceNumber &&
        effectiveVoucherNo &&
        extracted.invoiceNumber.trim().toUpperCase() !== effectiveVoucherNo.trim().toUpperCase()
      ) {
        immediateMismatches.push(`Invoice # (${effectiveVoucherNo} vs file ${extracted.invoiceNumber})`)
      }
      if (
        extracted.grandTotal !== null &&
        effectiveLines.length > 0 &&
        Math.abs(effectiveTotal - extracted.grandTotal) > 1.0
      ) {
        immediateMismatches.push(`Total (₹${effectiveTotal.toFixed(2)} vs file ₹${extracted.grandTotal.toFixed(2)})`)
      }

      if (immediateMismatches.length > 0) {
        notify(`Mismatch with uploaded file: ${immediateMismatches.join(', ')}.`, 'error')
      } else {
        notify(
          extractedItems.length > 0
            ? `Uploaded invoice matched & ${extractedItems.length} item(s) loaded.`
            : 'Uploaded invoice matched entered details.',
          'success',
        )
      }
    } catch (err: unknown) {
      notify(err instanceof Error ? err.message : 'Could not extract details from file.', 'info')
    } finally {
      setExtracting(false)
    }
  }

  useEffect(() => {
    const poParam = searchParams.get('poId')
    if (!poParam) return

    interface PoPrefill {
      poId: number
      poNumber: string
      outletId: number | null
      items: { rmId: number; rmName: string; quantity: number; rate: number; taxPercent: number }[]
    }

    apiRequest<{ items: PoPrefill[] }>('/api/vendor/pos?page=1&pageSize=100')
      .then((res) => {
        const found = res.items.find((p) => String(p.poId) === poParam)
        if (!found) return
        setLinkedPoId(String(found.poId))
        setLinkedPoNumber(found.poNumber)
        if (found.outletId) {
          const poOutStr = String(found.outletId)
          setPoOutletId(poOutStr)
          setSelectedOutletId(poOutStr)
        }
        if (found.items.length > 0) {
          const mappedPoLines: InvoiceLineDraft[] = found.items.map((it) => ({
            rmId: it.rmId,
            rmCode: `RM-${it.rmId}`,
            rmName: it.rmName,
            uom: 'Unit',
            requiredQty: it.quantity,
            pendingQty: it.quantity,
            quantity: it.quantity,
            approvedRate: it.rate,
            unitPrice: it.rate,
            taxPercent: it.taxPercent,
          }))
          setPoLines(mappedPoLines)
          setLines(mappedPoLines)
        }
      })
      .catch(() => {
        // Ignore if PO lookup fails
      })
  }, [searchParams])

  useEffect(() => {
    apiRequest<VendorOutletDto[]>('/api/vendor/outlets')
      .then((list) => {
        setOutlets(list)
        if (!selectedOutletId && list.length > 0) {
          setSelectedOutletId(String(list[0].outletId))
        }
      })
      .catch(() => setOutlets([]))
  }, [selectedOutletId])

  useEffect(() => {
    if (!selectedOutletId) {
      setIndents([])
      return
    }
    apiRequest<{ items: VendorIndentDto[] }>(`/api/vendor/indents?outletId=${selectedOutletId}&page=1&pageSize=100`)
      .then((res) => {
        const list = res.items
        setIndents(list)
        if (selectedIndentId) {
          const found = list.find((i) => String(i.indentId) === selectedIndentId)
          if (found && lines.length === 0) {
            setLines(
              found.items.map((sku) => ({
                rmId: sku.rmId,
                rmCode: sku.rmCode,
                rmName: sku.rmName,
                uom: sku.uom ?? 'Unit',
                requiredQty: sku.requiredQty,
                pendingQty: sku.pendingQty ?? sku.requiredQty,
                quantity: sku.pendingQty ?? sku.requiredQty,
                approvedRate: sku.approvedRate ?? 0,
                unitPrice: sku.approvedRate ?? 0,
                taxPercent: sku.taxPercent,
              })),
            )
          }
        }
      })
      .catch(() => setIndents([]))
  }, [lines.length, selectedIndentId, selectedOutletId])

  const activeIndent = indents.find((i) => String(i.indentId) === selectedIndentId)

  function handleIndentChange(indentIdStr: string) {
    setSelectedIndentId(indentIdStr)
    const found = indents.find((i) => String(i.indentId) === indentIdStr)
    if (!found) {
      if (linkedPoId && poLines.length > 0 && (!poOutletId || selectedOutletId === poOutletId)) {
        setLines(poLines)
      } else {
        setLines([])
      }
      return
    }
    setLines(
      found.items.map((sku) => ({
        rmId: sku.rmId,
        rmCode: sku.rmCode,
        rmName: sku.rmName,
        uom: sku.uom ?? 'Unit',
        requiredQty: sku.requiredQty,
        pendingQty: sku.pendingQty ?? sku.requiredQty,
        quantity: sku.pendingQty ?? sku.requiredQty,
        approvedRate: sku.approvedRate ?? 0,
        unitPrice: sku.approvedRate ?? 0,
        taxPercent: sku.taxPercent,
      })),
    )
  }

  function addRemainingSku() {
    if (!activeIndent) return
    const used = new Set(lines.map((l) => l.rmId))
    const next = activeIndent.items.find((i) => !used.has(i.rmId))
    if (!next) {
      notify('All SKUs from this indent are already added.', 'info')
      return
    }
    setLines((prev) => [
      ...prev,
      {
        rmId: next.rmId,
        rmCode: next.rmCode,
        rmName: next.rmName,
        uom: next.uom ?? 'Unit',
        requiredQty: next.requiredQty,
        pendingQty: next.pendingQty ?? next.requiredQty,
        quantity: next.pendingQty ?? next.requiredQty,
        approvedRate: next.approvedRate ?? 0,
        unitPrice: next.approvedRate ?? 0,
        taxPercent: next.taxPercent,
      },
    ])
  }

  const subtotal = lines.reduce((s, l) => s + l.quantity * l.unitPrice, 0)
  const totalTax = lines.reduce((s, l) => s + (l.quantity * l.unitPrice * l.taxPercent) / 100, 0)
  const grandTotal = subtotal + totalTax
  const approvedGrandTotal = lines.reduce((s, l) => {
    const base = l.quantity * l.approvedRate
    return s + base + (base * l.taxPercent) / 100
  }, 0)
  const priceVariance = grandTotal - approvedGrandTotal
  const hasPriceIncrease = lines.some((l) => l.unitPrice - l.approvedRate > 0.001)
  const variancePercent = approvedGrandTotal > 0 ? (priceVariance / approvedGrandTotal) * 100 : 0

  const invoiceMismatchReasons: string[] = []
  if (invoiceFile && extractedCheck) {
    if (
      extractedCheck.invoiceNumber &&
      voucherNo.trim() &&
      extractedCheck.invoiceNumber.trim().toUpperCase() !== voucherNo.trim().toUpperCase()
    ) {
      invoiceMismatchReasons.push(
        `Invoice Number mismatch: entered "${voucherNo.trim()}" vs uploaded file "${extractedCheck.invoiceNumber.trim()}"`,
      )
    }
    if (
      extractedCheck.grandTotal !== null &&
      lines.length > 0 &&
      Math.abs(grandTotal - extractedCheck.grandTotal) > 1.0
    ) {
      invoiceMismatchReasons.push(
        `Grand Total mismatch: form ₹${grandTotal.toFixed(2)} vs uploaded file ₹${extractedCheck.grandTotal.toFixed(2)}`,
      )
    }
  }

  const hasExtractedVerification =
    extractedCheck !== null &&
    (extractedCheck.invoiceNumber !== null || extractedCheck.grandTotal !== null)

  const canSubmitInvoice =
    !invoiceFile ||
    (!extracting && hasExtractedVerification && invoiceMismatchReasons.length === 0)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    if (!selectedOutletId || !voucherNo.trim() || lines.length === 0) {
      notify('Select an outlet, enter invoice number (or upload an invoice image), and include at least one item.', 'error')
      return
    }
    if (!canSubmitInvoice) {
      notify(
        invoiceMismatchReasons.length > 0
          ? `Cannot submit: ${invoiceMismatchReasons.join(' | ')}`
          : 'Please upload a valid invoice file that matches the entered details before submitting.',
        'error',
      )
      return
    }
    if (activeIndent) {
      const overLine = lines.find((l) => l.quantity > l.pendingQty)
      if (overLine) {
        notify(
          `Entered quantity (${overLine.quantity}) for ${overLine.rmName} exceeds pending indent quantity (${overLine.pendingQty}).`,
          'error',
        )
        return
      }
    }
    if (hasPriceIncrease && !priceVarianceReason.trim()) {
      notify('Please select a reason for the price increase.', 'error')
      return
    }

    if (invoiceDate !== todayIso) {
      setInvoiceDate(todayIso)
      notify('Invoice date must be today’s date.', 'error')
      return
    }
    setSubmitting(true)
    try {
      const created = await apiRequest<{ purchaseVoucherId: number }>('/api/vendor/invoices', {
        method: 'POST',
        body: JSON.stringify({
          voucherNo: voucherNo.trim(),
          invoiceDate,
          deliveryDate: invoiceDate,
          outletId: Number(selectedOutletId),
          poId: linkedPoId ? Number(linkedPoId) : selectedIndentId ? Number(selectedIndentId) : null,
          remarks: remarks.trim() || null,
          priceVarianceReason: hasPriceIncrease ? priceVarianceReason.trim() : null,
          items: lines.map((l) => ({
            rmId: l.rmId,
            quantity: l.quantity,
            unitPrice: l.unitPrice,
            taxPercent: l.taxPercent,
          })),
        }),
      })

      if (invoiceFile && created.purchaseVoucherId) {
        const formData = new FormData()
        formData.append('file', invoiceFile)
        const token = getAccessToken()
        await fetch(`/api/vendor/invoices/${created.purchaseVoucherId}/document`, {
          method: 'POST',
          headers: token ? { Authorization: `Bearer ${token}` } : undefined,
          body: formData,
          credentials: 'include',
        })
      }

      notify('Invoice submitted successfully.', 'success')
      navigate('/vendor/invoices')
    } catch (err: unknown) {
      notify(err instanceof Error ? err.message : 'Failed to submit invoice.', 'error')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>{linkedPoNumber ? `Submit Supply for ${linkedPoNumber}` : 'Submit New Invoice'}</h1>
          <p className="ag-muted">Enter invoice details against an authorised outlet, PO, or purchase indent.</p>
        </div>
      </div>

      <form
        className="ag-form"
        onSubmit={handleSubmit}
        onKeyDown={(e) => {
          if (e.key === 'Enter' && (e.target as HTMLElement).tagName === 'INPUT') {
            e.preventDefault()
          }
        }}
      >
        <section className="ag-card">
          <div className="ag-card-header">
            <h2>1. Invoice &amp; Outlet Details</h2>
          </div>
          <div className="ag-grid-3">
            <div className="ag-field">
              <label>Vendor Name</label>
              <input readOnly value={user?.vendorName ?? user?.fullName ?? ''} />
            </div>
            <div className="ag-field">
              <label>Authorised Outlet *</label>
              <select
                value={selectedOutletId}
                onChange={(e) => {
                  const nextOutletId = e.target.value
                  setSelectedOutletId(nextOutletId)
                  setSelectedIndentId('')
                  if (linkedPoId && poLines.length > 0 && (!poOutletId || nextOutletId === poOutletId)) {
                    setLines(poLines)
                  } else {
                    setLines([])
                  }
                }}
                required
              >
                <option value="">-- Select Authorised Outlet --</option>
                {outlets.map((o) => (
                  <option key={o.outletId} value={String(o.outletId)}>
                    {o.outletName} {o.cityName ? `(${o.cityName})` : ''}
                  </option>
                ))}
              </select>
            </div>
            <div className="ag-field">
              <label>Agave Indent</label>
              <select
                value={selectedIndentId}
                onChange={(e) => handleIndentChange(e.target.value)}
              >
                <option value="">-- Select Indent --</option>
                {indents
                  .filter((ind) => ind.indentStatus !== 'Completed')
                  .map((ind) => (
                    <option key={ind.indentId} value={String(ind.indentId)}>
                      Indent #{ind.indentId}
                      {ind.indentDate ? ` (${ind.indentDate.slice(0, 10)})` : ''}
                      {ind.indentStatus && ind.indentStatus !== 'Open' ? ` — ${ind.indentStatus}` : ''}
                    </option>
                  ))}
              </select>
            </div>
            <div className="ag-field">
              <label>Invoice / Voucher Number *</label>
              <input
                type="text"
                value={voucherNo}
                onChange={(e) => setVoucherNo(e.target.value)}
                placeholder="Enter invoice number or upload invoice image"
                required
              />
            </div>
            <div className="ag-field">
              <label>Invoice Date *</label>
              <input
                type="date"
                value={todayIso}
                min={todayIso}
                max={todayIso}
                readOnly
                onChange={() => setInvoiceDate(todayIso)}
                title="Invoice date is locked to today's date"
                style={{ backgroundColor: '#f8fafc', cursor: 'not-allowed' }}
                required
              />
            </div>
            <div className="ag-field">
              <label>Remarks</label>
              <input
                type="text"
                value={remarks}
                onChange={(e) => setRemarks(e.target.value)}
                placeholder="Optional remarks"
              />
            </div>
          </div>
        </section>

        <section className="ag-card">
          <div className="ag-card-header">
            <h2>2. Invoice Items</h2>
            <button
              type="button"
              className="ag-btn ag-btn-ghost ag-btn-sm"
              onClick={addRemainingSku}
              disabled={!activeIndent}
            >
              <Plus size={15} />
              <span>Add Indent SKU</span>
            </button>
          </div>

          {activeIndent && (
            <div
              style={{
                marginBottom: '0.85rem',
                padding: '0.65rem 0.9rem',
                borderRadius: 8,
                background: activeIndent.indentStatus === 'Completed' ? '#fffbeb' : '#f8fafc',
                border: `1px solid ${activeIndent.indentStatus === 'Completed' ? '#fde68a' : 'var(--ag-border)'}`,
                display: 'flex',
                gap: '1.25rem',
                flexWrap: 'wrap',
                alignItems: 'center',
                fontSize: '0.86rem',
              }}
            >
              <span><strong>Indent #:</strong> {activeIndent.indentId}</span>
              <span><strong>Outlet:</strong> {activeIndent.outletName}</span>
              <span><strong>Indent Date:</strong> {activeIndent.indentDate ? activeIndent.indentDate.slice(0, 10) : '—'}</span>
              <span><strong>Indent Status:</strong> {activeIndent.indentStatus ?? 'Open'}</span>
              {activeIndent.indentStatus === 'Completed' && (
                <span style={{ color: '#92400e', fontWeight: 600 }}>
                  All indented quantity is already supplied (Pending Qty: 0).
                </span>
              )}
            </div>
          )}

          {lines.length === 0 ? (
            <p className="ag-muted">Select an authorised outlet and indent above to load SKU line items.</p>
          ) : (
            <div className="ag-table-wrap">
              <table className="ag-table" style={{ fontSize: '0.85rem' }}>
                <thead>
                  <tr>
                    <th style={{ whiteSpace: 'nowrap' }}>SKU Code</th>
                    <th style={{ minWidth: 165 }}>SKU Name</th>
                    <th style={{ whiteSpace: 'nowrap' }}>UOM</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Indent Qty</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Pending Qty</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Supplied Qty</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Approved Rate</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Supplied Rate (₹)</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Tax %</th>
                    <th style={{ whiteSpace: 'nowrap' }}>Total</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  {lines.map((l) => {
                    const taxable = l.quantity * l.unitPrice
                    const total = taxable + (taxable * l.taxPercent) / 100
                    const priceDiff = l.unitPrice - l.approvedRate
                    const hasIncrease = priceDiff > 0.001
                    return (
                      <tr key={l.rmId}>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.rmCode}</td>
                        <td style={{ minWidth: 165 }}>
                          <strong>{l.rmName}</strong>
                        </td>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.uom}</td>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.requiredQty}</td>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.pendingQty}</td>
                        <td style={{ width: 88 }}>
                          <input
                            type="number"
                            min={0.01}
                            step="any"
                            value={l.quantity}
                            onChange={(e) => {
                              const qty = Number(e.target.value)
                              setLines((prev) =>
                                prev.map((x) => (x.rmId === l.rmId ? { ...x, quantity: qty } : x)),
                              )
                            }}
                            style={{ width: 72, padding: '0.35rem 0.45rem', borderRadius: 6, border: '1px solid var(--ag-border)' }}
                          />
                        </td>
                        <td style={{ whiteSpace: 'nowrap' }}>₹ {l.approvedRate}</td>
                        <td style={{ width: 120 }}>
                          <div style={{ display: 'flex', alignItems: 'center', gap: '0.35rem' }}>
                            <input
                              type="number"
                              min={0}
                              step="any"
                              value={l.unitPrice}
                              onChange={(e) => {
                                const rate = Number(e.target.value)
                                setLines((prev) =>
                                  prev.map((x) => (x.rmId === l.rmId ? { ...x, unitPrice: rate } : x)),
                                )
                              }}
                              style={{ width: 72, padding: '0.35rem 0.45rem', borderRadius: 6, border: '1px solid var(--ag-border)' }}
                            />
                            {hasIncrease && (
                              <span
                                className="ag-badge"
                                style={{ background: '#fef3c7', color: '#92400e', borderColor: '#fde68a', whiteSpace: 'nowrap' }}
                                title={`Increased from ₹${l.approvedRate}`}
                              >
                                +₹{priceDiff.toFixed(2)}
                              </span>
                            )}
                          </div>
                        </td>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.taxPercent}%</td>
                        <td style={{ whiteSpace: 'nowrap' }}>
                          <strong>₹ {total.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                        </td>
                        <td>
                          <button
                            type="button"
                            className="ag-btn ag-btn-ghost ag-btn-sm"
                            onClick={() => setLines((prev) => prev.filter((x) => x.rmId !== l.rmId))}
                          >
                            <Trash2 size={14} />
                          </button>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {hasPriceIncrease && (
          <section
            className="ag-card"
            style={{ background: '#fffbeb', borderColor: '#fde68a' }}
          >
            <div className="ag-card-header">
              <h2 style={{ color: '#92400e' }}>Price Increase Summary &amp; Justification</h2>
            </div>
            <div className="ag-grid-2">
              <div style={{ fontSize: '0.88rem', color: '#78350f', display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                <div>
                  Approved PO Total: <strong>₹ {approvedGrandTotal.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                </div>
                <div>
                  Billed Total: <strong>₹ {grandTotal.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</strong>
                </div>
                <div>
                  Price Variance:{' '}
                  <strong>
                    +₹ {priceVariance.toLocaleString('en-IN', { minimumFractionDigits: 2 })} ({variancePercent.toFixed(1)}%)
                  </strong>
                </div>
              </div>
              <div className="ag-field">
                <label htmlFor="priceVarianceReason">Reason for Price Increase *</label>
                <select
                  id="priceVarianceReason"
                  value={priceVarianceReason}
                  onChange={(e) => setPriceVarianceReason(e.target.value)}
                  required
                >
                  <option value="">-- Select Reason --</option>
                  <option value="Market Rate Hike">Market Rate Hike</option>
                  <option value="Raw Material Cost Increase">Raw Material Cost Increase</option>
                  <option value="Transport / Logistics Cost Hike">Transport / Logistics Cost Hike</option>
                  <option value="Seasonal Price Change">Seasonal Price Change</option>
                  <option value="Other">Other (specified in Remarks)</option>
                </select>
              </div>
            </div>
          </section>
        )}

        <section className="ag-card">
          <div className="ag-card-header">
            <h2>3. Invoice Copy Upload (PDF / Image)</h2>
          </div>
          <label className="ag-dropzone" style={{ display: 'block' }}>
            <UploadCloud size={26} color="#286454" />
            <div style={{ marginTop: '0.4rem', fontWeight: 600 }}>
              {extracting
                ? 'Extracting invoice details from file...'
                : invoiceFile
                  ? `Selected: ${invoiceFile.name}`
                  : 'Click to attach Invoice PDF / Image (auto-fills invoice details)'}
            </div>
            <div className="ag-muted">PDF, PNG, or JPG up to 10 MB</div>
            <input
              type="file"
              accept=".pdf,.png,.jpg,.jpeg"
              hidden
              onChange={(e) => void handleInvoiceFileChange(e.target.files?.[0] ?? null)}
            />
          </label>

          {invoiceFile && extractedCheck && (
            <div
              style={{
                marginTop: '0.75rem',
                padding: '0.75rem 1rem',
                borderRadius: 8,
                fontSize: '0.88rem',
                background:
                  !hasExtractedVerification || invoiceMismatchReasons.length > 0 ? '#fef2f2' : '#ecfdf5',
                color:
                  !hasExtractedVerification || invoiceMismatchReasons.length > 0 ? '#991b1b' : '#065f46',
                border: `1px solid ${
                  !hasExtractedVerification || invoiceMismatchReasons.length > 0 ? '#fecaca' : '#a7f3d0'
                }`,
              }}
            >
              {!hasExtractedVerification ? (
                <div>
                  <strong>Verification Failed:</strong> Could not extract Invoice Number or Grand Total from this file. Please upload a clearer invoice PDF/image.
                </div>
              ) : invoiceMismatchReasons.length > 0 ? (
                <div>
                  <strong>Invoice File Mismatch (Submit locked until matched):</strong>
                  <ul style={{ margin: '0.35rem 0 0 1.2rem' }}>
                    {invoiceMismatchReasons.map((reason) => (
                      <li key={reason}>{reason}</li>
                    ))}
                  </ul>
                </div>
              ) : (
                <div>
                  <strong>Invoice File Matched:</strong> Entered details match the uploaded invoice
                  {extractedCheck.invoiceNumber ? ` (#${extractedCheck.invoiceNumber})` : ''}
                  {extractedCheck.grandTotal !== null ? ` • Total ₹${extractedCheck.grandTotal.toFixed(2)}` : ''}.
                </div>
              )}
            </div>
          )}
        </section>

        <section className="ag-card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '1rem' }}>
            <div>
              <div className="ag-muted">Subtotal: ₹ {subtotal.toLocaleString('en-IN', { minimumFractionDigits: 2 })} • Tax: ₹ {totalTax.toLocaleString('en-IN', { minimumFractionDigits: 2 })}</div>
              <strong style={{ fontSize: '1.2rem', color: 'var(--ag-primary)' }}>
                Grand Total: ₹ {grandTotal.toLocaleString('en-IN', { minimumFractionDigits: 2 })}
              </strong>
            </div>

            <div style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
              <button
                type="button"
                className="ag-btn ag-btn-primary"
                disabled={lines.length === 0}
                onClick={() => {
                  const outletObj = outlets.find((o) => String(o.outletId) === selectedOutletId)
                  const effectiveVoucherNo = voucherNo.trim()
                  if (!effectiveVoucherNo) {
                    notify('Please enter Invoice / Voucher Number first (or upload an invoice image).', 'error')
                    return
                  }
                  const combinedRemarks = hasPriceIncrease && priceVarianceReason
                    ? `${remarks ? `${remarks} ` : ''}[Price Increase Reason: ${priceVarianceReason}]`
                    : remarks
                  const opened = openFormattedInvoicePrint({
                    voucherNo: effectiveVoucherNo,
                    invoiceDate,
                    poNumber: linkedPoNumber || (selectedIndentId ? `Indent #${selectedIndentId}` : null),
                    vendorName: user?.vendorName ?? user?.fullName ?? 'Vendor',
                    vendorId: user?.vendorId,
                    outletName: outletObj ? outletObj.outletName : 'Selected Outlet',
                    status: 'Generated Draft',
                    remarks: combinedRemarks || null,
                    items: lines.map((l) => {
                      const taxable = l.quantity * l.unitPrice
                      const tax = (taxable * l.taxPercent) / 100
                      return {
                        rmCode: l.rmCode,
                        rmName: l.rmName,
                        quantity: l.quantity,
                        unitPrice: l.unitPrice,
                        taxable,
                        tax,
                        total: taxable + tax,
                      }
                    }),
                  })
                  if (!opened) {
                    notify('Please allow popups to preview/print the formatted invoice.', 'info')
                  }
                }}
              >
                <Printer size={16} />
                <span>Generate Invoice</span>
              </button>
              {canSubmitInvoice ? (
                <button type="submit" className="ag-btn ag-btn-gold" disabled={submitting}>
                  {submitting ? 'Submitting...' : 'Submit Invoice'}
                </button>
              ) : (
                <span className="ag-muted" style={{ alignSelf: 'center', fontSize: '0.85rem' }}>
                  {extracting
                    ? 'Verifying invoice file...'
                    : 'Uploaded invoice must match details to show Submit'}
                </span>
              )}
              <button type="button" className="ag-btn ag-btn-ghost" onClick={() => navigate('/vendor/invoices')}>
                Cancel
              </button>
            </div>
          </div>
          <div className="ag-muted" style={{ marginTop: '0.65rem', fontSize: '0.82rem' }}>
            Note: A successful submission means the invoice has been received by the platform, not that the goods or payment have been approved.
          </div>
        </section>
      </form>
    </>
  )
}
