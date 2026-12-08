# NexusAgent Dashboard

Angular dashboard for monitoring governed agent execution, workflow status and human approval decisions.

## Local development

```powershell
npm ci
npm start
```

Open `http://localhost:4200`.

The development server proxies API requests to `http://127.0.0.1:5212`. Start the NexusAgent API and its required local dependencies before using live workflow operations.

## Build and test

```powershell
npm run build
npm test -- --watch=false
npm run test:e2e
```

Unit tests use Vitest. Browser tests use Playwright and may require the local API, database and test fixtures.

Install Chromium if required:

```powershell
npx playwright install chromium
```

## Engineering documentation

- [System architecture](../../docs/architecture/architecture.md)
- [Dashboard architecture](../../docs/architecture/e9-angular-dashboard.md)
- [Repository overview](../../README.md)

The dashboard is a local engineering demonstration. Production authentication and deployment readiness are tracked separately.
