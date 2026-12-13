import { useEffect, useState } from 'react'
import { growthService } from '../../services/growthService'
import { Notice, Panel, Table } from './GrowthUI'

const fields = [['minimumSpendMinor', 'Chi tiêu tối thiểu (VND)'], ['minimumSampleSize', 'Số mẫu tối thiểu'], ['attributionWindowDays', 'Cửa sổ attribution (ngày)']]
const initial = policy => Object.fromEntries(fields.map(([key]) => [key, policy[key] == null ? '' : String(policy[key])]))
export default function PolicySettings({ role, onSaved }) {
  const [policy, setPolicy] = useState(null), [form, setForm] = useState({}), [reason, setReason] = useState('')
  const [error, setError] = useState(''), [notice, setNotice] = useState(''), [busy, setBusy] = useState(false)
  const canEdit = role === 'Admin'
  useEffect(() => { let active = true; growthService.getPolicy().then(value => { if (active) { setPolicy(value); setForm(initial(value)) } }).catch(error => { if (active) setError(error.message) }); return () => { active = false } }, [])
  async function reload() {
    setBusy(true); setError(''); setNotice('')
    try { const value = await growthService.getPolicy(); setPolicy(value); setForm(initial(value)) } catch (error) { setError(error.message) } finally { setBusy(false) }
  }
  async function save(event) {
    event.preventDefault(); if (!policy || busy) return
    setError(''); setNotice('')
    const values = Object.fromEntries(fields.map(([key]) => [key, form[key] === '' ? null : Number(form[key])]))
    if (Object.values(values).some(value => value != null && (!Number.isSafeInteger(value) || value <= 0))) { setError('Ngưỡng phải là số nguyên dương an toàn hoặc để trống.'); return }
    setBusy(true)
    try { const updated = await growthService.savePolicy({ ...values, expectedVersion: policy.version, reason }); setPolicy(updated); setForm(initial(updated)); setReason(''); setNotice('Đã lưu cấu hình có phiên bản. Đề xuất cũ giữ bằng chứng gốc; cần đánh giá mới nếu policy thay đổi.'); onSaved?.() } catch (error) { setError(error.message) } finally { setBusy(false) }
  }
  return <><Panel title="Ngưỡng đánh giá và attribution" description="Áp dụng cho pháp nhân/shop/kênh của tài khoản. Để trống khi chưa có chính sách; không tự lấy ngưỡng kinh doanh mặc định." action={<button className="button" disabled={busy} onClick={reload}>Tải lại cấu hình</button>}>
    {error && <div role="alert" className="evidence-list"><Notice type="warning">{error}</Notice></div>}
    {!policy && !error && <p role="status" className="evidence-list">Đang tải cấu hình…</p>}
    {policy && <form onSubmit={save}>
      <div className="form-grid">{fields.map(([key, label]) => <label key={key}>{label}<input type="number" min="1" step="1" max={key === 'attributionWindowDays' ? 365 : key === 'minimumSampleSize' ? 1000000 : Number.MAX_SAFE_INTEGER} value={form[key] ?? ''} disabled={!canEdit || busy} onChange={event => setForm({ ...form, [key]: event.target.value })} placeholder="Chưa cấu hình" /></label>)}<label>Mô hình attribution<input value={policy.attributionModel} disabled /></label>{canEdit && <label className="field-wide">Lý do thay đổi cấu hình<textarea value={reason} required maxLength={1000} disabled={busy} onChange={event => setReason(event.target.value)} /></label>}</div>
      <div className="scenario-result"><span>Phiên bản: {policy.version}{policy.updatedBy ? ` · ${policy.updatedBy} · ${new Date(policy.updatedAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}` : ' · chưa có cấu hình lưu trong DB'}</span>{canEdit && <button className="button button-primary" disabled={busy || !reason.trim()}>{busy ? 'Đang lưu…' : 'Lưu cấu hình Growth'}</button>}</div>
    </form>}
    {notice && <div role="status" className="evidence-list"><Notice>{notice}</Notice></div>}
    <div className="evidence-list"><Notice>Mẫu đánh giá lấy từ 30 ngày gần nhất. Cấu hình cửa sổ chỉ áp dụng cho gán có event evidence và version phù hợp; chưa tự chạy attribution hay gửi lệnh Ads.</Notice></div>
  </Panel><Panel title="Nguồn CSV và API" description="Đây là các đường nạp dữ liệu đã hỗ trợ; connector production vẫn cần cấu hình và nghiệm thu riêng."><Table columns={[{ key:'source',label:'Nguồn' },{ key:'input',label:'Cách cấp dữ liệu' },{ key:'guard',label:'Điều kiện' }]} rows={[
    { id:'ads',source:'Ads / booking / live',input:'CSV: TIKTOK_ADS, META_ADS, SHOPEE_ADS',guard:'Import preview → commit; khóa writer theo authority' },
    { id:'oms',source:'Kết quả đơn OMS',input:'CSV OMS_ORDERS hoặc internal H07',guard:'Scope hợp lệ, source revision, chống trùng' },
    { id:'refund',source:'Kết quả hoàn',input:'Internal H12',guard:'Integration principal OMS được cấp nguồn' },
    { id:'finance',source:'Chi phí / quyết toán',input:'CSV FINANCE_INCOME hoặc internal H13',guard:'Integration principal Finance, không gộp nhiều tiền tệ' },
  ]}/></Panel></>
}
