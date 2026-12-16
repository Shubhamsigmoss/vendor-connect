import { Navigate } from 'react-router-dom'
import { useAuth } from '../contexts/AuthContext'
import type { VcRoleCode } from '../types/auth'

interface ProtectedRouteProps {
  children: React.ReactNode
  allowedRoles?: VcRoleCode[]
  requiredControl?: string
}

export function ProtectedRoute({ children, allowedRoles, requiredControl }: ProtectedRouteProps) {
  const { user, loading, hasAnyRole, hasControl } = useAuth()

  if (loading) {
    return <div className="ag-main">Loading session...</div>
  }

  if (!user) {
    return <Navigate to="/login" replace />
  }

  if (allowedRoles && !hasAnyRole(allowedRoles)) {
    return <Navigate to="/unauthorized" replace />
  }

  if (requiredControl && !hasControl(requiredControl)) {
    return <Navigate to="/unauthorized" replace />
  }

  return <>{children}</>
}
