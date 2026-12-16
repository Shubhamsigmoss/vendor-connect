export type VcRoleCode = 'VC_VENDOR'

export interface UserProfile {
  id: number
  email: string
  fullName: string
  vendorId: number | null
  vendorName: string | null
  isActive: boolean
  roles: VcRoleCode[]
  createdAtUtc: string
  lastLoginAtUtc: string | null
}

export interface LoginResponse {
  accessToken: string
  expiresAtUtc: string
  user: UserProfile
}
