const { env } = require('process');

// dev: ng serve (4200) forwards the backend paths, so the app talks to its own origin, as in production (the auth
// cookie lives on 4200, the OIDC redirect URI is http://localhost:4200/signin-oidc). The Host header is kept
// (no changeOrigin), so the backend builds its redirects for 4200.
const target = env.ASPNETCORE_HTTPS_PORT
  ? `https://localhost:${env.ASPNETCORE_HTTPS_PORT}`
  : env.ASPNETCORE_URLS
    ? env.ASPNETCORE_URLS.split(';')[0]
    : 'http://localhost:5032';

const PROXY_CONFIG = [
  {
    // API, sign-in/out endpoints and the OIDC callbacks, swagger
    context: ['/api', '/auth', '/signin-oidc', '/signout-callback-oidc', '/swagger'],
    target: target,
    secure: false,
  },
  {
    // SignalR (negotiate + WebSockets); no proxy timeout: the connections are long-lived
    context: ['/alerts-hub', '/scan-on-demand-hub'],
    target: target,
    secure: false,
    ws: true,
  },
];

module.exports = PROXY_CONFIG;
