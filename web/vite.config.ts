import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The portal talks to the management API of a running SiNan host. During
// development the requests are proxied so that the browser stays on one origin.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.SINAN_API ?? 'http://127.0.0.1:5080',
        changeOrigin: true
      },
      '/health': {
        target: process.env.SINAN_API ?? 'http://127.0.0.1:5080',
        changeOrigin: true
      }
    }
  },
  preview: {
    port: 4173,
    proxy: {
      '/api': {
        target: process.env.SINAN_API ?? 'http://127.0.0.1:5080',
        changeOrigin: true
      },
      '/health': {
        target: process.env.SINAN_API ?? 'http://127.0.0.1:5080',
        changeOrigin: true
      }
    }
  },
  build: {
    outDir: 'dist',
    sourcemap: false,
    chunkSizeWarningLimit: 1500
  }
});
