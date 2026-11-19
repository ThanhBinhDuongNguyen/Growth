import { Activity, BarChart3, Crosshair, Database, Gauge, GitBranch, MousePointer2 } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { navItems } from '../../data/dashboardData'
import { setActiveReport } from '../../features/dashboard/dashboardSlice'

export default function Sidebar() {
  const dispatch = useDispatch(); const active = useSelector((state) => state.dashboard.activeReport)
  const icons = { Activity, BarChart3, Crosshair, Database, Gauge, GitBranch, MousePointer2 }
  return <aside className="sidebar"><p>REPORTS</p><nav>{navItems.map(([label, icon]) => { const Icon = icons[icon]; return <button key={label} className={active === label ? 'active' : ''} onClick={() => dispatch(setActiveReport(label))}><Icon/><span>{label}</span></button> })}</nav></aside>
}
