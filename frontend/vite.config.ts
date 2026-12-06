import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5150',
      '/hangfire': 'http://localhost:5150',
      '/health': 'http://localhost:5150'
    }
  },
  build: {
    outDir: '../src/BSS.Api/wwwroot',
    emptyOutDir: true
  }
});
