import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const server = 'http://127.0.0.1:5080'

export default defineConfig({
  plugins: [react()],
  build: {
    // Güvenlik başlığı (CSP) yazı tipi ve betiklerin yalnızca dosyadan yüklenmesine izin verir.
    assetsInlineLimit: 0,
    chunkSizeWarningLimit: 800,
  },
  server: {
    proxy: { '/api': server, '/media': server, '/hub': { target: server, ws: true } },
  },
})
