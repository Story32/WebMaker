import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Under udvikling kører API'et på http://localhost:5012 (dotnet run).
// "npm run build" lægger appen i backendens wwwroot, så alt kører fra én server i produktion.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5012',
      '/s/': 'http://localhost:5012',
    },
  },
  build: {
    outDir: '../backend/WebMaker.Api/wwwroot',
    emptyOutDir: true,
  },
})
