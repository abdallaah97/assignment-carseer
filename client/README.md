# Carseer client

Angular 22 frontend (standalone components, signals, zoneless). Talks only to this app's own API at
`/api` — never to NHTSA directly. See the [root README](../README.md) for running the full stack,
caching, and environments.

```bash
npm install
npm start                  # dev server → http://localhost:4200, proxies /api to http://localhost:5158
npm test                   # Vitest component tests
npm run build              # production bundle → dist/
npm run build:staging      # staging bundle
```

`npm start` needs the API running (`dotnet run --project ../src/Carseer.Api`); the proxy target lives in
[`proxy.conf.json`](proxy.conf.json).

Build configurations swap `src/environments/environment.ts` for `environment.staging.ts` /
`environment.production.ts` via `fileReplacements` in [`angular.json`](angular.json). A plain
`dotnet publish` of the API builds this app and serves it from the same origin, so there's no separate
frontend deploy.
