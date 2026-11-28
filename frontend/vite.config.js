import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  optimizeDeps: { include: ['d3-sankey'] },
  server: { port: 3215, strictPort: true, proxy: { '/api': 'http://localhost:5115', '/internal': 'http://localhost:5115' } },
})
