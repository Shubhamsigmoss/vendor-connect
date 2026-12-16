import { useEffect, useState } from 'react'
import { StatusBadge } from '../../components/common/StatusBadge'
import { apiRequest } from '../../services/api'

interface VendorProfileApi {
  vendorId: number | null
  vendorName: string
  contactPerson: string | null
  email: string | null
  portalEmail?: string
  mobile?: string | null
  address?: string | null
  pan?: string | null
  gstin: string | null
  msmeCategory?: string | null
  udyamNumber?: string | null
  bankBeneficiary?: string | null
  accountNumberMasked?: string | null
  ifscCode?: string | null
  status: string
}

export function VendorProfilePage() {
  const [profile, setProfile] = useState<VendorProfileApi | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    apiRequest<VendorProfileApi>('/api/vendor/profile')
      .then(setProfile)
      .catch(() => setProfile(null))
      .finally(() => setLoading(false))
  }, [])

  return (
    <>
      <div className="ag-page-header">
        <div>
          <h1>My Profile</h1>
          <p className="ag-muted">Your registered business profile and bank account details.</p>
        </div>
        {profile && <StatusBadge status={profile.status} />}
      </div>

      {loading ? (
        <section className="ag-card">
          <p className="ag-muted">Loading vendor profile...</p>
        </section>
      ) : !profile ? (
        <section className="ag-card">
          <p className="ag-muted">Unable to load vendor profile.</p>
        </section>
      ) : (
        <div className="ag-grid-2">
          <section className="ag-card">
            <div className="ag-card-header">
              <h2>Business &amp; Contact Information</h2>
            </div>
            <div className="ag-form">
              <div className="ag-field">
                <label>Vendor Name</label>
                <input readOnly value={profile.vendorName} />
              </div>
              <div className="ag-field">
                <label>Vendor ID</label>
                <input readOnly value={profile.vendorId ? `#${profile.vendorId}` : 'Not linked'} />
              </div>
              <div className="ag-field">
                <label>Contact Person</label>
                <input readOnly value={profile.contactPerson ?? '-'} />
              </div>
              <div className="ag-field">
                <label>Email</label>
                <input readOnly value={profile.email ?? profile.portalEmail ?? '-'} />
              </div>
              <div className="ag-field">
                <label>Mobile</label>
                <input readOnly value={profile.mobile ?? '-'} />
              </div>
              <div className="ag-field">
                <label>Address</label>
                <textarea readOnly rows={2} value={profile.address ?? '-'} />
              </div>
            </div>
          </section>

          <section className="ag-card">
            <div className="ag-card-header">
              <h2>Tax, MSME &amp; Bank Details</h2>
            </div>
            <div className="ag-form">
              <div className="ag-field">
                <label>PAN</label>
                <input readOnly value={profile.pan ?? '-'} />
              </div>
              <div className="ag-field">
                <label>GSTIN</label>
                <input readOnly value={profile.gstin ?? '-'} />
              </div>
              <div className="ag-field">
                <label>MSME / Udyam</label>
                <input
                  readOnly
                  value={
                    profile.udyamNumber
                      ? `${profile.udyamNumber}${profile.msmeCategory ? ` (${profile.msmeCategory})` : ''}`
                      : '-'
                  }
                />
              </div>
              <div className="ag-field">
                <label>Beneficiary &amp; Account</label>
                <input
                  readOnly
                  value={
                    profile.accountNumberMasked
                      ? `${profile.bankBeneficiary ?? ''} • ${profile.accountNumberMasked}`
                      : '-'
                  }
                />
              </div>
              <div className="ag-field">
                <label>IFSC Code</label>
                <input readOnly value={profile.ifscCode ?? '-'} />
              </div>
            </div>
          </section>
        </div>
      )}
    </>
  )
}
