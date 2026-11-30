# E9 - Angular monitoring and approval interface

## Objective

Provide an operational interface for governed agent workflows,
execution monitoring, approval decisions and failure inspection.

## Technology

- Angular 21 standalone components.
- Strict TypeScript.
- RxJS asynchronous state management.
- Angular Router.
- SCSS responsive interface.
- Vitest automated component and service tests.
- npm lockfile and reproducible dependency installation.

## Implementation gates

| Stage | Deliverable | Status |
|---|---|---|
| E9.1 | Angular workspace, build, dependency audit and test runner | CLOSED |
| E9.2 | Typed API contracts and HTTP integration | CLOSED |
| E9.3 | Workflow monitoring, execution details and approval interface | OPEN |
| E9.4 | Error handling, accessibility and responsive presentation | OPEN |
| E9.5 | Automated frontend acceptance and formal integration | OPEN |

## Governance boundaries

- PostgreSQL remains the authoritative workflow and admission store.
- The browser is not an authoritative identity provider.
- Client-side validation does not replace server-side authorization.
- Approval decisions must use existing governed backend operations.
- No fabricated operational metrics or successful execution states.
- No credentials or inference API keys embedded in browser bundles.
- Production authentication and endpoint authorization belong to E10.
- Production deployment belongs to E11/E14.
- Existing E8 operational and distributed-consistency limitations remain applicable.

## Acceptance

- Reproducible dependency installation.
- Successful production compilation.
- Typed HTTP contracts matching backend behavior.
- Loading, empty, successful and failed request states.
- Workflow monitoring and approval decision verification.
- Duplicate submission prevention.
- Responsive layout and keyboard accessibility.
- Automated tests with no required failures or skips.
- README and completion-register reconciliation.
- Verified GitHub main integration before E10.
