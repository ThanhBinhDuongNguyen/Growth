import { trapDialogFocus } from "../lib/dialog-focus";
import { useEffect, useMemo, useRef, useState } from 'react'
import { useSelector } from 'react-redux'
import Sidebar from '../components/layout/Sidebar'
import { ChevronLeft, ChevronRight, X } from 'lucide-react'
import Toolbar from '../components/layout/Toolbar'
import { growthService } from '../services/growthService'
import GrowthWorkspace from './growth/GrowthWorkspace'
import '../App.css'
import '../styles/growth-shell.css'

const STORAGE_KEY = 'nexus-growth-demo-v2'
const readSavedState = () => { try { return JSON.parse(localStorage.getItem(STORAGE_KEY) || '{}') } catch { return {} } }

export default function DashboardPage() {
  const [collapsed, setCollapsed] = useState(false)
  const drawer = useRef(null)
  const [database, setDatabase] = useState(null)
  const [saved, setSaved] = useState(() => growthService.mode === 'demo' ? readSavedState() : {})
  const [error, setError] = useState('')
  const [loginRequired, setLoginRequired] = useState(false)
  const [signingIn, setSigningIn] = useState(false)
  const [refreshKey, setRefreshKey] = useState(0)
  const report = useSelector(state => state.dashboard.activeReport)
  const scope = useSelector(state => state.dashboard)
  const { shop, channel, period } = scope

  useEffect(() => {
    let mounted = true
    growthService.getWorkspace({ shop, channel, period }).then(value => {
      if (mounted) setDatabase(value)
    }).catch(reason => {
      if (!mounted) return
      setLoginRequired(reason.status === 401)
      setError(reason.status === 401 ? '' : reason.message)
    })
    return () => { mounted = false }
  }, [refreshKey, shop, channel, period])
  useEffect(() => { if (growthService.mode === 'demo') localStorage.setItem(STORAGE_KEY, JSON.stringify(saved)) }, [saved])
  const data = useMemo(() => database && (growthService.mode === 'demo' ? ({ ...database, ...saved, scope }) : ({ ...database, scope: { ...database.scope, shop: database.meta.scope.shopId, channel: database.meta.scope.channel } })), [database, saved, scope])
  const update = (key, value) => setSaved(current => ({ ...current, [key]: typeof value === 'function' ? value(current[key] ?? database?.[key]) : value }))

  const refresh = () => { setDatabase(null); setError(''); growthService.clearCache(); setRefreshKey(key => key + 1) }
  const switchActor = async account => { try { await growthService.switchDemoAccount(account); refresh() } catch (reason) { setError(reason.message) } }
  async function signIn(event) {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    setSigningIn(true)
    setError('')
    try {
      await growthService.login(data.get('username'), data.get('password'))
      setLoginRequired(false)
      refresh()
    } catch (reason) {
      setError(reason.status === 401 ? 'Tên đăng nhập hoặc mật khẩu không đúng.' : reason.message)
    } finally {
      setSigningIn(false)
    }
  }
  if (loginRequired) return <main className="growth-main">
    <form className="state-card" onSubmit={signIn}>
      <h1>Đăng nhập Growth</h1>
      <label>Tên đăng nhập <input name="username" autoComplete="username" required /></label>
      <label>Mật khẩu <input name="password" type="password" autoComplete="current-password" required /></label>
      {error && <p role="alert">{error}</p>}
      <button className="button" disabled={signingIn}>{signingIn ? 'Đang đăng nhập…' : 'Đăng nhập'}</button>
    </form>
  </main>
  return <div className={`growth-app ${collapsed ? "is-collapsed" : ""}`}><a href="#main-content" className="nexus-skip">Đến nội dung chính</a><aside className="sidebar"><Sidebar items={database?.navigation ?? []} collapsed={collapsed}/><div className="nexus-sidebar-footer"><button onClick={() => setCollapsed(!collapsed)} aria-label={collapsed ? "Mở sidebar" : "Thu gọn sidebar"} aria-expanded={!collapsed}>{collapsed ? <ChevronRight size={18}/> : <ChevronLeft size={18}/>}<span className={collapsed ? "sr-only" : ""}>Thu gọn menu</span></button></div></aside><div className="growth-column"><Toolbar data={data} mode={growthService.mode} onSwitchActor={switchActor} onMenu={() => drawer.current?.showModal()} onRefresh={refresh}/><div className="app-layout"><main id="main-content" tabIndex={-1} className="growth-main">{error ? <section className="state-card"><h2>Không tải được dữ liệu Growth</h2><p>{error}</p><button className="button" onClick={refresh}>Thử lại</button></section> : !data ? <section className="state-card">Đang kết nối backend Growth…</section> : <GrowthWorkspace report={report} data={data} update={update} mode={growthService.mode}/>}</main></div></div><dialog onKeyDown={trapDialogFocus} ref={drawer} className="nexus-drawer" aria-label="Menu điều hướng" onClick={event => { if (event.target === drawer.current) drawer.current.close() }}><div className="nexus-drawer-heading"><span>Marketing & Growth</span><button aria-label="Đóng menu điều hướng" onClick={() => drawer.current?.close()}><X size={20}/></button></div><Sidebar items={database?.navigation ?? []} onNavigate={() => drawer.current?.close()}/></dialog></div>
}
