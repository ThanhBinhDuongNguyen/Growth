import { useState } from 'react'
import { CircleHelp } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { setAttribution } from '../../features/dashboard/dashboardSlice'
import TrendChart from './TrendChart'

export default function OverviewCard({ metrics, trendData }) { const dispatch=useDispatch(); const attribution=useSelector((state)=>state.dashboard.attribution); const [visible,setVisible]=useState({visitors:true,revenue:true}); const toggle=(series)=>setVisible((current)=>({...current,[series]:!current[series]})); return <section className="overview-card"><div className="attribution">Credit revenue to {['Last touch','First touch'].map((item)=><button key={item} className={attribution===item?'selected':''} onClick={()=>dispatch(setAttribution(item))}>{item}</button>)}<CircleHelp/></div><div className="metric-grid">{metrics.map(([title,value,change,tone,color])=><div className="metric" key={title}><span className={color?`metric-title ${color}`:'metric-title'}>{title}</span><strong>{value}</strong><small className={tone}>{change}</small></div>)}<div className="metric online"><span className="metric-title">Online <i/></span><strong>2</strong><small>View on map</small></div></div><TrendChart data={trendData} visible={visible} onToggle={toggle}/></section> }
