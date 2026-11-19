import { useEffect, useState } from 'react'
import Toolbar from '../components/layout/Toolbar'
import Sidebar from '../components/layout/Sidebar'
import OverviewCard from '../components/dashboard/OverviewCard'
import InsightsPanel from '../components/dashboard/InsightsPanel'
import BreakdownCard from '../components/dashboard/BreakdownCard'
import JourneyTable from '../components/dashboard/JourneyTable'
import { analyticsService } from '../services/analyticsService'
import '../App.css'

export default function DashboardPage() {
  const [overview, setOverview] = useState(null)
  useEffect(() => { analyticsService.getOverview().then(setOverview) }, [])
  if (!overview) return null
  return <div className="min-h-screen"><Toolbar/><main className="app-layout"><Sidebar/><div className="dashboard"><OverviewCard metrics={overview.metrics} trendData={overview.trendData}/><InsightsPanel insights={overview.insights}/><div className="breakdown-grid">{overview.breakdowns.map((data)=><BreakdownCard key={data.tabs[0]} data={data}/>)}</div><JourneyTable visitors={overview.visitors}/></div></main></div>
}
