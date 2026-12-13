import ConversionEvidenceForm from './ConversionEvidenceForm'
import { useEffect, useRef, useState } from 'react'
import { growthService } from '../../services/growthService'
import { Notice } from './GrowthUI'

export default function AttributionAssignment({ order, campaigns = [], onSaved }) {
  const [source, setSource] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [reload, setReload] = useState(0)
  const attempt = useRef(null)
  const revocation = useRef(null)
  const remaining = Math.max(0, 10000 - (source?.assignments?.reduce((sum, item) => sum + item.weightBasisPoints, 0) ?? order.weightBasisPoints ?? 0))
  useEffect(() => {
    let active = true
    growthService.getAttributionEvidence(order.orderId).then(value => { if (active) { setSource(value); setError('') } })
      .catch(reason => { if (active) setError(reason.message) })
    return () => { active = false }
  }, [order.orderId, reload])
  async function revoke(event, item) {
    event.preventDefault()
    const payload = { expectedComputedAt: item.computedAt, reason: String(new FormData(event.currentTarget).get('reason')).trim() }
    const serialized = JSON.stringify({ id: item.id, ...payload })
    if (revocation.current?.payload !== serialized) revocation.current = { payload: serialized, key: crypto.randomUUID() }
    setBusy(true); setError('')
    try { await growthService.revokeAttribution(item.id, payload, revocation.current.key); setSaved(false); setSource(null); setReload(value => value + 1); onSaved?.() }
    catch (reason) { setError(reason.message) } finally { setBusy(false) }
  }
  async function save(event) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const evidence = source.items[Number(form.get('evidence'))]
    if (!evidence || !source.policy.windowDays) return
    const payload = { orderId: order.orderId, campaignId: evidence.campaignId, signalType: 'EVENT', evidenceRef: evidence.eventId, model: source.policy.model, policyVersion: source.policy.version, weightBasisPoints: Number(form.get('weight')), windowDays: source.policy.windowDays }
    const serialized = JSON.stringify(payload)
    if (attempt.current?.payload !== serialized) attempt.current = { payload: serialized, key: crypto.randomUUID() }
    setBusy(true); setError('')
    try {
      await growthService.assignAttribution(payload, attempt.current.key)
      setSaved(true)
      onSaved?.()
    } catch (reason) { setError(reason.message) } finally { setBusy(false) }
  }
  return <section className="growth-attribution-assignment" aria-label="Gán attribution thủ công">
    <h3>Gán attribution có chứng cứ</h3>
    <Notice>Đây là xác nhận thủ công, không tự suy nguồn hoặc xác minh click. Chỉ liệt kê event cùng tiền tệ, đúng nền tảng/campaign và có định danh duy nhất. API kiểm tra event thuộc đúng đơn và nằm trong cửa sổ UTC trước thời điểm đặt đơn gốc.</Notice>
    <ConversionEvidenceForm order={order} campaigns={campaigns} onSaved={() => setReload(value => value + 1)}/>
    {source?.assignments?.map(item => <details key={item.id}><summary>Attribution đang dùng: {item.campaignId} · {item.weightBasisPoints} bp</summary><p>Chứng cứ {item.evidenceRef}. Thu hồi giữ lịch sử và audit, cho phép gán lại bằng nguồn đã kiểm tra.</p><form className="form-grid" onSubmit={event => revoke(event, item)}><label>Lý do thu hồi {item.campaignId}<input name="reason" required maxLength={1000} disabled={busy}/></label><button className="button" disabled={busy}>Thu hồi attribution {item.campaignId}</button></form></details>)}
    {error && <p role="alert">{error}</p>}
    {saved ? <p role="status">Đã lưu attribution. Báo cáo đang được cập nhật; đóng popup để xem kết quả.</p>
      : !source ? <><p role="status">{error ? 'Chưa tải được chứng cứ.' : 'Đang tải chứng cứ…'}</p>{error && <button type="button" className="button" onClick={() => setReload(value => value + 1)}>Tải lại chứng cứ và policy</button>}</>
      : !source.policy.windowDays ? <Notice type="warning">Admin cần cấu hình cửa sổ attribution tại Nguồn trước khi gán.</Notice>
      : remaining === 0 ? <Notice>Order đã có đủ 100% trọng số. Nếu cần sửa chứng cứ, thu hồi gán cũ kèm lý do trước khi gán lại.</Notice>
      : !source.items.length ? <Notice type="warning">Chưa có event hợp lệ đã ingest cho order này. Kiểm tra nguồn conversion, mapping campaign và tiền tệ; không tạo chứng cứ thay thế.</Notice>
      : <form className="form-grid" onSubmit={save}>
        <label>Event / campaign có chứng cứ<select aria-label="Event / campaign có chứng cứ" name="evidence" required disabled={busy} defaultValue=""><option value="" disabled>Chọn event nguồn</option>{source.items.map((item, index) => <option key={`${item.campaignId}/${item.eventId}`} value={index}>{item.eventId} · {item.campaignId} · {item.measurementSource} · {item.occurredAt}</option>)}</select></label>
        <label>Trọng số (basis points, 10000 = 100%)<input name="weight" type="number" min="1" max={remaining} step="1" defaultValue={remaining} required disabled={busy}/></label>
        <p>Policy v{source.policy.version} · {source.policy.model} · {source.policy.windowDays} ngày · còn {remaining} bp</p>
        <label><input type="checkbox" required disabled={busy}/> Tôi đã kiểm tra liên hệ event với order và cửa sổ attribution.</label>
        <div className="action-row"><button className="button button-primary" disabled={busy}>{busy ? 'Đang lưu…' : 'Xác nhận gán attribution'}</button>{error && <button type="button" className="button" disabled={busy} onClick={() => { setSource(null); setReload(value => value + 1) }}>Tải lại chứng cứ và policy</button>}</div>
      </form>}
  </section>
}
