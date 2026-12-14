import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { VitePWA } from 'vite-plugin-pwa'
import { defineConfig } from 'vitest/config'

// The API has no login, so dev and preview listen on this machine only; phones use Tailscale (`tailscale serve`).
// LATENOT_LAN=1 opens them to the local network.
const host = process.env.LATENOT_LAN === '1' ? true : 'localhost'
// Behind `tailscale serve` the page is https: hot reload needs wss on 443.
const phone = process.env.LATENOT_PHONE === '1'

const apiTarget = process.env.API_PROXY_TARGET ?? 'http://localhost:5042'
// The browser talks only to its own origin ("/api/..."); the server forwards to the API (no CORS).
const proxy = {
  '/api': { target: apiTarget, changeOrigin: true, rewrite: (path: string) => path.replace(/^\/api/, '') },
}

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    VitePWA({
      registerType: 'autoUpdate',
      includeAssets: ['favicon.svg', 'apple-touch-icon.png'],
      manifest: {
        id: '/',
        name: 'LateNot',
        short_name: 'LateNot',
        description: 'When should I leave to arrive on time?',
        lang: 'en',
        categories: ['productivity', 'travel'],
        display: 'standalone',
        orientation: 'portrait',
        start_url: '/',
        scope: '/',
        theme_color: '#FFF8F0',
        background_color: '#FFF8F0',
        icons: [
          { src: 'pwa-192.png', sizes: '192x192', type: 'image/png', purpose: 'any' },
          { src: 'pwa-512.png', sizes: '512x512', type: 'image/png', purpose: 'any' },
          { src: 'pwa-maskable-512.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
        ],
        shortcuts: [{ name: 'Take me there', short_name: 'Route', url: '/route' }],
      },
      workbox: {
        navigateFallback: '/index.html',
        // Mobile data: only the Latin (incl. Polish) fonts.
        globPatterns: ['**/*.{js,css,html,svg,png,ico}', '**/nunito-latin-*.woff2', '**/nunito-latin-ext-*.woff2'],
        // The map library (~300 kB gzipped) is cached on first use, not at install.
        globIgnores: ['**/maplibre-gl-*.{js,mjs}', '**/RouteMap-*.{js,css}'],
        runtimeCaching: [
          {
            // Hashed file names never change, so a cached copy is always right.
            urlPattern: ({ url, sameOrigin }) => sameOrigin && /\/assets\/(maplibre-gl|RouteMap)-.*\.(m?js|css)$/.test(url.pathname),
            handler: 'CacheFirst',
            options: { cacheName: 'map-code', expiration: { maxEntries: 6 } },
          },
          {
            // Map style and tiles (OpenFreeMap): kept for a month.
            urlPattern: ({ url }) => url.hostname === 'tiles.openfreemap.org',
            handler: 'CacheFirst',
            options: {
              cacheName: 'map-tiles',
              expiration: { maxEntries: 400, maxAgeSeconds: 60 * 60 * 24 * 30 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
          {
            // GETs are cached for offline use; the health check never is, or "offline" would look like "connected".
            urlPattern: ({ url }) => url.pathname.startsWith('/api/') && url.pathname !== '/api/health',
            handler: 'NetworkFirst',
            options: { cacheName: 'api', networkTimeoutSeconds: 4, expiration: { maxEntries: 60, maxAgeSeconds: 60 * 60 * 24 } },
          },
        ],
      },
    }),
  ],
  server: {
    host,
    port: 5173,
    allowedHosts: ['.ts.net'],
    proxy,
    ...(phone ? { hmr: { protocol: 'wss', clientPort: 443 } } : {}),
  },
  preview: { host, port: 4173, allowedHosts: ['.ts.net'], proxy },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: './src/test/setup.ts',
  },
})
