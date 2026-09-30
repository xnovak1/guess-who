// Dev-server proxy: forwards /api to the backend so the browser only ever talks to one origin,
// like in production where nginx does the same. Aspire injects the backend URL via service discovery.
const target =
  process.env['services__backend__http__0'] ?? process.env['BACKEND_URL'] ?? 'http://localhost:5180';

export default {
  '/api': {
    target,
    secure: false,
    changeOrigin: false,
    logLevel: 'warn',
  },
};
