export const numericValue = (value) => {
  const normalized = value.toLowerCase().replaceAll(',', '').trim()
  const multiplier = normalized.endsWith('k') ? 1000 : 1
  return Number.parseFloat(normalized) * multiplier
}
