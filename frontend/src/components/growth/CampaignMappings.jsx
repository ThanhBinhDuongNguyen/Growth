import { useState } from 'react'
import { growthService } from '../../services/growthService'
import { Notice, Panel, Table } from './GrowthUI'

export default function CampaignMappings({ data }) {
  const [items, setItems] = useState(data.campaigns?.items || [])
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const canEdit = ['Growth Analyst', 'Admin'].includes(data.scope.role)
  async function save(event) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const fields = Object.fromEntries(['platform', 'accountId', 'externalId', 'name'].map(key => [key, String(form.get(key) || '').trim()]))
    const previous = items.find(item => item.platform === fields.platform && item.accountId === fields.accountId && item.externalId === fields.externalId)
    setBusy(true); setMessage('')
    try {
      const result = await growthService.saveCampaignMapping({ ...fields, expectedVersion: previous?.version })
      setItems(current => [result, ...current.filter(item => !(item.platform === result.platform && item.accountId === result.accountId && item.externalId === result.externalId))])
      setMessage('Đã lưu mapping. Mapping chỉ định danh campaign; không tự gán doanh thu hay thay đổi dữ liệu nguồn.')
    } catch (error) { setMessage(error.message) } finally { setBusy(false) }
  }
  return <Panel title="Định danh campaign" description="Khóa gồm nền tảng, tài khoản quảng cáo và mã campaign nguồn. Tên chỉ dùng để hiển thị.">
    {canEdit && <form className="form-grid" onSubmit={save}>
      <label>Nền tảng<input name="platform" maxLength={80} required placeholder="TIKTOK" /></label>
      <label>Tài khoản quảng cáo<input name="accountId" maxLength={160} required /></label>
      <label>Mã campaign nguồn<input name="externalId" maxLength={160} required /></label>
      <label>Tên campaign<input name="name" maxLength={160} required /></label>
      <button className="button button-primary" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu mapping campaign'}</button>
    </form>}
    {message && <div role="status"><Notice>{message}</Notice></div>}
    <Table columns={[{ key:'platform',label:'Nền tảng' },{ key:'accountId',label:'Tài khoản' },{ key:'externalId',label:'Mã campaign' },{ key:'name',label:'Tên' },{ key:'version',label:'Phiên bản' }]} rows={items} />
  </Panel>
}
