import { RefreshCw } from 'lucide-react'
import { useDispatch, useSelector } from 'react-redux'
import { setPeriod, setShop, setChannel, setRole } from '../../features/dashboard/dashboardSlice'

export default function Toolbar({ onRefresh }) {
  const dispatch = useDispatch()
  const { period, shop, channel, role } = useSelector(state => state.dashboard)
  return <header className="toolbar"><div className="toolbar-title"><b>Marketing & Growth</b><span>NexusOMS · Prototype demo</span></div><div className="toolbar-filters"><label><span>Kỳ báo cáo</span><select value={period} onChange={event => dispatch(setPeriod(event.target.value))}><option value="2026-11">01–16 Th11, 2026</option><option value="last30">30 ngày gần nhất</option><option value="custom">Tùy chỉnh</option></select></label><label><span>Shop</span><select value={shop} onChange={event => dispatch(setShop(event.target.value))}><option value="SHOP-DEMO">Demo shop</option><option value="all">Tất cả shop</option></select></label><label><span>Kênh</span><select value={channel} onChange={event => dispatch(setChannel(event.target.value))}><option value="TIKTOK">TikTok</option><option value="all">Tất cả kênh</option><option value="SHOPEE">Shopee</option><option value="D2C">D2C</option></select></label><label><span>Vai trò demo</span><select value={role} onChange={event => dispatch(setRole(event.target.value))}>{['Growth Analyst','Finance Reviewer','Budget Owner','Admin'].map(value => <option key={value}>{value}</option>)}</select></label><button className="icon-button" onClick={onRefresh} aria-label="Tải lại dữ liệu"><RefreshCw size={17}/></button></div></header>
}
