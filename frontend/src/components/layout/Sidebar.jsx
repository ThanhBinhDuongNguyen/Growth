import { BadgePercent, BarChart3, Cable, Circle, ClipboardCheck, FileDown, GitCompareArrows, TriangleAlert, Upload } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { setActiveReport } from '../../features/dashboard/dashboardSlice'

export default function Sidebar({ items = [], collapsed = false, onNavigate }) {
  const dispatch = useDispatch()
  const active = useSelector(state => state.dashboard.activeReport)
  const groups = [...new Set(items.map(item => item.group))]
  const icons = { ChartNoAxesCombined: BarChart3, GitCompareArrows, BadgePercent, ClipboardCheck, Upload, TriangleAlert, Cable, FileDown }
  return <div className="growth-sidebar-content"><div className="nexus-brand"><span className="nexus-brand-mark"><BarChart3 size={22}/></span><span className={collapsed ? "sr-only" : "nexus-brand-copy"}>NexusOMS<small>Marketing & Growth</small></span></div>{groups.map(group => <section className="sidebar-group" key={group}><p className={collapsed ? "sr-only" : ""}>{group === 'GROWTH' ? 'GROWTH' : group === 'DATA' ? 'DỮ LIỆU' : 'QUẢN TRỊ'}</p><nav>{items.filter(item => item.group === group).map(item => { const Icon = icons[item.icon] || Circle; return <button key={item.id} className={active === item.id ? 'active' : ''} aria-current={active === item.id ? 'page' : undefined} aria-label={item.label} title={collapsed ? item.label : undefined} onClick={() => { dispatch(setActiveReport(item.id)); onNavigate?.() }}><Icon/><span className={collapsed ? "sr-only" : ""}>{item.label}</span></button> })}</nav></section>)}</div>
}
