import { createContext, useCallback, useContext, useState, type ReactNode } from 'react'
import type {
  GrnRecord,
  IndentRecord,
  InvoiceRecord,
  InvoiceStatus,
  PaymentRecord,
} from '../types/portal'

export interface ToastMessage {
  id: string
  type: 'success' | 'error' | 'info'
  text: string
}

export interface OutletOption {
  id: string
  name: string
  city?: string
}

interface PortalDataContextValue {
  invoices: InvoiceRecord[]
  indents: IndentRecord[]
  outlets: OutletOption[]
  grns: GrnRecord[]
  payments: PaymentRecord[]
  toasts: ToastMessage[]
  notify: (text: string, type?: ToastMessage['type']) => void
  dismissToast: (id: string) => void
  addInvoice: (invoice: InvoiceRecord) => void
  updateInvoiceStatus: (
    invoiceId: string,
    newStatus: InvoiceStatus,
    actor: string,
    stepName: string,
    remarks?: string,
  ) => void
  verifyGrn: (
    grnId: string,
    receivedQty: number,
    acceptedQty: number,
    rejectedQty: number,
    remarks: string,
    actor: string,
  ) => void
  recordPayment: (
    invoiceNumber: string,
    amount: number,
    paymentDate: string,
    paymentMode: 'NEFT' | 'RTGS' | 'IMPS' | 'UPI',
    transactionReference: string,
    remarks: string,
    actor: string,
  ) => void
}

const PortalDataContext = createContext<PortalDataContextValue | null>(null)

export function PortalDataProvider({ children }: { children: ReactNode }) {
  const [invoices, setInvoices] = useState<InvoiceRecord[]>([])
  const [indents] = useState<IndentRecord[]>([])
  const [outlets] = useState<OutletOption[]>([])
  const [grns, setGrns] = useState<GrnRecord[]>([])
  const [payments, setPayments] = useState<PaymentRecord[]>([])
  const [toasts, setToasts] = useState<ToastMessage[]>([])

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((t) => t.id !== id))
  }, [])

  const notify = useCallback(
    (text: string, type: ToastMessage['type'] = 'success') => {
      const id = `toast-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`
      setToasts((prev) => [...prev, { id, type, text }])
      window.setTimeout(() => {
        dismissToast(id)
      }, 4000)
    },
    [dismissToast],
  )

  const addInvoice = useCallback((invoice: InvoiceRecord) => {
    setInvoices((prev) => [invoice, ...prev])
  }, [])

  const updateInvoiceStatus = useCallback(
    (
      invoiceId: string,
      newStatus: InvoiceStatus,
      actor: string,
      stepName: string,
      remarks?: string,
    ) => {
      setInvoices((prev) =>
        prev.map((inv) => {
          if (inv.id !== invoiceId) return inv
          const timelineStatus =
            newStatus === 'Rejected'
              ? 'rejected'
              : newStatus === 'On Hold' || newStatus === 'Returned to Vendor'
                ? 'hold'
                : 'completed'

          const updatedTimeline = inv.timeline.map((t) =>
            t.step === stepName
              ? {
                  ...t,
                  status: timelineStatus as 'completed' | 'rejected' | 'hold',
                  actor,
                  timestamp: new Date().toISOString().replace('T', ' ').slice(0, 16),
                  remarks,
                }
              : t,
          )

          return {
            ...inv,
            status: newStatus,
            holdOrRejectReason:
              newStatus === 'On Hold' || newStatus === 'Rejected' || newStatus === 'Returned to Vendor'
                ? remarks
                : inv.holdOrRejectReason,
            timeline: updatedTimeline,
          }
        }),
      )
    },
    [],
  )

  const verifyGrn = useCallback(
    (
      grnId: string,
      receivedQty: number,
      acceptedQty: number,
      rejectedQty: number,
      remarks: string,
      actor: string,
    ) => {
      let targetInvoiceNo = ''
      const verificationStatus = rejectedQty > 0 ? 'Discrepancy' : 'Verified'
      setGrns((prev) =>
        prev.map((g) => {
          if (g.id !== grnId) return g
          targetInvoiceNo = g.invoiceNumber
          return {
            ...g,
            receivedQty,
            acceptedQty,
            rejectedQty,
            verificationStatus,
            verifiedDate: new Date().toISOString().slice(0, 10),
            remarks,
          }
        }),
      )

      if (targetInvoiceNo) {
        const inv = invoices.find((i) => i.invoiceNumber === targetInvoiceNo)
        if (inv) {
          updateInvoiceStatus(inv.id, 'Accounts Pending', actor, 'GRN Verification', remarks || 'GRN verified')
        }
      }
    },
    [invoices, updateInvoiceStatus],
  )

  const recordPayment = useCallback(
    (
      invoiceNumber: string,
      amount: number,
      paymentDate: string,
      paymentMode: 'NEFT' | 'RTGS' | 'IMPS' | 'UPI',
      transactionReference: string,
      remarks: string,
      actor: string,
    ) => {
      setPayments((prev) =>
        prev.map((p) => {
          if (p.invoiceNumber !== invoiceNumber) return p
          const newPaid = Math.min(p.approvedAmount, p.paidAmount + amount)
          const outstanding = Math.max(0, p.approvedAmount - newPaid)
          const paymentStatus = outstanding === 0 ? 'Paid' : newPaid > 0 ? 'Partially Paid' : 'Pending'
          return {
            ...p,
            paidAmount: newPaid,
            outstandingAmount: outstanding,
            paymentDate,
            paymentMode,
            transactionReference,
            paymentStatus,
            remarks,
          }
        }),
      )

      setInvoices((prev) =>
        prev.map((inv) => {
          if (inv.invoiceNumber !== invoiceNumber) return inv
          const newPaid = Math.min(inv.grandTotal, inv.paidAmount + amount)
          const newStatus: InvoiceStatus = newPaid >= inv.grandTotal ? 'Paid' : 'Partially Paid'
          return {
            ...inv,
            paidAmount: newPaid,
            status: newStatus,
            timeline: inv.timeline.map((t) =>
              t.step === 'Payment'
                ? {
                    ...t,
                    status: newStatus === 'Paid' ? 'completed' : 'current',
                    actor,
                    timestamp: paymentDate,
                    remarks: `${paymentMode} ${transactionReference}: ₹${amount.toLocaleString('en-IN')}`,
                  }
                : t,
            ),
          }
        }),
      )
    },
    [],
  )

  return (
    <PortalDataContext.Provider
      value={{
        invoices,
        indents,
        outlets,
        grns,
        payments,
        toasts,
        notify,
        dismissToast,
        addInvoice,
        updateInvoiceStatus,
        verifyGrn,
        recordPayment,
      }}
    >
      {children}
    </PortalDataContext.Provider>
  )
}

export function usePortalData(): PortalDataContextValue {
  const ctx = useContext(PortalDataContext)
  if (!ctx) throw new Error('usePortalData must be used inside PortalDataProvider')
  return ctx
}
