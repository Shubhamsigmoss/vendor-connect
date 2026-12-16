import type { InvoiceStatus } from '../../types/portal'

const STATUS_STYLE_MAP: Record<string, { bg: string; color: string; border: string }> = {
  Draft: { bg: '#F1F5F9', color: '#475569', border: '#CBD5E1' },
  Submitted: { bg: '#EFF6FF', color: '#1D4ED8', border: '#BFDBFE' },
  'Procurement Pending': { bg: '#FEF3C7', color: '#92400E', border: '#FDE68A' },
  'Procurement Approved': { bg: '#ECFDF5', color: '#065F46', border: '#A7F3D0' },
  'GRN Pending': { bg: '#FEF3C7', color: '#92400E', border: '#FDE68A' },
  'GRN Verified': { bg: '#ECFDF5', color: '#065F46', border: '#A7F3D0' },
  'Accounts Pending': { bg: '#FEF3C7', color: '#92400E', border: '#FDE68A' },
  'Accounts Approved': { bg: '#ECFDF5', color: '#065F46', border: '#A7F3D0' },
  'Payment Pending': { bg: '#FFF7ED', color: '#9A3412', border: '#FED7AA' },
  'Partially Paid': { bg: '#E0F2FE', color: '#075985', border: '#BAE6FD' },
  Paid: { bg: '#DCFCE7', color: '#166534', border: '#86EFAC' },
  'On Hold': { bg: '#FEF9C3', color: '#854D0E', border: '#FDE047' },
  Rejected: { bg: '#FEE2E2', color: '#991B1B', border: '#FECACA' },
  'Returned to Vendor': { bg: '#FFEDD5', color: '#9A3412', border: '#FDBA74' },
  Open: { bg: '#ECFDF5', color: '#065F46', border: '#A7F3D0' },
  'Partially Fulfilled': { bg: '#E0F2FE', color: '#075985', border: '#BAE6FD' },
  Closed: { bg: '#F1F5F9', color: '#475569', border: '#CBD5E1' },
  Verified: { bg: '#DCFCE7', color: '#166534', border: '#86EFAC' },
  Pending: { bg: '#FEF3C7', color: '#92400E', border: '#FDE68A' },
  Discrepancy: { bg: '#FEE2E2', color: '#991B1B', border: '#FECACA' },
  Active: { bg: '#DCFCE7', color: '#166534', border: '#86EFAC' },
  Inactive: { bg: '#FEE2E2', color: '#991B1B', border: '#FECACA' },
}

export function StatusBadge({ status }: { status: InvoiceStatus | string }) {
  const style = STATUS_STYLE_MAP[status] ?? {
    bg: '#F1F5F9',
    color: '#334155',
    border: '#CBD5E1',
  }
  return (
    <span
      className="ag-badge"
      style={{
        backgroundColor: style.bg,
        color: style.color,
        borderColor: style.border,
      }}
    >
      {status}
    </span>
  )
}
