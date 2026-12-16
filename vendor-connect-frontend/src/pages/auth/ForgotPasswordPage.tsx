import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import '../Login.css'

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('')
  const [submitted, setSubmitted] = useState(false)

  function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setSubmitted(true)
  }

  return (
    <div className="container-scroller">
      <div className="bodycontainer">
        <div className="login-container">
          <div className="login-content">
            <div className="login-content_header">
              <img src="/Assets/Images/agave-logo.png" alt="Agave" className="logo-image" />
              <h2 className="verticalspace" style={{ color: '#f3f8f6' }}>AGAVE VENDOR CONNECT</h2>
              <h4 style={{ color: '#cde2dc' }}>Forgot Password</h4>
            </div>

            {submitted ? (
              <div style={{ color: '#d1fae5', fontSize: '0.92rem', lineHeight: 1.5 }}>
                <p>
                  Password reset request noted for <strong>{email}</strong>. Please contact your
                  AGAVE Super Admin to issue a new password.
                </p>
                <Link to="/login" className="success-button" style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', textDecoration: 'none' }}>
                  Back to Sign In
                </Link>
              </div>
            ) : (
              <form onSubmit={handleSubmit}>
                <div className="mb-3">
                  <label className="form-label">Registered Email</label>
                  <input
                    type="email"
                    className="form-control"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="vendor@company.com"
                    required
                  />
                </div>
                <button type="submit" className="success-button">
                  Request Password Reset
                </button>
                <div style={{ marginTop: '0.75rem', textAlign: 'center' }}>
                  <Link to="/login" style={{ color: '#cde2dc', fontSize: '0.88rem' }}>
                    Back to Sign In
                  </Link>
                </div>
              </form>
            )}
          </div>
        </div>
      </div>
    </div>
  )
}
