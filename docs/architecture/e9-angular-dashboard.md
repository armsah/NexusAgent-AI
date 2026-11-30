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
| E9.3 | Workflow monitoring, execution details and approval interface | CLOSED |
| E9.4 | Error handling, accessibility and responsive presentation | CLOSED |
| E9.5 | Automated frontend acceptance and formal integration | CLOSED |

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

## Formal local-scope closure

E9.1 through E9.5 are closed for the local development dashboard.

Verified capabilities:
- Angular standalone application and typed HTTP integration.
- Workflow creation, inspection and polling.
- Development-only governed approval discovery and decisions.
- Durable execution inspection and cancellation.
- Responsive layout, accessibility and error handling.
- Four-language regression and targeted HTTP acceptance.
- Scoped historical PostgreSQL synthetic-data cleanup.

Verified test inventory:
- C#: 408
- Python: 151
- Java: 338
- Angular: 57
- Playwright: 16
- Total: 970 distinct verified tests.

The original 968-test regression was supplemented by two independently
passing Kestrel/PostgreSQL integration tests. A single combined 970-test
regression run is not claimed.

Remaining limitations and downstream gates:
- E10: production authentication and trusted caller/approver binding.
- E13: dependency security automation and compatible remediation.
- E15: integrated operational acceptance and failure/recovery validation.
- Active inference interruption is not established by cancellation fixtures.
- A dedicated stable-selection browser test has not been established.
- Browser acceptance requires a newly provisioned workflow fixture.
- Historical Kafka broker and cross-system cleanup are not established.
- Sixteen moderate development dependency findings remain.
- Production dependency findings: zero at the recorded assessment.
- Production release and cloud deployment are not authorized.
