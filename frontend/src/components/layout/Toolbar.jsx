import { ChevronDown, ChevronLeft, ChevronRight, RefreshCw } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { setFrequency } from '../../features/dashboard/dashboardSlice'

export default function Toolbar() {
  const dispatch = useDispatch(); const { period, frequency } = useSelector((state) => state.dashboard)
  return <header className="toolbar"><div className="brand"><span className="brand-mark"><i/><i/><i/></span>AnalyticFast</div><div className="date-control"><button aria-label="Previous"><ChevronLeft/></button><button className="date-label">{period} <ChevronDown/></button><button aria-label="Next"><ChevronRight/></button></div><button className="control-button" onClick={()=>dispatch(setFrequency(frequency === 'Daily' ? 'Weekly' : 'Daily'))}>{frequency} <ChevronDown/></button><button className="control-button"><span className="live-dot"/>Live</button><button className="icon-button" aria-label="Refresh"><RefreshCw/></button></header>
}
