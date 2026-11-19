import { useEffect, useMemo, useState } from 'react'
import { useSelector } from 'react-redux'
import Sidebar from '../components/layout/Sidebar'
import Toolbar from '../components/layout/Toolbar'
import { growthService } from '../services/growthService'
import GrowthWorkspace from './growth/GrowthWorkspace'
import '../App.css'

const STORAGE_KEY = 'nexus-growth-demo-v2'
const readSavedState = () => { try { return JSON.parse(localStorage.getItem(STORAGE_KEY) || '{}') } catch { return {} } }

export default function DashboardPage() {
  const [database, setDatabase] = useState(null)
  const [saved, setSaved] = useState(readSavedState)
  const [error, setError] = useState('')
  const [refreshKey, setRefreshKey] = useState(0)
  const report = useSelector(state => state.dashboard.activeReport)
  const scope = useSelector(state => state.dashboard)

  useEffect(() => {
    let mounted = true
    growthService.getFixture().then(value => { if (mounted) setDatabase(value) }).catch(reason => { if (mounted) setError(reason.message) })
    return () => { mounted = false }
  }, [refreshKey])
  useEffect(() => { localStorage.setItem(STORAGE_KEY, JSON.stringify(saved)) }, [saved])
  const data = useMemo(() => database && ({ ...database, ...saved, scope }), [database, saved, scope])
  const update = (key, value) => setSaved(current => ({ ...current, [key]: typeof value === 'function' ? value(current[key] ?? database?.[key]) : value }))

  return <div className="growth-app"><Toolbar onRefresh={() => { setDatabase(null); setError(''); growthService.clearCache(); setRefreshKey(key => key + 1) }}/><div className="app-layout"><Sidebar items={database?.navigation ?? []}/><main className="growth-main">{error ? <section className="state-card"><h2>Không tải được dữ liệu Growth</h2><p>{error}</p><button className="button" onClick={() => setRefreshKey(key => key + 1)}>Thử lại</button></section> : !data ? <section className="state-card">Đang tải dữ liệu demo…</section> : <GrowthWorkspace report={report} data={data} update={update}/>}</main></div></div>
}
