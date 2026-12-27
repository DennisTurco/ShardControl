import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'

// In sviluppo il servizio gira su 127.0.0.1:47821 e scrive il token locale in .shardcontrol-dev/ui-token.
// Il proxy lo aggiunge a ogni richiesta /api, così l'interfaccia non lo gestisce mai (come fa l'app nella barra su Windows).
const SERVICE = process.env.SHARD_CONTROL_SERVICE ?? 'http://127.0.0.1:47821'
const TOKEN_FILE = process.env.SHARD_CONTROL_TOKEN_FILE ?? resolve(__dirname, '../../.shardcontrol-dev/ui-token')

const readToken = () => (existsSync(TOKEN_FILE) ? readFileSync(TOKEN_FILE, 'utf8').trim() : '')

export default defineConfig({
  plugins: [react()],
  build: {
    // il servizio serve l'interfaccia compilata dalla sua cartella wwwroot
    outDir: resolve(__dirname, '../ShardControl.Service/wwwroot'),
    emptyOutDir: true,
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': {
        target: SERVICE,
        changeOrigin: true,
        configure: (proxy) => {
          proxy.on('proxyReq', (req) => req.setHeader('X-ShardControl-Token', readToken()))
        },
      },
    },
  },
})
