import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// In development Vite serves the SPA and proxies /api to ASP.NET Core.
// In production `npm run build` output is published into the API's wwwroot.
const apiTarget = process.env.API_URL || 'http://localhost:5000';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: apiTarget, changeOrigin: false },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: false,
    chunkSizeWarningLimit: 900,
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: './src/test/setup.js',
  },
});
