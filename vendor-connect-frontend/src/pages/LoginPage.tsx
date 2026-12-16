import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from 'react-router-dom'
import { PasswordInput } from '../components/common/PasswordInput'
import { getDefaultRouteForRoles, useAuth } from '../contexts/AuthContext'
import './Login.css'

export function LoginPage() {
  const { user, login, isSubmitting } = useAuth()
  const navigate = useNavigate()

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [rememberMe, setRememberMe] = useState(true)
  const [error, setError] = useState<string | null>(null)

  if (user) {
    return <Navigate to={getDefaultRouteForRoles()} replace />
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)

    try {
      await login(email, password)
      navigate(getDefaultRouteForRoles(), { replace: true })
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Invalid User Name or Password.')
    }
  }

  return (
    <div className="container-scroller">
      <div className="container-fluid page-body-wrapper" id="app">
        <div className="bodycontainer">
          <div className="login-container">
            <div className="login-content">
              <div className="login-content_header">
                <img
                  src="/Assets/Images/agave-logo.png"
                  alt="Agave"
                  className="logo-image"
                />
                <h2 className="verticalspace" style={{ color: '#f3f8f6' }}>
                  AGAVE VENDOR CONNECT
                </h2>
                <h4 style={{ color: '#cde2dc' }}>Welcome back</h4>
              </div>

              {error && <div className="login-message login-message-error">{error}</div>}

              <form onSubmit={handleSubmit}>
                <div className="mb-3">
                  <label htmlFor="username" className="form-label">
                    User Name
                  </label>
                  <input
                    id="username"
                    type="text"
                    className="form-control"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    required
                    autoFocus
                  />
                </div>

                <div className="mb-3">
                  <label htmlFor="password" className="form-label">
                    Password
                  </label>
                  <PasswordInput
                    id="password"
                    className="form-control"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    required
                  />
                </div>

                <div className="mb-3" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', fontSize: '0.85rem' }}>
                  <label style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', color: '#cde2dc', cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      checked={rememberMe}
                      onChange={(e) => setRememberMe(e.target.checked)}
                    />
                    Remember me
                  </label>
                </div>

                <button
                  type="submit"
                  className="success-button"
                  disabled={isSubmitting}
                >
                  {isSubmitting ? 'Signing in…' : 'Sign In'}
                </button>
              </form>
            </div>
          </div>
        </div>
      </div>

      <div className="login-footer">
        <p>
          Terms of use | Privacy policy
          <br />
          © 2026 Sigmoss Systems Pvt. Ltd. All Rights Reserved
        </p>
      </div>
    </div>
  )
}
