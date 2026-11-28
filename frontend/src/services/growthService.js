let fixtureRequest
let csrfToken
let sessionRequest
const importCommitKeys = new Map()

const dataMode = import.meta.env.VITE_GROWTH_DATA_MODE || 'api'
const isDemoMode = dataMode === 'demo'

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
    try { return await request('/api/auth/session') }
    catch (error) {
      if (error.status !== 401 || !import.meta.env.DEV) throw error
      if (!csrfToken) {
        const csrf = await fetch('/api/auth/csrf', { credentials: 'same-origin' })
        if (!csrf.ok) throw new Error('Không lấy được CSRF token.', { cause: error })
        csrfToken = (await csrf.json()).requestToken
      }
      await request('/api/auth/demo-login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ account: 'analyst' }) })
      return request('/api/auth/session')
    }
  })().catch(error => { sessionRequest = undefined; throw error })
  return sessionRequest
}

async function loadApiWorkspace(scope) {
  await ensureSession()
  const params = new URLSearchParams({ shopId: scope.shop, channel: scope.channel, from: '2026-11-01', to: '2026-11-16' })
  const [base, report, attribution, imports, exceptions, sources, campaigns] = await Promise.all([
    request('/api/growth/meta'),
    request(`/api/growth/report?${params}`),
    request(`/api/growth/attribution?${params}`),
    request('/api/growth/imports'),
    request('/api/growth/exceptions'),
    request('/api/growth/sources'),
    request('/api/growth/campaign-mappings'),
  ])
  const meta = { ...base.meta, period: { ...base.meta.period, start: '2026-11-01', end: '2026-11-16' } }
  const scopeData = { ...base.scope, period: scope.period, role: base.scope.role }
  const unknownCount = report.rows.filter(row => row.qualityStatus !== 'COMPLETE').length
  return {
    ...base, meta, scope: scopeData, report, attribution, imports, exceptions, sources, campaigns,
    offers: { scenarios: [], costComponents: [], coverageStatus: 'NOT_ENABLED', shouldDeferred: true },
    proposals: { items: [], rules: { ruleVersion: 'NOT_ENABLED' }, statusDefinitions: [], shouldDeferred: true },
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
  async commitImport(batchId, checksum) {
    const idem = importCommitKeys.get(batchId) || crypto.randomUUID()
    importCommitKeys.set(batchId, idem)
    return request(`/api/growth/imports/${encodeURIComponent(batchId)}/commit`, { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idem }, body: JSON.stringify({ expectedChecksum: checksum }) })
  },
  async switchDemoAccount(account) {
    if (!import.meta.env.DEV) throw new Error('Chuyển tài khoản demo chỉ khả dụng trong môi trường phát triển.')
    if (!csrfToken) {
      const csrf = await fetch('/api/auth/csrf', { credentials: 'same-origin' })
      if (!csrf.ok) throw new Error('Không lấy được CSRF token.')
      csrfToken = (await csrf.json()).requestToken
    }
    const result = await request('/api/auth/demo-login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ account }) })
    sessionRequest = Promise.resolve(result)
    return result
  },
  transitionException(caseId, payload) {
    return request(`/api/growth/exceptions/${encodeURIComponent(caseId)}/transition`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  cutover(source, phase, payload) {
    return request(`/api/growth/sources/${encodeURIComponent(source)}/cutover/${phase}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) })
  },
  async exportReport(dataset) {
    await ensureSession()
    const response = await fetch(`/api/growth/exports/${encodeURIComponent(dataset)}`, { credentials: 'same-origin', headers: { Accept: 'text/csv' } })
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
