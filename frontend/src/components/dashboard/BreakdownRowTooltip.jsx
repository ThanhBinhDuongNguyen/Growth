import { createPortal } from 'react-dom'

export default function BreakdownRowTooltip({ name, visitors, revenue, customers, conversion, position }) {
  if (!position) return null
  return createPortal(<div className="breakdown-tooltip" role="tooltip" style={{ left: position.left, top: position.top }}>
    <strong>{name}</strong>
    <div><span>Visitors</span><b>{visitors}</b></div>
    <div><span>Revenue</span><b>{revenue}</b></div>
    <div><span>Customers</span><b>{customers}</b></div>
    <div><span>Conversion</span><b>{conversion}</b></div>
    <small>Click to filter</small>
  </div>, document.body)
}
