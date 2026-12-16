export type InvoiceStatus =
  | 'Draft'
  | 'Submitted'
  | 'Procurement Pending'
  | 'Procurement Approved'
  | 'GRN Pending'
  | 'GRN Verified'
  | 'Accounts Pending'
  | 'Accounts Approved'
  | 'Payment Pending'
  | 'Partially Paid'
  | 'Paid'
  | 'On Hold'
  | 'Rejected'
  | 'Returned to Vendor'

export interface InvoiceLineItem {
  id: string
  skuCode: string
  skuName: string
  uom: string
  indentQty: number
  previouslyInvoicedQty: number
  remainingQty: number
  invoiceQty: number
  approvedRate: number
  gstPercent: number
  taxableAmount: number
  gstAmount: number
  totalAmount: number
}

export interface TimelineEvent {
  step: string
  status: 'completed' | 'current' | 'pending' | 'rejected' | 'hold'
  actor?: string
  timestamp?: string
  remarks?: string
}

export interface InvoiceDocument {
  id: string
  name: string
  type: 'Invoice PDF' | 'Supporting Document' | 'GRN Copy'
  sizeLabel: string
  uploadedAt: string
  uploadedBy: string
  invoiceNumber?: string
}

export interface InvoiceRecord {
  id: string
  invoiceNumber: string
  invoiceDate: string
  submissionDate: string
  vendorId: number
  vendorName: string
  vendorGstin: string
  outletId: string
  outletName: string
  indentNumber: string
  indentDate: string
  deliveryDate: string
  subtotal: number
  cgst: number
  sgst: number
  igst: number
  grandTotal: number
  paidAmount: number
  status: InvoiceStatus
  holdOrRejectReason?: string
  items: InvoiceLineItem[]
  documents: InvoiceDocument[]
  timeline: TimelineEvent[]
}

export interface IndentSkuItem {
  skuCode: string
  skuName: string
  uom: string
  requestedQty: number
  previouslyInvoicedQty: number
  remainingQty: number
  approvedRate: number
  gstPercent: number
}

export interface IndentRecord {
  indentNumber: string
  outletId: string
  outletName: string
  indentDate: string
  status: 'Open' | 'Partially Fulfilled' | 'Closed'
  items: IndentSkuItem[]
}

export interface GrnRecord {
  id: string
  grnNumber: string
  invoiceNumber: string
  vendorName: string
  outletName: string
  indentNumber: string
  orderedQty: number
  receivedQty: number
  acceptedQty: number
  rejectedQty: number
  verificationStatus: 'Pending' | 'Verified' | 'Discrepancy'
  verifiedDate?: string
  remarks?: string
}

export interface PaymentRecord {
  id: string
  invoiceNumber: string
  vendorName: string
  invoiceAmount: number
  approvedAmount: number
  paidAmount: number
  outstandingAmount: number
  paymentDate?: string
  paymentMode?: 'NEFT' | 'RTGS' | 'IMPS' | 'UPI'
  transactionReference?: string
  paymentStatus: 'Pending' | 'Partially Paid' | 'Paid'
  remarks?: string
}

export interface VendorMasterProfile {
  vendorId: number
  vendorName: string
  contactPerson: string
  email: string
  mobile: string
  address: string
  pan: string
  gstin: string
  msmeNumber: string
  msmeCategory: string
  bankName: string
  beneficiaryName: string
  accountNumberMasked: string
  ifscCode: string
  status: 'Active' | 'Inactive'
}

export interface AuditLogRecord {
  id: string
  user: string
  action: string
  module: string
  referenceId: string
  timestamp: string
  description: string
}
