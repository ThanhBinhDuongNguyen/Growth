import {accessCan,accessCanWrite} from '../access/AccessShell'
let fixtureRequest
let csrfToken
let sessionRequest
const importCommitKeys = new Map()

const dataMode = import.meta.env.VITE_GROWTH_DATA_MODE || 'api'
const isDemoMode = dataMode === 'demo'
export const demoLoginEnabled = false

async function request(path, options = {}) {
  const method = (options.method || 'GET').toUpperCase()
  const headers = new Headers(options.headers || {})
  headers.set('Accept', 'application/json')
  if (method !== 'GET' && method !== 'HEAD' && method !== 'OPTIONS') {
    if (!csrfToken) {
      const csrf = await fetch('/api/auth/csrf', { credentials: 'same-origin' })
      if (!csrf.ok) throw new Error('Không lấy được CSRF token.')
      csrfToken = (await csrf.json()).requestToken
    }
    headers.set('X-CSRF-TOKEN', csrfToken)
  }
  const response = await fetch(path, { ...options, method, headers, credentials: 'same-origin' })
  if (response.status === 401) window.dispatchEvent(new Event('growth-session-expired'))
  if (response.status === 401) throw Object.assign(new Error('Phiên đăng nhập hết hạn hoặc chưa đăng nhập.'), { status: 401 })
  if (!response.ok) {
    let problem
    try { problem = await response.json() } catch { /* response may be empty */ }
    throw Object.assign(new Error(problem?.detail || problem?.message || problem?.title || `Yêu cầu Growth thất bại (${response.status}).`), { status: response.status, code: problem?.code })
  }
  if (response.status === 204) return null
  return response.headers.get('content-type')?.includes('application/json') ? response.json() : response
}

async function ensureSession() {
  if (!sessionRequest) sessionRequest = (async () => {
    return request('/api/auth/session')
  })().catch(error => { sessionRequest = undefined; throw error })
  return sessionRequest
}

