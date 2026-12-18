import type { LoginResponse } from '../types/auth'

let accessToken: string | null = null
let refreshInFlight: Promise<LoginResponse> | null = null

export function getAccessToken(): string | null {
  return accessToken
}

export function setAccessToken(token: string | null): void {
  accessToken = token
}

function parseJsonSafely(text: string): unknown {
  if (!text) return null
  try {
    return JSON.parse(text) as unknown
  } catch {
    return null
  }
}

const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/+$/, '') ?? ''

function resolveUrl(path: string): string {
  if (!API_BASE_URL || /^https?:\/\//i.test(path)) return path
  return `${API_BASE_URL}${path.startsWith('/') ? path : `/${path}`}`
}

async function executeFetch(path: string, init: RequestInit): Promise<Response> {
  const headers = new Headers(init.headers)
  if (!headers.has('Content-Type') && init.body && !(init.body instanceof FormData)) {
    headers.set('Content-Type', 'application/json')
  }
  if (accessToken) {
    headers.set('Authorization', `Bearer ${accessToken}`)
  }

  return fetch(resolveUrl(path), {
    ...init,
    headers,
    credentials: 'include',
  })
}

export async function apiRequest<T>(path: string, init: RequestInit = {}): Promise<T> {
  let response = await executeFetch(path, init)

  const isAuthEndpoint =
    path.startsWith('/api/auth/login') ||
    path.startsWith('/api/auth/refresh') ||
    path.startsWith('/api/auth/logout')

  if (response.status === 401 && !isAuthEndpoint) {
    try {
      await refreshSession()
      response = await executeFetch(path, init)
    } catch {
      setAccessToken(null)
    }
  }

  const text = await response.text()
  const data = parseJsonSafely(text)

  if (!response.ok) {
    const message =
      data && typeof data === 'object' && 'message' in data && typeof data.message === 'string'
        ? data.message
        : `Request failed with HTTP ${response.status}`
    throw new Error(message)
  }

  return data as T
}

export interface PagedResult<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
  totalPages: number
}

export function buildQuery(params: Record<string, string | number | undefined | null>): string {
  const qs = new URLSearchParams()
  for (const [key, val] of Object.entries(params)) {
    if (val !== undefined && val !== null && val !== '') {
      qs.set(key, String(val))
    }
  }
  const str = qs.toString()
  return str ? `?${str}` : ''
}

export async function refreshSession(): Promise<LoginResponse> {
  if (!refreshInFlight) {
    refreshInFlight = apiRequest<LoginResponse>('/api/auth/refresh', {
      method: 'POST',
    })
      .then((res) => {
        setAccessToken(res.accessToken)
        return res
      })
      .finally(() => {
        refreshInFlight = null
      })
  }
  return refreshInFlight
}
