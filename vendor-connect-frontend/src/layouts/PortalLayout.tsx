import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { LogOut, Menu, PanelLeftClose, PanelLeftOpen, Search, Settings, X } from 'lucide-react'
import { useAuth } from '../contexts/AuthContext'
import { apiRequest } from '../services/api'

export interface SidebarNavItem {
  label: string
  to: string
  icon: ReactNode
  controlKey?: string
}

interface PortalLayoutProps {
  portalLabel: string
  navItems: SidebarNavItem[]
  settingsTo?: string
  settingsControlKey?: string
  children: ReactNode
}

interface SearchEntry {
  id: string
  title: string
  subtitle: string
  to: string
}

interface VendorInvoiceSearchItem {
  purchaseVoucherId: number
  voucherNo: string
  outletName: string
  status: string
}

function getInitials(fullName?: string | null): string {
  const parts = (fullName ?? '').trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'AG'
  if (parts.length === 1) return parts[0][0].toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function PortalLayout({ portalLabel, navItems, settingsTo, settingsControlKey, children }: PortalLayoutProps) {
  const { user, logout, hasRole, hasControl } = useAuth()
  const location = useLocation()
  const navigate = useNavigate()
  const [mobileOpen, setMobileOpen] = useState(false)
  const [desktopCollapsed, setDesktopCollapsed] = useState(false)
  const [searchQuery, setSearchQuery] = useState('')
  const [searchFocused, setSearchFocused] = useState(false)
  const [roleRecords, setRoleRecords] = useState<SearchEntry[]>([])
  const contentWrapRef = useRef<HTMLDivElement | null>(null)

  useEffect(() => {
    contentWrapRef.current?.scrollTo({ top: 0, left: 0, behavior: 'auto' })
    window.scrollTo(0, 0)
  }, [location.pathname, location.search])

  useEffect(() => {
    const container = contentWrapRef.current
    if (!container) return

    let activeWrap: HTMLElement | null = null
    let startX = 0
    let startScrollLeft = 0

    const onMouseDown = (e: MouseEvent) => {
      if (e.button !== 0) return
      const target = e.target as HTMLElement | null
      if (!target) return
      if (target.closest('a, button, input, select, textarea, label')) return
      const wrap = target.closest('.ag-table-wrap') as HTMLElement | null
      if (!wrap || wrap.scrollWidth <= wrap.clientWidth) return

      activeWrap = wrap
      startX = e.pageX - wrap.getBoundingClientRect().left
      startScrollLeft = wrap.scrollLeft
      wrap.classList.add('is-dragging')
    }

    const onMouseMove = (e: MouseEvent) => {
      if (!activeWrap) return
      e.preventDefault()
      const x = e.pageX - activeWrap.getBoundingClientRect().left
      activeWrap.scrollLeft = startScrollLeft - (x - startX)
    }

    const onMouseUp = () => {
      if (!activeWrap) return
      activeWrap.classList.remove('is-dragging')
      activeWrap = null
    }

    const onWheel = (e: WheelEvent) => {
      const target = e.target as HTMLElement | null
      const wrap = target?.closest('.ag-table-wrap') as HTMLElement | null
      if (!wrap || wrap.scrollWidth <= wrap.clientWidth) return
      if (e.shiftKey && Math.abs(e.deltaY) > 0 && Math.abs(e.deltaX) === 0) {
        e.preventDefault()
        wrap.scrollLeft += e.deltaY
      }
    }

    container.addEventListener('mousedown', onMouseDown)
    window.addEventListener('mousemove', onMouseMove)
    window.addEventListener('mouseup', onMouseUp)
    container.addEventListener('wheel', onWheel, { passive: false })

    return () => {
      container.removeEventListener('mousedown', onMouseDown)
      window.removeEventListener('mousemove', onMouseMove)
      window.removeEventListener('mouseup', onMouseUp)
      container.removeEventListener('wheel', onWheel)
    }
  }, [])
  const [userMenuOpen, setUserMenuOpen] = useState(false)

  const visibleNavItems = useMemo(
    () => navItems.filter((item) => hasControl(item.controlKey)),
    [hasControl, navItems],
  )

  const isVendor = hasRole('VC_VENDOR')

  useEffect(() => {
    if (!user) {
      setRoleRecords([])
      return
    }

    let active = true
    async function loadSearchData() {
      const entries: SearchEntry[] = []

      if (isVendor && hasControl('vendor.invoices')) {
        try {
          const res = await apiRequest<{ items: VendorInvoiceSearchItem[] }>(
            '/api/vendor/invoices?page=1&pageSize=50',
          )
          for (const inv of res.items) {
            entries.push({
              id: `ven-i-${inv.purchaseVoucherId}`,
              title: inv.voucherNo,
              subtitle: `${inv.outletName} • ${inv.status}`,
              to: `/vendor/invoices/${inv.purchaseVoucherId}`,
            })
          }
        } catch {
          // Ignore if unavailable
        }
      }

      if (active) setRoleRecords(entries)
    }

    void loadSearchData()
    return () => {
      active = false
    }
  }, [hasControl, isVendor, user])

  const searchResults = useMemo(() => {
    const q = searchQuery.trim().toLowerCase()
    if (!q) return []

    const screenItems: SearchEntry[] = visibleNavItems.map((item) => ({
      id: `nav-${item.to}`,
      title: item.label,
      subtitle: 'Screen',
      to: item.to,
    }))

    if (isVendor && hasControl('vendor.submit_invoice')) {
      screenItems.push({
        id: 'nav-submit-invoice',
        title: 'Submit Invoice',
        subtitle: 'Screen',
        to: '/vendor/submit-invoice',
      })
    }

    if (settingsTo && hasControl(settingsControlKey)) {
      screenItems.push({
        id: `nav-${settingsTo}`,
        title: 'Settings',
        subtitle: 'Screen',
        to: settingsTo,
      })
    }

    const navMatches = screenItems.filter((s) => s.title.toLowerCase().includes(q))
    const recordMatches = roleRecords.filter(
      (r) => r.title.toLowerCase().includes(q) || r.subtitle.toLowerCase().includes(q),
    )

    return [...navMatches, ...recordMatches].slice(0, 7)
  }, [hasControl, isVendor, roleRecords, searchQuery, settingsControlKey, settingsTo, visibleNavItems])

  const initials = getInitials(user?.fullName)

  return (
    <div className="ag-shell">
      {/* Unified Full-Width Top Navbar */}
      <header className="ag-topbar" data-portal={portalLabel}>
        <div className="ag-topbar-left">
          <button
            type="button"
            className="ag-menu-toggle"
            onClick={() => setMobileOpen((prev) => !prev)}
            aria-label="Toggle navigation"
          >
            {mobileOpen ? <X size={18} /> : <Menu size={18} />}
          </button>

          <Link to="/" className="ag-topbar-brand">
            <img src="/Assets/Images/agave-logo.png" alt="Agave" className="ag-brand-logo" />
            <span className="ag-brand-title">AGAVE VENDOR</span>
          </Link>
        </div>

        <div className="ag-topbar-search">
          <Search size={16} />
          <input
            type="text"
            value={searchQuery}
            onFocus={() => setSearchFocused(true)}
            onBlur={() => window.setTimeout(() => setSearchFocused(false), 150)}
            onChange={(e) => setSearchQuery(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && searchResults.length > 0) {
                e.preventDefault()
                navigate(searchResults[0].to)
                setSearchQuery('')
                setSearchFocused(false)
              }
            }}
            placeholder="Search screens or invoices..."
          />
          {searchFocused && searchQuery.trim().length > 0 && (
            <div className="ag-topbar-search-results">
              {searchResults.length === 0 ? (
                <div className="ag-topbar-search-item" style={{ cursor: 'default' }}>
                  <span className="ag-muted" style={{ margin: 0 }}>
                    No matching results
                  </span>
                </div>
              ) : (
                searchResults.map((res) => (
                  <button
                    key={res.id}
                    type="button"
                    className="ag-topbar-search-item"
                    onMouseDown={() => {
                      navigate(res.to)
                      setSearchQuery('')
                    }}
                  >
                    <strong>{res.title}</strong>
                    <span className="ag-muted" style={{ margin: 0 }}>{res.subtitle}</span>
                  </button>
                ))
              )}
            </div>
          )}
        </div>

        <div className="ag-topbar-right">
          <div className="ag-avatar-menu-wrap">
            <button
              type="button"
              className="ag-avatar-trigger"
              onClick={() => setUserMenuOpen((prev) => !prev)}
              onBlur={() => window.setTimeout(() => setUserMenuOpen(false), 150)}
              title={user?.fullName ?? 'Account'}
              aria-label="Account menu"
            >
              <span className="ag-user-avatar">{initials}</span>
            </button>

            {userMenuOpen && (
              <div className="ag-avatar-dropdown">
                <div className="ag-avatar-dropdown-header">
                  <strong>{user?.fullName}</strong>
                  <span className="ag-muted" style={{ margin: 0, fontSize: '0.78rem' }}>
                    {user?.email}
                  </span>
                </div>
                <button
                  type="button"
                  className="ag-avatar-dropdown-item"
                  onMouseDown={() => void logout()}
                >
                  <LogOut size={15} />
                  <span>Logout</span>
                </button>
              </div>
            )}
          </div>
        </div>
      </header>

      {/* Body: Sidebar + Main Content */}
      <div className="ag-body-row">
        <div
          className={`ag-sidebar-overlay ${mobileOpen ? 'open' : ''}`}
          onClick={() => setMobileOpen(false)}
        />

        <aside className={`ag-sidebar ${mobileOpen ? 'open' : ''} ${desktopCollapsed ? 'collapsed' : ''}`}>
          <nav className="ag-sidebar-nav">
            {visibleNavItems.map((item) => {
              const isActive =
                location.pathname === item.to ||
                (item.to !== '/vendor/dashboard' &&
                  location.pathname.startsWith(`${item.to}/`))
              return (
                <Link
                  key={item.to}
                  to={item.to}
                  title={item.label}
                  className={`ag-nav-item ${isActive ? 'active' : ''}`}
                  onClick={() => setMobileOpen(false)}
                >
                  {item.icon}
                  <span>{item.label}</span>
                </Link>
              )
            })}
          </nav>

          <div className="ag-sidebar-footer">
            {settingsTo && hasControl(settingsControlKey) && (
              <Link
                to={settingsTo}
                title="Settings"
                className={`ag-nav-item ag-sidebar-settings-link ${location.pathname === settingsTo ? 'active' : ''}`}
                onClick={() => setMobileOpen(false)}
              >
                <Settings size={18} />
                <span>Settings</span>
              </Link>
            )}
            <button
              type="button"
              className="ag-sidebar-collapse-btn"
              onClick={() => setDesktopCollapsed((prev) => !prev)}
              title={desktopCollapsed ? 'Expand sidebar' : 'Collapse sidebar'}
              aria-label={desktopCollapsed ? 'Expand sidebar' : 'Collapse sidebar'}
            >
              {desktopCollapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
            </button>
          </div>
        </aside>

        <div className="ag-content-wrap" ref={contentWrapRef}>
          <main className="ag-main">{children}</main>
        </div>
      </div>
    </div>
  )
}
