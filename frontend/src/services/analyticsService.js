import { breakdowns, insights, metrics, trendData, visitors } from '../data/dashboardData'

// ponytail: mock contract until the backend endpoint is available.
export const analyticsService = { getOverview: async () => ({ metrics, trendData, insights, breakdowns, visitors }) }
