import { lazy, Suspense } from 'react'
import { BrowserRouter, Navigate, Outlet, Route, Routes } from 'react-router-dom'
import {
  BarChart3,
  ClipboardList,
  CreditCard,
  LayoutDashboard,
  Package,
  Truck,
} from 'lucide-react'
import { ErrorBoundary } from './components/common/ErrorBoundary'
import { ToastContainer } from './components/common/ToastContainer'
import { ProtectedRoute } from './components/ProtectedRoute'
import { AuthProvider, getDefaultRouteForRoles, useAuth } from './contexts/AuthContext'
import { PortalDataProvider } from './contexts/PortalDataContext'
import { PortalLayout, type SidebarNavItem } from './layouts/PortalLayout'
import { ForgotPasswordPage } from './pages/auth/ForgotPasswordPage'
import { LoginPage } from './pages/LoginPage'
import './theme/agave.css'

const AvailableIndentsPage = lazy(() =>
  import('./pages/vendor/AvailableIndentsPage').then((m) => ({ default: m.AvailableIndentsPage })),
)
const InvoiceDetailsPage = lazy(() =>
  import('./pages/vendor/InvoiceDetailsPage').then((m) => ({ default: m.InvoiceDetailsPage })),
)
const SubmitInvoicePage = lazy(() =>
  import('./pages/vendor/SubmitInvoicePage').then((m) => ({ default: m.SubmitInvoicePage })),
)
const VendorDashboardPage = lazy(() =>
  import('./pages/vendor/VendorDashboardPage').then((m) => ({ default: m.VendorDashboardPage })),
)
const VendorDocumentsPage = lazy(() =>
  import('./pages/vendor/VendorDocumentsPage').then((m) => ({ default: m.VendorDocumentsPage })),
)
const VendorGrnStatusPage = lazy(() =>
  import('./pages/vendor/VendorGrnStatusPage').then((m) => ({ default: m.VendorGrnStatusPage })),
)
const VendorInvoicesPage = lazy(() =>
  import('./pages/vendor/VendorInvoicesPage').then((m) => ({ default: m.VendorInvoicesPage })),
)
const VendorPaymentsPage = lazy(() =>
  import('./pages/vendor/VendorPaymentsPage').then((m) => ({ default: m.VendorPaymentsPage })),
)
const VendorPosPage = lazy(() =>
  import('./pages/vendor/VendorPosPage').then((m) => ({ default: m.VendorPosPage })),
)
const VendorProfilePage = lazy(() =>
  import('./pages/vendor/VendorProfilePage').then((m) => ({ default: m.VendorProfilePage })),
)
const VendorReportsPage = lazy(() =>
  import('./pages/vendor/VendorReportsPage').then((m) => ({ default: m.VendorReportsPage })),
)
const VendorSkusPage = lazy(() =>
  import('./pages/vendor/VendorSkusPage').then((m) => ({ default: m.VendorSkusPage })),
)

const VENDOR_NAV: SidebarNavItem[] = [
  { label: 'Dashboard', to: '/vendor/dashboard', icon: <LayoutDashboard size={18} /> },
  { label: 'POs', to: '/vendor/pos', icon: <ClipboardList size={18} /> },
  { label: 'Supplies', to: '/vendor/supplies', icon: <Truck size={18} /> },
  { label: 'SKUs', to: '/vendor/skus', icon: <Package size={18} /> },
  { label: 'Payments', to: '/vendor/payments', icon: <CreditCard size={18} /> },
  { label: 'Reports', to: '/vendor/reports', icon: <BarChart3 size={18} /> },
]

function HomeRedirect() {
  const { user, loading } = useAuth()
  if (loading) return <div className="ag-main">Loading session...</div>
  if (!user) return <Navigate to="/login" replace />
  return <Navigate to={getDefaultRouteForRoles()} replace />
}

function UnauthorizedPage() {
  return (
    <div className="ag-main" style={{ maxWidth: 520, marginTop: '4rem' }}>
      <div className="ag-card">
        <h1>Access Denied</h1>
        <p className="ag-muted">You do not have permission to view this portal section.</p>
      </div>
    </div>
  )
}

function VendorShell() {
  return (
    <PortalLayout
      portalLabel="Vendor Portal"
      navItems={VENDOR_NAV}
      settingsTo="/vendor/profile"
      settingsControlKey="vendor.profile"
    >
      <Suspense fallback={<div className="ag-card"><p className="ag-muted">Loading page...</p></div>}>
        <Outlet />
      </Suspense>
    </PortalLayout>
  )
}

export function App() {
  return (
    <BrowserRouter>
      <ErrorBoundary>
        <AuthProvider>
          <PortalDataProvider>
            <Routes>
              <Route path="/login" element={<LoginPage />} />
              <Route path="/forgot-password" element={<ForgotPasswordPage />} />

            {/* Vendor Portal */}
            <Route
              path="/vendor"
              element={
                <ProtectedRoute allowedRoles={['VC_VENDOR']}>
                  <VendorShell />
                </ProtectedRoute>
              }
            >
              <Route path="dashboard" element={<VendorDashboardPage />} />
              <Route path="pos" element={<VendorPosPage />} />
              <Route path="supplies" element={<VendorInvoicesPage />} />
              <Route path="skus" element={<VendorSkusPage />} />
              <Route path="payments" element={<VendorPaymentsPage />} />
              <Route path="reports" element={<VendorReportsPage />} />
              <Route path="invoices" element={<VendorInvoicesPage />} />
              <Route path="invoices/:id" element={<InvoiceDetailsPage />} />
              <Route path="submit-invoice" element={<SubmitInvoicePage />} />
              <Route path="indents" element={<AvailableIndentsPage />} />
              <Route path="grn-status" element={<VendorGrnStatusPage />} />
              <Route path="documents" element={<VendorDocumentsPage />} />
              <Route path="profile" element={<VendorProfilePage />} />
            </Route>

              <Route path="/unauthorized" element={<UnauthorizedPage />} />
              <Route path="/" element={<HomeRedirect />} />
              <Route path="*" element={<HomeRedirect />} />
            </Routes>
            <ToastContainer />
          </PortalDataProvider>
        </AuthProvider>
      </ErrorBoundary>
    </BrowserRouter>
  )
}

export default App
