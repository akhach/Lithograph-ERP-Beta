import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

const backend = process.env.LITHOGRAPH_API_PROXY ?? 'http://localhost:5180';

export default defineConfig({
  plugins: [react()],
  ...(process.env.LITHOGRAPH_RELEASE_BUILD === '1'
    ? { envDir: false as const, build: { license: { fileName: '.vite/release-licenses.md' } } }
    : {}),
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': backend,
      '/health': backend,
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test/setup.ts',
  },
});
