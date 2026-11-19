export const money = (minor, currency = 'VND') => minor == null ? 'Chưa có dữ liệu' : new Intl.NumberFormat('vi-VN', { style: 'currency', currency, maximumFractionDigits: 0 }).format(minor / (currency === 'VND' ? 1 : 100))
export const number = value => value == null ? '—' : new Intl.NumberFormat('vi-VN').format(value)
