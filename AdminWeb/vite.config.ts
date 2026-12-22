import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

export default defineConfig({
  base: '/admin/',
  plugins: [vue()],
  server: {
    host: '127.0.0.1',
    port: 47212,
    strictPort: true,
    proxy: {
      '/api/admin/': {
        target: 'http://127.0.0.1:47210',
        changeOrigin: true,
        configure(proxy) {
          proxy.on('proxyReq', (forward, req) => {
            if (req.headers.origin === 'http://127.0.0.1:47212')
              forward.setHeader('origin', 'http://127.0.0.1:47210')
          })
        }
      }
    }
  },
  build: { target: 'es2022', sourcemap: false }
})
