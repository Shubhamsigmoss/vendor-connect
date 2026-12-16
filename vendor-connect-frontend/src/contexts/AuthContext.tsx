import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react'
import { apiRequest, refreshSession, setAccessToken } from '../services/api'
import type { LoginResponse, UserProfile, VcRoleCode } from '../types/auth'

interface AuthContextValue {
  user: UserProfile | null
  loading: boolean
  isSubmitting: boolean
  login: (email: string, password: string) => Promise<{ user: UserProfile }>
  logout: () => Promise<void>
  hasRole: (role: VcRoleCode) => boolean
  hasAnyRole: (roles: VcRoleCode[]) => boolean
  hasControl: (controlKey?: string) => boolean
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null)
  const [loading, setLoading] = useState(true)
  const [isSubmitting, setIsSubmitting] = useState(false)

  useEffect(() => {
    let active = true
    localStorage.removeItem('vc_access_token')

    refreshSession()
      .then((res) => {
        if (!active) return
        setUser(res.user)
      })
      .catch(() => {
        if (active) {
          setAccessToken(null)
          setUser(null)
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })

    return () => {
      active = false
    }
  }, [])

  const login = useCallback(async (email: string, password: string) => {
    setIsSubmitting(true)
    try {
      const res = await apiRequest<LoginResponse>('/api/auth/login', {
        method: 'POST',
        body: JSON.stringify({ email, password }),
      })
      setAccessToken(res.accessToken)
      setUser(res.user)
      return { user: res.user }
    } finally {
      setIsSubmitting(false)
    }
  }, [])

  const logout = useCallback(async () => {
    try {
      await apiRequest('/api/auth/logout', { method: 'POST' })
    } catch {
      // Ignore network errors on logout and clear local session state.
    } finally {
      setAccessToken(null)
      setUser(null)
    }
  }, [])

  const hasRole = useCallback(
    (role: VcRoleCode) => Boolean(user?.roles.includes(role)),
    [user],
  )

  const hasAnyRole = useCallback(
    (roles: VcRoleCode[]) => Boolean(user?.roles.some((r) => roles.includes(r))),
    [user],
  )

  const hasControl = useCallback(() => true, [])

  return (
    <AuthContext.Provider
      value={{
        user,
        loading,
        isSubmitting,
        login,
        logout,
        hasRole,
        hasAnyRole,
        hasControl,
      }}
    >
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext)
  if (!ctx) {
    throw new Error('useAuth must be used inside AuthProvider')
  }
  return ctx
}

export function getDefaultRouteForRoles(): string {
  return '/vendor/dashboard'
}
