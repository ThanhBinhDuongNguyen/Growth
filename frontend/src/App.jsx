import { LazyMotion, domAnimation, MotionConfig } from 'motion/react'
import LocalAuthGate from "./LocalAuthGate";
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import DashboardPage from './pages/DashboardPage'

function App() {
  return <MotionConfig reducedMotion="user"><LazyMotion features={domAnimation}><BrowserRouter><Routes><Route path="/" element={<LocalAuthGate><DashboardPage /></LocalAuthGate>} /><Route path="*" element={<Navigate to="/" replace />} /></Routes></BrowserRouter></LazyMotion></MotionConfig>
}

export default App
