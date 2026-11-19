import { createSlice } from '@reduxjs/toolkit'

const dashboardSlice = createSlice({
  name: 'dashboard',
  initialState: { activeReport: 'Overview', attribution: 'Last touch', period: 'Last 30 days', frequency: 'Daily' },
  reducers: {
    setActiveReport: (state, action) => { state.activeReport = action.payload },
    setAttribution: (state, action) => { state.attribution = action.payload },
    setPeriod: (state, action) => { state.period = action.payload },
    setFrequency: (state, action) => { state.frequency = action.payload },
  },
})

export const { setActiveReport, setAttribution, setFrequency, setPeriod } = dashboardSlice.actions
export default dashboardSlice.reducer
