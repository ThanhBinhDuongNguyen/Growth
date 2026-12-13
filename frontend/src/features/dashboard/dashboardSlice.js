import { createSlice } from '@reduxjs/toolkit'

const dashboardSlice = createSlice({
  name: 'dashboard',
  initialState: { activeReport: (typeof window !== 'undefined' && ['report','attribution','offers','proposals','imports','exceptions','sources','exports'].includes(new URLSearchParams(window.location.search).get('screen'))) ? new URLSearchParams(window.location.search).get('screen') : 'report', period: '2026-11', shop: 'SHOP-DEMO', channel: 'TIKTOK', role: 'Growth Analyst' },
  reducers: {
    setActiveReport: (state, action) => { state.activeReport = action.payload },
    setPeriod: (state, action) => { state.period = action.payload },
    setShop: (state, action) => { state.shop = action.payload },
    setChannel: (state, action) => { state.channel = action.payload },
    setRole: (state, action) => { state.role = action.payload },
  },
})

export const { setActiveReport, setPeriod, setShop, setChannel, setRole } = dashboardSlice.actions
export default dashboardSlice.reducer
