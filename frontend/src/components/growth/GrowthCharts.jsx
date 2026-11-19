import { Area, Bar, BarChart, CartesianGrid, Cell, ComposedChart, Pie, PieChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { money } from '../../utils/format'

const COLORS = ['#7567ef', '#12966e', '#d49a36', '#96a2b5']
const shortDate = date => new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: 'short', timeZone: 'UTC' }).format(new Date(`${date}T12:00:00Z`))
const compactMoney = value => new Intl.NumberFormat('vi-VN', { notation: 'compact', maximumFractionDigits: 1 }).format(value)

function ChartFrame({ title, detail, children }) {
  return <section className="growth-chart-card"><header><div><h3>{title}</h3><p>{detail}</p></div></header><div className="growth-chart">{children}</div></section>
}

export function SpendRevenueChart({ series = [], currency = 'VND', knownDays = 0, totalDays = 0 }) {
  const data = series.filter(point => point.spendMinor != null || point.omsSalesMinor != null)
  return <ChartFrame title="Chi phí & doanh thu OMS theo ngày" detail={`${knownDays}/${totalDays} ngày có dữ liệu · doanh thu OMS chưa được gán campaign`}>
    {data.length ? <ResponsiveContainer width="100%" height="100%"><ComposedChart data={data} margin={{ top: 10, right: 16, bottom: 2, left: 8 }}>
      <defs><linearGradient id="oms-sales-fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stopColor="#7669f4" stopOpacity={0.2}/><stop offset="95%" stopColor="#7669f4" stopOpacity={0.015}/></linearGradient></defs>
      <CartesianGrid stroke="#e8edf3" strokeDasharray="4 5" vertical={false}/><XAxis dataKey="date" tickFormatter={shortDate} tickLine={false} axisLine={false} tick={{ fill:'#8795a9',fontSize:11 }}/><YAxis tickFormatter={compactMoney} tickLine={false} axisLine={false} width={58} tick={{ fill:'#8795a9',fontSize:10 }}/>
      <Tooltip labelFormatter={shortDate} formatter={(value,name)=>[money(value,currency),name]} contentStyle={{ border:'1px solid #dfe5ed',borderRadius:10,fontSize:12 }}/>
      <Bar dataKey="spendMinor" name="Chi phí" fill="#149875" radius={[4,4,0,0]} maxBarSize={28}/><Area dataKey="omsSalesMinor" name="Doanh thu OMS" type="monotone" stroke="#7060f4" strokeWidth={2.5} fill="url(#oms-sales-fill)" connectNulls={false} dot={{ r:4,fill:'#fff',stroke:'#7060f4',strokeWidth:2 }} activeDot={{ r:5 }}/>
    </ComposedChart></ResponsiveContainer> : <p className="chart-empty">Chưa có điểm dữ liệu cho biểu đồ.</p>}
    <div className="chart-legend"><span><i className="legend-spend"/>Chi phí đã nhập</span><span><i className="legend-sales"/>Doanh thu đơn OMS, chưa attribution</span></div>
  </ChartFrame>
}

export function AttributionMixChart({ rows = [] }) {
  const counts = rows.reduce((result, row) => { result[row.attributionStatus] = (result[row.attributionStatus] || 0) + 1; return result }, {})
  const data = Object.entries(counts).map(([name, value]) => ({ name: name.replaceAll('_',' '), value }))
  return <ChartFrame title="Trạng thái attribution" detail={`${rows.length} đơn trong fixture · chưa đủ cơ sở so sánh model`}>
    {data.length ? <div className="attribution-chart-layout"><ResponsiveContainer width="100%" height={190}><PieChart><Pie data={data} dataKey="value" nameKey="name" innerRadius={52} outerRadius={76} paddingAngle={2} stroke="#fff" strokeWidth={3}>{data.map((item,index)=><Cell key={item.name} fill={COLORS[index%COLORS.length]}/>)}</Pie><Tooltip formatter={(value,name)=>[`${value} đơn`,name]}/></PieChart></ResponsiveContainer><div className="chart-status-list">{data.map((item,index)=><div key={item.name}><i style={{background:COLORS[index%COLORS.length]}}/><span>{item.name}</span><b>{item.value}</b></div>)}</div></div> : <p className="chart-empty">Chưa có order để phân loại.</p>}
  </ChartFrame>
}

export function ContributionBreakdownChart({ data = [] }) {
  return <ChartFrame title="Phân rã doanh thu và chi phí" detail="Doanh thu ở bên phải mốc 0; các khoản chi phí ở bên trái.">
    <ResponsiveContainer width="100%" height="100%"><BarChart data={data} layout="vertical" margin={{ top:8,right:14,bottom:4,left:12 }}><CartesianGrid stroke="#e8edf3" strokeDasharray="4 5" horizontal={false}/><XAxis type="number" tickFormatter={compactMoney} tickLine={false} axisLine={false} tick={{ fill:'#8795a9',fontSize:10 }}/><YAxis type="category" dataKey="label" width={150} tickLine={false} axisLine={false} tick={{ fill:'#5c6b80',fontSize:11 }}/><ReferenceLine x={0} stroke="#9aa6b7"/><Tooltip formatter={value=>money(Math.abs(value))} contentStyle={{ border:'1px solid #dfe5ed',borderRadius:10,fontSize:12 }}/><Bar dataKey="value" name="VND" radius={[0,4,4,0]}>{data.map(item=><Cell key={item.label} fill={item.value<0?'#d98470':'#159774'}/>)}</Bar></BarChart></ResponsiveContainer>
  </ChartFrame>
}
