let fixtureRequest
const requiredSections = ['meta', 'navigation', 'dimensions', 'report', 'attribution', 'offers', 'proposals', 'imports', 'exceptions', 'sources', 'exports', 'contracts']

async function fetchFixture() {
  const response = await fetch('/mockDatabase.json', { headers: { Accept: 'application/json' } })
  if (!response.ok) throw new Error(`Không tải được fixture Growth (${response.status})`)
  const data = await response.json()
  const missing = requiredSections.filter(section => data?.[section] == null)
  if (missing.length) throw new Error(`Fixture thiếu các phần: ${missing.join(', ')}`)
  if (data.meta.schemaVersion !== 2 || !Array.isArray(data.navigation) || !Array.isArray(data.report.rows)) throw new Error('Phiên bản hoặc cấu trúc fixture Growth không hợp lệ')
  return data
}

export const growthService = {
  getFixture() { fixtureRequest ??= fetchFixture().catch(error => { fixtureRequest = undefined; throw error }); return fixtureRequest },
  clearCache() { fixtureRequest = undefined },
}
