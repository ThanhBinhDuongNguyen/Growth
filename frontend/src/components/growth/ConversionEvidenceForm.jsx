import { useRef, useState } from 'react'
import { growthService } from '../../services/growthService'
import { Notice } from './GrowthUI'

export default function ConversionEvidenceForm({ order, campaigns, onSaved }) {
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const attempt = useRef(null)
  async function save(event) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const mapping = campaigns[Number(form.get('mapping'))]
    if (!mapping) return
    setError(''); setMessage('')
    if (!Number.isFinite(new Date(String(form.get('eventAt'))).getTime()) || !Number.isFinite(new Date(String(form.get('orderAt'))).getTime())) { setError('Thời điểm nguồn không hợp lệ.'); return }
    const payload = { platform: mapping.platform, measurementSource: 'MANUAL_SOURCE', eventId: String(form.get('eventId')).trim(), campaignId: mapping.externalId, valueMinor: null, currency: order.currency, occurredAt: new Date(String(form.get('eventAt'))).toISOString(), clickId: String(form.get('clickId') || '').trim() || null, orderId: order.orderId, orderOccurredAt: new Date(String(form.get('orderAt'))).toISOString(), sourceReference: String(form.get('source')).trim() }
    const serialized = JSON.stringify(payload)
    if (attempt.current?.payload !== serialized) attempt.current = { payload: serialized, key: crypto.randomUUID() }
    setBusy(true); setError(''); setMessage('')
    try { await growthService.ingestConversion(payload, attempt.current.key); setMessage('Đã lưu chứng cứ nguồn. Chọn event bên dưới để gán attribution.'); onSaved() }
    catch (reason) { setError(reason.message) } finally { setBusy(false) }
  }
  return <details className="growth-attribution-assignment"><summary>Ghi nhận chứng cứ event cho đơn</summary>
    <Notice>Nhập từ file/tài liệu nguồn. Thời điểm event là tương tác nguồn; thời điểm đặt đơn gốc phải trước hoặc bằng snapshot OMS. Giờ máy được chuyển sang UTC. Dữ liệu này là khai báo nguồn local, không xác minh với nền tảng quảng cáo.</Notice>
    {!campaigns.length ? <p>Cần tạo mapping campaign trước khi ghi nhận chứng cứ.</p> : <form className="form-grid" onSubmit={save}>
      <label>Mã event nguồn<input name="eventId" required maxLength={200} disabled={busy}/></label>
      <label>Campaign nguồn<select name="mapping" aria-label="Campaign nguồn" required disabled={busy} defaultValue=""><option disabled value="">Chọn mapping</option>{campaigns.map((item,index)=><option key={`${item.platform}/${item.accountId}/${item.externalId}`} value={index}>{item.platform} · {item.externalId} · {item.name}</option>)}</select></label>
      <label>Thời điểm event nguồn<input name="eventAt" type="datetime-local" required disabled={busy}/></label>
      <label>Thời điểm đặt đơn gốc<input name="orderAt" type="datetime-local" required disabled={busy}/></label>
      <label>Tham chiếu chứng từ nguồn<input name="source" required maxLength={1000} disabled={busy}/></label>
      <label>Click ID (nếu có)<input name="clickId" maxLength={200} disabled={busy}/></label>
      {error && <p role="alert">{error}</p>}{message && <p role="status">{message}</p>}
      <button className="button" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu chứng cứ event'}</button>
    </form>}
  </details>
}
