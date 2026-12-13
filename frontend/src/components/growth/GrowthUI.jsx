import { AlertTriangle, CircleHelp } from 'lucide-react'
import { useSelector } from 'react-redux'

const statusLabels = { COMPLETE_INPUTS: 'Đủ thành phần tính', CONFIGURED_MANUAL: 'Đã cấu hình · xác nhận thủ công', PARTIAL: 'Một phần', PARTIAL_WINDOW_UNAVAILABLE: 'Thiếu kỳ đối chiếu', MISSING: 'Thiếu dữ liệu', PROVISIONAL: 'Tạm tính', UNATTRIBUTED: 'Chưa gán', INSUFFICIENT: 'Chưa đủ dữ liệu', COMPLETE: 'Hoàn tất', VERIFIED: 'Đã xác minh', APPROVED: 'Đã duyệt', COMMITTED: 'Đã ghi nhận', NEW: 'Mới', DRAFT: 'Nháp', CLOSED: 'Đã đóng', REJECTED: 'Từ chối', READ_ONLY: 'Chỉ đọc', NO_DATA: 'Chưa có dữ liệu', LOCAL_DEMO: 'Dữ liệu demo' }
export const Status = ({ children }) => <span className={`status status-${String(children).toLowerCase().replaceAll('_','-')}`}>{statusLabels[String(children)] ?? String(children).replaceAll('_',' ')}</span>
export const Panel = ({ title, description, action, children, className = '' }) => <section className={`panel growth-panel ${className}`}><header className="growth-panel-heading"><div><h2>{title}</h2>{description && <p>{description}</p>}</div>{action}</header>{children}</section>
export const Table = ({ columns, rows, empty = 'Chưa có dữ liệu trong phạm vi này.' }) => <div className="table-scroll" role="region" aria-label="Bảng dữ liệu" tabIndex={0}><table><thead><tr>{columns.map(column => <th key={column.key} className={column.align || ''}>{column.label}</th>)}</tr></thead><tbody>{rows.length ? rows.map((row, index) => <tr key={row.id || row.rowId || row.caseId || row.batchId || index}>{columns.map(column => <td key={column.key} className={column.align || ''}>{column.render ? column.render(row) : row[column.key] ?? '—'}</td>)}</tr>) : <tr><td className="table-empty" colSpan={columns.length}>{empty}</td></tr>}</tbody></table></div>
export const Notice = ({ type = 'info', children }) => <div className={`notice notice-${type}`}>{type === 'warning' ? <AlertTriangle size={17}/> : <CircleHelp size={17}/>}<span>{children}</span></div>
export function PageIntro({ title, subtitle, meta }) {
  const scope=useSelector(state=>state.dashboard)
  const shop=scope.shop===meta?.scope?.shopId?meta?.scope?.shopName:scope.shop
  const channel=({TIKTOK:'TikTok',SHOPEE:'Shopee',D2C:'D2C',all:'Tất cả kênh'})[scope.channel]||scope.channel
  return <div className="page-intro"><div><h1>{title}</h1><p>{subtitle}</p></div><div className="scope-stamp"><span>{meta?.environment === 'API' ? 'Dữ liệu API' : 'Dữ liệu demo'} · {meta?.period?.start || scope.period}{meta?.period?.end ? ` → ${meta.period.end}` : ''}</span><b>{shop} · {channel}</b><small>{meta?.period?.timezone} · Snapshot {meta?.period?.snapshotAt&&new Date(meta.period.snapshotAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}</small></div></div>
}
