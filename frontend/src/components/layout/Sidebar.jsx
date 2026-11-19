import { BadgePercent, BarChart3, Cable, Circle, ClipboardCheck, FileDown, GitCompareArrows, TriangleAlert, Upload } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { setActiveReport } from '../../features/dashboard/dashboardSlice'

export default function Sidebar({ items = [] }) {
  const dispatch = useDispatch()
  const active = useSelector(state => state.dashboard.activeReport)
  const groups = [...new Set(items.map(item => item.group))]
  const icons = { ChartNoAxesCombined: BarChart3, GitCompareArrows, BadgePercent, ClipboardCheck, Upload, TriangleAlert, Cable, FileDown }
  return <aside className="sidebar"><div className="sidebar-brand"><span className="brand-mark"><i/><i/><i/></span><span>NexusOMS</span><small>GROWTH</small></div>{groups.map(group => <section className="sidebar-group" key={group}><p>{group === 'GROWTH' ? 'GROWTH' : group === 'DATA' ? 'DỮ LIỆU' : 'QUẢN TRỊ'}</p><nav>{items.filter(item => item.group === group).map(item => { const Icon = icons[item.icon] || Circle; return <button key={item.id} className={active === item.id ? 'active' : ''} aria-current={active === item.id ? 'page' : undefined} onClick={() => dispatch(setActiveReport(item.id))}><Icon/><span>{item.label}</span></button> })}</nav></section>)}</aside>
}