async function loginDemoAccount(account) {
  const result = await request('/api/auth/demo-login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ account }) })
  csrfToken = undefined
  return result
}

async function loadApiWorkspace(scope) {
  const session = await ensureSession()
  const end = new Date()
  const start = new Date(end)
  start.setUTCDate(start.getUTCDate() - 29)
  const from = scope.period === '2026-11' ? '2026-11-01' : start.toISOString().slice(0, 10)
  const to = scope.period === '2026-11' ? '2026-11-16' : end.toISOString().slice(0, 10)
  const shopId = session.scope.shopIds?.[0] ?? session.scope.shopId
  const channel = session.scope.channels?.[0] ?? session.scope.channel
  const params = new URLSearchParams({ shopId, channel, from, to })
  const [base, report, attribution, imports, exceptions, sources, campaigns, offers, proposals] = await Promise.all([
    request('/api/growth/meta'),
    accessCan('report')?request(`/api/growth/report?${params}`):Promise.resolve({rows:[]}),
    accessCan('attribution')?request(`/api/growth/attribution?${params}`):Promise.resolve({rows:[],policy:{}}),
    accessCan('imports')?request('/api/growth/imports'):Promise.resolve({batches:[]}),
    accessCan('exceptions')?request('/api/growth/exceptions'):Promise.resolve({cases:[]}),
    accessCan('sources')?request('/api/growth/sources'):Promise.resolve({sources:[]}),
    accessCan('attribution')?request('/api/growth/campaign-mappings'):Promise.resolve({items:[]}),
    accessCan('offers')?request('/api/growth/offer-scenarios'):Promise.resolve({items:[]}),
    accessCan('proposals')?request('/api/growth/optimization-proposals'):Promise.resolve({items:[]}),
  ])
  const meta = { ...base.meta, period: { ...base.meta.period, start: from, end: to } }
  const scopeData = { ...base.scope, period: scope.period, role: accessCanWrite()?base.scope.role:"Read only" }
  const unknownCount = report.rows.filter(row => row.qualityStatus !== 'COMPLETE').length
  return {
    ...base, meta, scope: scopeData, report, attribution, imports, exceptions, sources, campaigns,
    offers,
    proposals,
    exports: { timezone: 'UTC', snapshotAt: meta.period.snapshotAt, definitionVersion: meta.definitionVersion, unknownCount, scope: meta.scope, formats: ['CSV'] },
  }
}

async function fetchFixture() {
  const response = await fetch('/mockDatabase.json', { headers: { Accept: 'application/json' } })
  if (!response.ok) throw new Error(`Không tải được fixture Growth (${response.status})`)
  const data = await response.json()
  const required = ['meta', 'navigation', 'dimensions', 'report', 'attribution', 'offers', 'proposals', 'imports', 'exceptions', 'sources', 'exports', 'contracts']
  const missing = required.filter(section => data?.[section] == null)
  if (missing.length) throw new Error(`Fixture thiếu các phần: ${missing.join(', ')}`)
  if (data.meta.schemaVersion !== 2 || !Array.isArray(data.navigation) || !Array.isArray(data.report.rows)) throw new Error('Phiên bản hoặc cấu trúc fixture Growth không hợp lệ')
  return data
}

export const growthService = {
  mode: isDemoMode ? 'demo' : 'api',
  getWorkspace(scope) {
    if (isDemoMode) {
      fixtureRequest ??= fetchFixture().catch(error => { fixtureRequest = undefined; throw error })
      return fixtureRequest
    }
    return loadApiWorkspace(scope)
  },
  async previewImport(file, source) {
    const form = new FormData()
    form.append('file', file)
    form.append('source', source)
    return request('/api/growth/imports/preview', { method: 'POST', body: form })
  },
  getImportRows(batchId) {
    return request(`/api/growth/imports/${encodeURIComponent(batchId)}/rows`)
  },
  async commitImport(batchId, checksum) {
    const idem = importCommitKeys.get(batchId) || crypto.randomUUID()
    importCommitKeys.set(batchId, idem)
    return request(`/api/growth/imports/${encodeURIComponent(batchId)}/commit`, { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idem }, body: JSON.stringify({ expectedChecksum: checksum }) })
  },
  async switchDemoAccount(account) {
    if (!demoLoginEnabled) throw new Error('Chuyển tài khoản demo chỉ khả dụng trong môi trường phát triển.')
    const result = await loginDemoAccount(account)
    sessionRequest = Promise.resolve(result)
    return result
  },
  async login(username, password) {
    await request('/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ username, password }) })
    csrfToken = undefined
    sessionRequest = undefined
  },
  transitionException(caseId, payload) {
    return request(`/api/growth/exceptions/${encodeURIComponent(caseId)}/transition`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  cutover(source, phase, payload) {
    return request(`/api/growth/sources/${encodeURIComponent(source)}/cutover/${phase}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  ingestConversion(payload, key) {
    return request('/api/growth/conversions/ingest', { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key }, body: JSON.stringify(payload) })
  },
  getAttributionEvidence(orderId) {
    return request(`/api/growth/attribution/evidence?${new URLSearchParams({ orderId })}`)
  },
  assignAttribution(payload, key) {
    return request('/api/growth/attribution/assign', { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key }, body: JSON.stringify(payload) })
  },
  revokeAttribution(id, payload, key) { return request(`/api/growth/attribution/${id}/revoke`, { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key }, body: JSON.stringify(payload) }) },
  getAdvertising() { return request('/api/growth/advertising') },
  saveAdvertising(kind, reference, payload) { return request(`/api/growth/advertising/${kind}/${encodeURIComponent(reference)}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) }) },
  checkAdvertising(payload) { return request('/api/growth/advertising/payload-check', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) }) },
  getPolicy() { return request('/api/growth/policy') },
  savePolicy(payload) { return request('/api/growth/policy', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) }) },
  saveCampaignMapping(payload) {
    return request('/api/growth/campaign-mappings', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  createOfferScenario(payload) {
    return request('/api/growth/offer-scenarios', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  createProposal(payload) {
    return request('/api/growth/optimization-proposals', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  transitionProposal(proposalId, payload) {
    return request(`/api/growth/optimization-proposals/${encodeURIComponent(proposalId)}/transition`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  async logout() {
    await request('/api/auth/logout', { method: 'POST' })
    this.clearCache()
    window.location.reload()
  },
  async exportReport(dataset, filters = {}) {
    await ensureSession()
    const response = await fetch(`/api/growth/exports/${encodeURIComponent(dataset)}?${new URLSearchParams(filters)}`, { credentials: 'same-origin', headers: { Accept: 'text/csv' } })
    if (!response.ok) {
      const problem = await response.json().catch(() => ({}))
      throw new Error(problem.detail || problem.message || `Xuất dữ liệu thất bại (${response.status}).`)
    }
    return response.blob()
  },
  async getFixture() {
    return this.getWorkspace({ shop: 'SHOP-DEMO', channel: 'TIKTOK', period: '2026-11' })
  },
  clearCache() { fixtureRequest = undefined; sessionRequest = undefined; csrfToken = undefined },
}
