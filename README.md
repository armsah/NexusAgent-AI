# NexusAgent AI

## What problem is solved?

Enterprise AI assistants must retrieve relevant information without crossing tenant boundaries, justify answers with verifiable evidence, and prevent autonomous actions from bypassing organizational policy. NexusAgent AI demonstrates governed agentic RAG with explicit authorization, grounded responses, bounded workflows, and human approval for sensitive operations.

## What is the architecture?

NexusAgent AI uses .NET 10, PostgreSQL 17, and pgvector. Its layered architecture separates API delivery, application orchestration, domain rules, infrastructure integrations, and background processing. The system combines document ingestion, hybrid retrieval, grounded-answer generation, policy evaluation, and durable workflow execution. The following diagram represents the target Microsoft Azure architecture, not an already deployed environment.

![Target Azure architecture](docs/images/target-azure-architecture.png)

## What senior engineering problems were solved?

[Mandatory completion register](docs/architecture/completion-register.md).


**E2 - Offline AI inference:** Python/FastAPI and Ollama provide local
generation, grounded answers and 1536-dimensional semantic embeddings
through C# REST adapters without requiring Azure inference services.

Validated 19 Python tests, the existing 250-test .NET regression suite,
and live C#-Python-Ollama communication.
See [E2 architecture and local setup](docs/architecture/e2-offline-llm.md).


**E1 - Governed agent harness:** Typed execution contracts, bounded retries,
cooperative cancellation, workflow ownership verification, deny-by-default
authorization, scoped dependency injection and execution telemetry.

Validated **250 automated tests** across unit, architecture and integration
suites. See [E1 architecture documentation](docs/architecture/e1-agent-harness.md).


Validated 231 regression tests and PostgreSQL outbox isolation, including initialization-failure cleanup.

The implementation addresses tenant isolation, evidence-backed answer verification, prompt-injection defenses, transactional outbox reliability, durable workflow state, bounded execution, and approval-controlled actions. Production and Staging do not expose development-identity business endpoints, while database-readiness failures return HTTP 503 without leaking connection details. The final Release build passed all 231 automated tests: 117 unit, 3 architecture, and 111 integration.

![End-to-end governed workflow](docs/images/end-to-end-workflow.png)

**E3 - Governed multi-agent orchestration:** Supervisor, Policy,
Knowledge and Verifier agents execute through a bounded coordinator
with workflow ownership checks, hybrid PostgreSQL retrieval,
local Ollama inference and independent extractive citation verification.

See [E3 architecture and acceptance](docs/architecture/e3-multi-agent-orchestration.md).

**E4 - Durable agent execution:** PostgreSQL-backed agent memory,
bounded planning, transactional checkpoints, resumable execution,
lease fencing, idempotency, cancellation, evidence replay verification
and durable human approvals. Cumulative test coverage: 342 passing tests.
Outstanding verification is tracked in the completion register.

See [E4 architecture and acceptance evidence](docs/architecture/e4-durable-agent-execution.md).

**E4 delivery:** PR #8 merged into main with 342 passing regression tests.
Durable execution, checkpoint memory, bounded planning, retries,
cancellation and persistent approvals are implemented. Residual
acceptance requirements remain mandatory in E5 and E15.


**E4 completed (PR #10):** 348 passing tests, actual API-host crash recovery, delayed checkpoint rollback and replay cancellation verified. Cloud expenditure EUR 0.

**E5 progress:** Baseline audit, versioned evaluation dataset and automated evaluation framework and live hybrid retrieval benchmark and adversarial security acceptance completed (12 cases, 8 documents, 8 categories). AI evaluation, grounding and inference security implementation tracked in [E5 acceptance register](docs/architecture/e5-ai-evaluation-security.md).

**E5.6 completed:** Inference authentication verified. See the E5 acceptance register.

**E5.7 completed:** Concurrency, request limits and timeouts verified. See the E5 acceptance register.

**E5.8 completed:** Dependency warning remediation verified. See the E5 acceptance register.

**E5 acceptance:** 490 cumulative passing tests, including dedicated semantic relevance cutoff and safe candidate backfill regression. All benchmark and security holdout gates passed.

**E5 completed (PR #11):** AI evaluation, adversarial security, authenticated inference, resource controls and retrieval relevance validated locally. 490 cumulative passing tests. Cloud expenditure EUR 0.

### E6 - Java functional event processing

- E6.1 CLOSED: existing event contracts and Java environment audited.
- E6.2 CLOSED: pinned Maven wrapper and Java 21 build verified.
- E6.6 CLOSED: event integrity, deduplication and lifecycle validation; 66 Java tests passed.
- E6.7 security acceptance PASSED: 53 Java dependencies audited, zero OSV findings, 66 Java tests passed.
- E6.7 document wire interoperability PASSED: actual C# serialization consumed by Java.
- E6.7 CLOSED: document and workflow wire interoperability verified.
- E6 CLOSED (8/8): Java functional event processing, cross-language contracts and 576 regression tests passed; merged through PR #12.
- Architecture: [E6 implementation record](docs/architecture/e6-java-event-processing.md).

- E6.3 CLOSED: Spring Boot service foundation. 3 Java tests passed.

- E6.4 CLOSED: Immutable versioned event contracts. 26 Java tests passed.

- E6.5 CLOSED: Functional transformations and analytics. 40 Java tests passed.

- E7.1 CLOSED: digest-pinned Kafka KRaft infrastructure, explicit topics, publication, consumption and persistent replay verified.
- E7.2-E7.4 CLOSED: durable event production, Kafka Streams and final acceptance.

- Historical checkpoint: E7.2 progress: Kafka producer transport and partition-key validation implemented; transactional integration remains open.

- E7.2 progress: document publisher integrated with Kafka; live transport delivery verified.

- E7.2 progress: durable PostgreSQL workflow journal and transactional append foundation implemented.

- E7.2 progress: automatic transactional workflow lifecycle capture and rollback verified.

- E7.2 progress: EF workflow lifecycle migration applied and registered successfully.

- E7.2 progress: durable ordered workflow dispatch and broker failure recovery verified.

- E7.2: Event tenant capacity aligned across C#, Java and PostgreSQL.

- E7.2: Database publication safeguards and failure quarantine implemented.

- E7.2: Document predecessor ordering CLOSED; 18 targeted tests passed.

- Historical checkpoint: E7.2: Rejection lifecycle, atomic approval association and automatic expiration verified; continuation, domain rejection tests and recovery acceptance remain open.

- E7.2 workflow-bound gateway CLOSED: PostgreSQL-backed single-use approval consumption, workflow and caller binding, concurrent invocation protection and replay rejection verified locally.

- E7.2: Durable approved-action continuation, transactional execution receipts and fail-closed recovery implemented; four database acceptance scenarios passed.

- E7.2: Unused approval expiration and durable claim interruption recovery verified; external tool process interruption acceptance subsequently passed.

- E7.2 workflow-bound execution and continuation CLOSED: actual .NET process interruption, durable recovery and replay rejection verified.

- E7.2 domain rejection lifecycle CLOSED: 18 dedicated domain acceptance cases, PostgreSQL lifecycle acceptance and related regressions passed.

- E7.2 CLOSED (11/11): durable C# event publication, workflow lifecycle governance, approval continuation and live Kafka publication recovery verified.

- E7.3.1 CLOSED: Kafka Streams 4.1.1 foundation, aligned dependencies, persistent state stores and 77 passing Java tests.

- E7.3.2 CLOSED: persistent production Kafka Streams topology and 89 passing Java tests.

- E7.3.3 checkpoint: persistent global identity registry implemented; 97 Java tests passed; production repartition integration pending.

- E7.3.3 CLOSED: production global identity registry, dual repartition boundaries and 104 passing Java tests.

- E7.3.4 CLOSED: persistent sequence buffering, ordered lifecycle processing and 112 passing Java tests.

- E7.3.5 CLOSED: persistent tenant-wide document, workflow, approval and duration analytics; compacted tenant snapshot topic; 131 passing Java tests.

- E7.3.6 CLOSED: live Kafka dead-letter acceptance, eleven rejection scenarios, source-coordinate verification, sensitive-data redaction, failure isolation and verified test resource cleanup; 132 passing Java tests.

- E7.3.7 CLOSED: live Kafka broker interruption recovery, aborted transaction isolation, fresh-directory changelog restoration, buffered sequence recovery and duplicate suppression; 133 passing Java tests.

- Historical checkpoint: E7.3.8 checkpoint: 133 passing Java tests; consolidated streaming regression passed; six mandatory operational acceptance gates remain open.

- E738-01 CLOSED: forced JVM termination during an uncommitted Kafka Streams transaction, committed replay, duplicate suppression and restored tenant counters; 134 passing Java tests.

### Durable streaming gap monitoring

Pending-event observation timestamps survive Kafka Streams state restoration.
Targeted topology, observation and live recovery tests passed.
Live scheduled monitoring, overdue detection and resolved-gap acceptance passed. E738-02 is closed for instance-local monitoring.

See [E738 monitoring evidence](docs/architecture/e738-gap-monitoring-evidence.md).

### Auditable streaming reconciliation

Missing-predecessor events retain durable BUFFERED, RECONCILED or
REJECTED audit transitions. Recovery, duplicate suppression, corrected
successors and tenant isolation are verified. An internal tenant-scoped
audit reader supports bounded point lookups.

E738-03 acceptance is closed. Retention and migration safety are
addressed separately under E738-04.

### Streaming retention and acceptance safeguards

Source event retention is protected against time-based and size-based
expiry. Durable state policy validation rejects unsafe identity expiry
and unverified rebuilds.

UUID-scoped acceptance topic infrastructure provides owned-resource
cleanup. Synthetic snapshot classification preserves authoritative
tenants and prohibits prefix-only deletion decisions.

Historical checkpoint: E738-04 through E738-06 remain open pending runtime integration,
isolated live acceptance and verified synthetic reconciliation.

### Integrated streaming acceptance

Broker-backed retention checks and isolated Kafka acceptance
scenarios passed 69 combined targeted tests.

Separate-JVM crash recovery uses dedicated topics and recovers
uncommitted processing boundaries without skipping source history.

A bounded snapshot inventory identified 20 historical synthetic
candidates among 50 observed tenant snapshots.

Historical migration verification and authorized reconciliation
remain open.


### Streaming acceptance isolation closure

E738-05 is formally closed following successful isolated
dead-letter, broker recovery and separate-JVM crash tests.

Historical source boundaries and authoritative tenant
references have been inspected and recorded.

E738-04 and E738-06 remain gated by authoritative historical
completeness and verified synthetic provenance respectively.


### Historical migration coverage safeguards

Historical coverage validation rejects unresolved publication
metadata, incomplete authoritative inventories and unsafe
migration evidence.

Legacy publication records with missing document-version
metadata remain explicitly unresolved. Authoritative migration
is not certified by retained Kafka offsets alone.


### Authoritative publication persistence

Document Kafka publications retain complete semantic wire
envelopes following acknowledged delivery.

Read-only inventory export and strict Java validation reject
incomplete historical migration evidence.

Targeted acceptance: 32 tests passed.

Crash-safe publication and successful authoritative migration
remain outstanding.



### Durable document publication intent

An immutable PostgreSQL journal persists document wire envelopes
before Kafka transmission and records acknowledgement separately.

Database immutability acceptance and 19 targeted C# tests passed.

Live document crash recovery and authoritative isolated migration
remain outstanding.


### Cross-language publication recovery and rebuild

Actual .NET publisher process termination, immutable PostgreSQL
publication recovery, exact Kafka retransmission and independent
Java Kafka Streams rebuild acceptance are verified.

Historical production migration remains fail-closed pending
complete legacy publication coverage.


### Historical recovery baseline

A versioned recovery-baseline candidate and fail-closed migration
policy preserve unresolved historical publication evidence.

Prospective cross-language rebuild acceptance is verified.
Production baseline migration and synthetic reconciliation remain
unauthorized until their independent evidence gates are satisfied.


### Production streaming recovery safeguards

Production startup validates committed source checkpoints and
durable changelog presence. Unverified application-ID changes
and automatic production offset resets are prohibited.

Historical malformed records and unverified synthetic snapshots
receive explicit preservation dispositions. Destructive
reconciliation and unverified historical migration remain denied.


### Controlled initialization and acceptance readiness

Pristine streaming environments require explicit initialization
approval. Established environments require durable checkpoints.

Acceptance fixtures create all dedicated topics before verifying
partition leaders, replica readiness and offset accessibility.


### Isolated recovery database initialization

The document publication crash probe provisions the database-local
pgvector extension before applying EF Core migrations. Fresh database
initialization verifies both pgvector and the durable publication journal.


### Verified prospective recovery baseline

The isolated recovery baseline exercises actual .NET publication
failure, durable recovery, exact Kafka history verification and
independent Java streaming materializations.

Fresh recovery databases provision pgvector before migrations.

Production publication inventory counts and Kafka boundaries are
preserved. Unverified historical migration remains prohibited.

The verified synthetic acceptance history is retained for
reproducible cross-language regression.


### Versioned streaming recovery generations

The Java streaming runtime supports explicitly bound legacy and
prospective generations with separate application identities and
Kafka topics.

Cross-generation topic bindings are rejected. Historical records
remain preserved, and automatic production cutover is prohibited.

The prospective namespace has a dedicated provisioning script.
Live runtime restoration and producer-routing integration remain
required before operational cutover.

### E7 generation-aware producer integration

- C# document and workflow publishers share generation-aware Kafka routing.
- Java and C# use `NEXUS_STREAM_GENERATION` with supported values `v1` and `v2`.
- The default remains `v1`; production cutover is not implicit.
- Unknown generations and physical topic overrides are rejected.
- Established stream applications require the expected repartition inventory.
- Release build and targeted routing and streaming regressions passed.
- Historical records and unverified acceptance resources remain preserved.
- Live operational recovery and formal E7 acceptance remain outstanding.
- Cloud expenditure: EUR 0.

### E7 prospective checkpoint initialization

- Missing checkpoints initialized only for pristine partitions.
- Active consumer groups and nonempty missing checkpoints rejected.
- Existing committed offsets preserved.
- Guarded prospective topology restart passed.
- Current-generation snapshot reader rejects legacy snapshot sources.
- Historical migration and production producer cutover not performed.
- Nonempty restoration and Spring lifecycle acceptance remain outstanding.
- Cloud expenditure: EUR 0.

### E7 Spring operational recovery

- Actual Spring-managed streaming lifecycle verified.
- Nonempty tenant state restored using a fresh local directory.
- Duplicate event replay preserved restored tenant counters.
- Current-generation snapshot export verified.
- Legacy Kafka partition boundaries preserved.
- Targeted Java regression: 41 passed, zero failed or skipped.
- Operational probe records retained in the prospective namespace.
- Historical migration and producer cutover not performed.
- Cloud expenditure: EUR 0.

### E7 operational checkpoint and export safeguards

- Reusable pristine-checkpoint preparation implemented and verified.
- Existing committed checkpoints preserved.
- Exact acceptance-tenant identities registered before publication.
- Registered acceptance snapshots excluded from operational exports.
- Spring lifecycle restoration and duplicate suppression verified.
- Java regression: 271 passed across the full suite and targeted corrective rerun.
- Combined failures, errors and skipped tests: zero.
- Previously unverified historical snapshots remain preserved.
- Cloud expenditure: EUR 0.

### E7 consolidated regression results

| Language | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| C# | 406 | 0 | 0 |
| Python | 151 | 0 | 0 |
| Java | 271 | 0 | 0 |
| Total | 828 | 0 | 0 |

- Release build passed with zero warnings and errors.
- Java results combine the full suite and targeted corrective rerun.
- Spring recovery, checkpoint preparation and cross-language rebuild verified.
- Registered acceptance identities excluded from operational exports.
- Historical migration and production cutover not performed.
- Final historical disposition and delivery closure remain pending.
- Cloud expenditure: EUR 0.

### E7 fail-closed operational snapshot admission

- Explicit tenant admission with default exclusion of unverified snapshots.
- Registered acceptance identities override operational admission.
- Live Spring recovery, deduplication and raw snapshot preservation verified.
- Operational CLI export verified.
- Targeted acceptance: 9 passed, zero failures, errors or skips.
- Cumulative distinct tests passed across recorded runs: 833.
- Unverified historical records and residual topics preserved.
- No historical migration or production cutover performed.
- Registry authority and durability remain outstanding.
- Evidence: `docs/architecture/e738-final-disposition.json`.
- Cloud expenditure: EUR 0.

### E7 durable streaming recovery contract

- Mandatory source and durable changelog retention documented.
- Independent identity expiration prohibited.
- Guarded restart and isolated rebuild procedures documented.
- Historical migration remains prohibited without authoritative history.
- Recovery-policy regression: 70 passed, zero failures, errors or skips.
- Policy: `docs/architecture/e738-durable-recovery-policy.md`.
- Cloud expenditure: EUR 0.

### E7 PostgreSQL tenant classification registry

- Durable append-only tenant classification decisions.
- Explicit admission and revocation.
- Permanent acceptance-identity exclusion precedence.
- Unknown identities remain unclassified.
- Nine distinct transactional database assertions passed.
- Acceptance test records rolled back.
- Three acceptance identities persisted.
- Zero operational admissions.
- Dedicated reader authorization and Java export integration pending.
- Evidence: `docs/architecture/e738-postgres-registry.json`.
- Cloud expenditure: EUR 0.

### E7 authoritative PostgreSQL snapshot export

- PostgreSQL-backed tenant classification through JDBC.
- Dedicated restricted database reader.
- Unauthorized history access and classification writes denied.
- Registry unavailability fails closed.
- Exact registry inventory preserved across PostgreSQL restart.
- Authoritative CLI verified against live Kafka.
- Initial argument-ordering defect corrected.
- Corrected targeted Java acceptance: 11 passed.
- Local credentials encrypted and excluded from version control.
- Historical migration and production cutover remain unauthorized.
- Evidence: `docs/architecture/e738-authoritative-registry.json`.
- Cloud expenditure: EUR 0.

### E7 authoritative admission enforcement

- PostgreSQL is the operational export authority.
- File-backed operational export removed.
- Acceptance registration committed before event publication.
- Separate acceptance registrar and restricted reader.
- Registrar privilege isolation verified.
- Four registered acceptance identities; zero operational admissions.
- Live Spring restoration, exclusion and deduplication verified.
- Targeted acceptance: 15 passed; zero failures, errors or skips.
- Evidence: `docs/architecture/e738-authoritative-boundary.json`.
- Cloud expenditure: EUR 0.

### E7.3.8 formal acceptance closure

- All six streaming recovery and reconciliation requirements closed.
- Durable retention and guarded prospective recovery established.
- PostgreSQL-authoritative admission and acceptance exclusion verified.
- Historical records preserved without unauthorized migration.
- Cumulative distinct tests: 839, plus nine database assertions.
- Final clean cross-language regression remains required under E7.4.
- Closure evidence: `docs/architecture/e738-formal-closure.json`.
- Cloud expenditure: EUR 0.

### E7.4 publisher regression correction

- Non-stream ingestion requests retain their PostgreSQL publication path.
- Complete C# regression: 406 tests passed.
- Zero failed or skipped tests.
- Final Python and Java regression pending.


### E7.4 - Final clean regression: CLOSED

- C# Release build and complete corrected regression: 406 passed.
- Python complete regression: 151 passed.
- Java single clean Maven verification: 282 passed.
- Total: 839 passing tests; zero failures, errors or skips.
- Nine separate PostgreSQL registry assertions previously verified.
- Initial C# failures retained in regression correction evidence.
- Publisher correction commit: 3ca7f1de96b5e8c13565a0142a146e09c85dd1ad.
- Original inference termination root cause remains unproven.
- Validation is local; historical completeness and production cutover are not established.
- Cloud expenditure: EUR 0.
- E7.4 CLOSED; E7 pull request #13 successfully merged.
- Evidence: docs/architecture/e74-final-clean-regression.json


### E7 - Kafka and Kafka Streams integration: CLOSED

> Final status: E7 CLOSED. Earlier progress entries are historical
> checkpoints, not outstanding requirements. All six E7.3.8 gates
> and E7.4 are closed. PR #13 is merged. Historical completeness
> and production cutover remain outside the verified acceptance scope.


- E7.1, E7.2, E7.3 and E7.4 acceptance completed.
- E7.3.8: all six requirements closed.
- Kafka 4.1.1 and Kafka Streams exactly-once processing.
- Durable document publication journal and crash recovery.
- Event identity, ordering, reconciliation and dead-letter handling.
- Tenant analytics, transactional recovery and state restoration.
- Prospective v2 generation with PostgreSQL-authoritative tenant admission.
- Final regression: 839 tests passed (406 C#, 151 Python, 282 Java).
- Nine separate PostgreSQL registry assertions passed.
- Zero failed, errored or skipped tests.
- CR-016: CLOSED.
- Historical completeness, historical migration and production cutover are not established or authorized.
- Original inference termination root cause remains unproven.
- Cloud expenditure: EUR 0.
- Integration CLOSED: PR #13 merged into main on 2026-11-30.
- Evidence: docs/architecture/e7-formal-closure.json


### E8 - MongoDB/NoSQL persistence: OPEN

- E8.1 infrastructure verified: digest-pinned MongoDB 8.0, authentication, persistent volume and restricted application role.
- Tenant analytics and agent artifact collections have schema validation and unique compound indexes.
- Nine live acceptance assertions, restart persistence and isolated acceptance cleanup passed.
- Java synchronous MongoDB driver integrated; compilation passed.
- Java repository acceptance passed: 20/20 tests.
- PostgreSQL remains authoritative.
- Evidence: docs/architecture/e81-mongodb-foundation.json
- Cloud expenditure: EUR 0.


### E8.1 - MongoDB persistence foundation: CLOSED

- Nine infrastructure assertions and 20 Java repository tests passed.
- Tenant-scoped artifact lookup, payload integrity verification and bounded payload size.
- Immutable repository insert-or-verify semantics.
- Identical replay accepted; conflicting replay rejected.
- Concurrent duplicate suppression and client reconnection verified.
- Authentication and deletion restrictions verified.
- Acceptance records cleaned using administrative credentials.
- Operational authorization and analytics synchronization remain E8.2-E8.3 scope.
- Evidence: docs/architecture/e81-java-persistence.json


### E8.2-E8.3 - Governed NoSQL persistence

- Database-level immutable artifact permissions and strict payload validation.
- PostgreSQL-authoritative tenant admission and fail-closed artifact access.
- Durable MongoDB tenant analytics reconciliation from committed v2 snapshots.
- Replay-safe replacement, integrity verification and stale-read rejection.
- Retained projections cannot independently establish operational authorization.
- 38 targeted Java tests passed, including 18 new tests.
- Live nonempty cross-system acceptance and full regression remain mandatory.
- PostgreSQL remains authoritative; historical completeness is not claimed.
- Evidence: docs/architecture/e82-e83-governed-persistence.json


### E8.3 - Corrected cross-system acceptance

- Initial acceptance exposed two stale-projection comparison errors.
- JSON numeric representations normalized without coercing strings to numbers.
- Actual changed values and stale projections remain rejected.
- All 46 targeted persistence tests passed.
- Actual operational projections observed: 0.
- Isolated nonempty reconstruction, replay and independent-writer repair passed.
- Cumulative distinct tests: 885.
- Distributed monotonic writes and production cutover are not established.
- Evidence: docs/architecture/e83-cross-system-acceptance.json


### E8.3 - Projection concurrency acceptance

- Optimistic revision-based compare-and-set protection.
- Concurrent insertion conflicts require reconciliation retry.
- Stale observed revisions cannot overwrite a newer committed revision.
- Independent MongoDB client conflict acceptance passed.
- Projection identity and revision advancement verified.
- 48 targeted persistence tests passed; cumulative distinct tests: 887.
- Revision control does not establish Kafka source-offset monotonicity.
- Distributed atomicity and nonempty operational acceptance remain unverified.
- Evidence: docs/architecture/e83-projection-concurrency.json


### E8.3 - Logical source-version protection

- Cumulative acceptedEvents used as the v2 logical source version.
- Older source versions and conflicting equal-version snapshots rejected.
- Identical replay accepted without unnecessary projection revision changes.
- Optimistic revision control protects concurrent modifications.
- Projection payload and logical source version integrity verified.
- 56 targeted persistence tests passed; cumulative distinct tests: 895.
- Kafka-offset monotonicity and distributed atomicity are not claimed.
- Evidence: docs/architecture/e83-source-version-protection.json


### E8.4 - Full regression acceptance

- C# Release regression: 406 tests passed.
- Python regression: 151 tests passed.
- Java single clean Maven verification: 338 tests passed.
- Total: 895 tests passed, zero failures, errors or skips.
- MongoDB isolated acceptance cleanup verified.
- Prior E7 SQL and E8.1 MongoDB assertions recorded separately.
- Full regression accepted; see the formal E8 closure below.
- No production cutover or historical completeness claim.
- Evidence: docs/architecture/e84-final-regression.json


### E8 - Formal NoSQL persistence closure

- CR-017 CLOSED within the local governed persistence scope.
- MongoDB immutable agent artifacts and tenant-scoped analytics projections implemented.
- PostgreSQL remains the authoritative tenant admission registry.
- Artifact integrity, idempotency, admission checks, optimistic concurrency and logical source-version protection verified.
- Full regression: 895 tests passed (406 C#, 151 Python, 338 Java).
- Zero failures, errors or skipped tests.
- Separate prior infrastructure assertions: 9 PostgreSQL and 9 MongoDB.
- Actual Kafka/PostgreSQL/MongoDB connectivity verified.
- Isolated nonempty projection rebuild and replay verified using injected admission authority.
- Actual operational projection count was zero; nonempty operational acceptance is not established.
- Kafka-offset monotonicity and distributed atomicity are not established.
- Historical completeness and production cutover are not claimed.
- Trusted caller binding remains assigned to E10.
- Production deployment and recovery validation remain assigned to E14/E15.
- Main-branch integration verified: PR #15, merge 16cb0398822ce77c12c693730694d6b8a076347f.
- Stage-count completion after integration: 9/16 (56.25%).
- Completion register: 22 CLOSED, 19 OPEN.
- Evidence: docs/architecture/e8-formal-closure.json
- Cloud expenditure: EUR 0.


### E9.1 - Angular frontend foundation

- Angular CLI 21.2.31 initialized under services/nexusagent-dashboard.
- Standalone components, strict TypeScript, routing, SCSS and RxJS.
- Reproducible npm dependency installation verified.
- High-severity dependency audit gate passed.
- Production build passed.
- Frontend foundation tests: 2 passed.
- Prior backend regression: 895 passed.
- E9.1 CLOSED; functional dashboard implementation remains OPEN.
- Architecture: docs/architecture/e9-angular-dashboard.md
- Evidence: docs/architecture/e91-angular-foundation.json


### E9.2 - Angular workflow console

- Typed Angular 21 and RxJS workflow API client with runtime response validation.
- Workflow creation, UUID-based inspection, status monitoring and execution-step inspection.
- Non-overlapping five-second polling, cancellation on selection changes and terminal-state termination.
- Local same-origin development proxy bound to loopback.
- Production frontend build and 23 automated frontend tests passed.
- Development-only server identity; no browser-supplied tenant or requester authority.
- Live browser/backend acceptance, polling behavior tests, governed approval endpoints and decision controls remain pending.
- E9 remains open. Production authentication is assigned to E10.
- Evidence: `docs/architecture/e92-workflow-console.json`.
- Cloud expenditure: EUR 0.


### E9.2 - Live API contract recovery

- Actual development backend startup and PostgreSQL workflow persistence verified.
- Real workflow creation and retrieval through the Angular proxy passed.
- Native Node.js TypeScript validation was incompatible with Angular decorators.
- Corrected validation uses Angular-compiled Vitest tests with captured synthetic API responses.
- Four additional contract tests verify decoding, database timestamp precision and server-controlled identity.
- Frontend regression: 27 passed; cumulative distinct tests: 922.
- Production Angular build passed.
- No additional workflow created during contract recovery.
- Live missing-workflow handling, browser interaction, polling behavior and governed approval controls remain pending.
- E9.2 and E9 remain open.
- Evidence: docs/architecture/e92-live-contract-recovery.json
- Cloud expenditure: EUR 0.


### E9.2 - Live Chromium browser acceptance

- Playwright browser-testing dependency pinned in the npm lockfile.
- Actual Angular rendering and PostgreSQL-backed workflow retrieval verified.
- Real API polling, cancellation and HTTP 404 handling verified.
- Invalid identifier rejection, keyboard navigation and narrow viewport verified.
- Angular regression: 27 passed; browser acceptance: 7 passed.
- Total frontend tests: 34; cumulative distinct tests: 929.
- Zero failures, skipped or flaky browser tests.
- Existing synthetic acceptance workflow reused.
- No additional workflows created.
- Terminal-state polling, non-overlapping polling and browser creation acceptance remain pending.
- Governed approval implementation remains pending.
- Production authentication remains assigned to E10.
- E9 remains open.
- Evidence: docs/architecture/e92-browser-acceptance.json
- Cloud expenditure: EUR 0.


### E9.2 - Formal workflow API and monitoring closure

- E9.2 CLOSED within the local workflow API and browser-monitoring scope.
- Actual browser workflow creation and PostgreSQL persistence verified.
- Actual workflow retrieval, polling, cancellation and HTTP 404 handling verified.
- Terminal polling, non-overlapping requests, selection cancellation and duplicate submission guards verified with controlled browser HTTP responses.
- Angular tests: 27 passed; browser tests: 12 passed.
- Total frontend tests: 39; cumulative distinct tests: 934.
- Zero failures, skipped or flaky tests.
- Production Angular build and high-severity dependency audit gate passed.
- Client-side duplicate submission prevention does not establish server-side creation idempotency.
- Synthetic workflow cleanup remains pending.
- E9.3 governed approval implementation remains OPEN.
- Production authentication remains assigned to E10.
- Full cross-language regression and main integration remain pending.
- Evidence: docs/architecture/e92-formal-closure.json
- Cloud expenditure: EUR 0.

### E9.3 - Governed approval API

The dashboard approval API delegates decisions to the existing
governed approval service. It is disabled by default and restricted
to explicitly enabled loopback development sessions.

Backend compilation and 82 targeted governance tests passed.
An initial crash-recovery failure is retained in the acceptance
evidence; its root cause has not been conclusively established.

Production authentication, Angular decision controls and
endpoint-specific acceptance remain outstanding.

### E9.3 - Angular approval controls

The dashboard supports capability-gated approval inspection and
approve/deny decisions using the existing governed backend API.
The client validates approval contracts, prevents duplicate submissions
and clears inaccessible approval details.

Angular production build and 40 tests passed.
Workflow execution controls and live endpoint/browser acceptance
remain open. Production authentication remains assigned to E10.

### E9.3 - Workflow approval discovery

The dashboard discovers approvals associated with the selected
workflow through a tenant-, requester- and workflow-scoped
PostgreSQL query. Discovery is limited to 100 records and remains
subject to the local approval capability gate.

Backend and Angular builds passed, together with 45 Angular tests.
Live decision acceptance and workflow execution integration remain open.

### E9.3 - Durable agent execution controls

The Angular dashboard invokes the existing governed durable agent
execution API, inspects execution state and exposes cancellation
for eligible executions. The workflow UUID is the stable execution
identifier; no browser-supplied caller identity is accepted.

Verified: backend and Angular builds, 57 Angular tests,
4 targeted browser tests, live execution identity binding,
missing approval rejection and malformed decision rejection.

Nonempty approval discovery, persisted approve/deny decisions,
live cancellation and complete browser regression remain open.

### E9 - Frontend hardening

Workflow monitoring clears inaccessible state. Approval selection
uses generation guards to reject stale responses. Responsive controls
and reduced-motion support have been strengthened.

- Angular tests: 57 passed.
- Browser tests: 16 passed.
- Dependency audit: 16 moderate, 0 high, 0 critical.
- Forced Angular downgrade: none.

Formal closure remains conditional on positive live approval
acceptance, cancellation, full cross-language regression and cleanup.

### E9 - Environment boundary correction

Dashboard approval routes are registered exclusively in Development.
Production and Staging business-endpoint exclusion tests passed.
Existing runtime approval capability checks remain intact.


### E9 - Regression and dependency assessment

- Verified test inventory: 968.
- C# 406, Python 151, Java 338, Angular 57.
- Final Playwright regression after execution selection correction: 16 passed.
- Production and Staging endpoint exclusion regression passed.
- Java MongoDB acceptance cleanup verified.
- Production dependency audit: zero reported vulnerabilities.
- Development-inclusive moderate findings: 16.
- Execution selection now preserves state across same-workflow refreshes.
- Positive live approval, cancellation, dashboard cleanup and formal integration remain open.
- Cloud expenditure: EUR 0.

### E9.3 - Positive dashboard HTTP approval acceptance

Actual Kestrel HTTP and PostgreSQL acceptance verifies nonempty approval
discovery, persisted approval and denial, duplicate-decision rejection,
foreign-tenant and foreign-requester isolation, cross-origin rejection,
and cleanup of newly created acceptance fixtures.

Verified test inventory: 969. Production authentication remains E10 scope.


### E9.3 - Live cancellation acceptance

Actual Kestrel HTTP and PostgreSQL acceptance verifies cancellation
of Pending and Running execution fixtures, durable terminal state,
duplicate rejection, workflow binding, tenant/requester isolation
and prevention of reclaiming cancelled executions.

Active inference interruption is not established by this test.

Verified test inventory: 970.


### E9.5 - Scoped historical dashboard cleanup

PostgreSQL metadata-driven transactional cleanup removed 6
historical synthetic dashboard workflows and associated execution,
checkpoint, approval and SQL event records. Post-commit verification
confirmed zero remaining workflows matching the scoped acceptance patterns.

Kafka broker cleanup is not established.
Browser acceptance requires a newly provisioned workflow fixture.


### E9 - Angular dashboard formal closure

**Local-scope status: CLOSED.**

E0-E9 are closed: 10 of 16 engineering stages (62.50%).
Completion register: 23 CLOSED / 18 OPEN.

Verified distinct test inventory: 970:
408 C#, 151 Python, 338 Java, 57 Angular and 16 Playwright.

The inventory combines the prior 968-test regression and two additional
passing HTTP integration tests. Production authentication, active
inference interruption, historical cross-system cleanup and production
release authorization are not established.

Sixteen moderate development dependency findings remain tracked for E13.
The recorded production dependency audit contains zero findings.

Cloud expenditure: EUR 0.


### E9 integration verification

Implementation PR #17 merged into main.

Merge commit: `8e6b36aaee0d5935f7aa30e1194e72d31a3ba90c`

CI status: NO_CONFIGURED_WORKFLOWS.

E10 integration gate satisfied for the local-scope engineering plan.


### E10.1 - Authentication foundation

JWT bearer authentication and trusted tenant/requester identity
validation are implemented with independent authorization policies.

The identity endpoint remains unregistered when authentication
is unconfigured. Existing production hardening tests are preserved.

Targeted security acceptance: 20/20 passed.
Verified distinct test inventory: 985.

Cryptographically signed HTTP acceptance passed. Production business
endpoint integration remains pending. E10.1 is CLOSED within the local authentication-foundation scope.

Cloud expenditure: EUR 0.


### E10.1 - Cryptographic JWT acceptance

HTTPS Kestrel acceptance with an isolated RSA-backed OIDC/JWKS
provider verifies signed-token authentication, invalid-token
rejection, independent role policies and trusted identity binding.

The initial TLS negotiation failure was corrected without weakening
production authentication or test certificate pinning.

Security tests: 21/21 passed.
Verified distinct test inventory: 986.

Actual application identity endpoint acceptance passed. External
identity-provider compatibility remains outstanding.

Cloud expenditure: EUR 0.


### E10.1 - Actual application authentication acceptance

The actual NexusAgent application startup and production identity
endpoint passed signed-token authentication, invalid-token rejection,
trusted identity binding and no-store response verification.

The initial missing database and document-storage test-host configuration was corrected.
The production JWT authentication handler remains unchanged.

Security acceptance: 21/21 passed.
Verified distinct test inventory: 986.

External identity-provider compatibility and production business
endpoint authorization remain pending.

Cloud expenditure: EUR 0.


### E10.1 - Formal closure

Status: CLOSED - local authentication foundation.

- JWT signature, issuer, audience and lifetime validation: passed.
- Trusted tenant/requester identity binding: passed.
- Independent role authorization policies: passed.
- Actual Production application identity endpoint: passed.
- Targeted security tests: 21/21 passed.
- Verified cumulative distinct test inventory: 986.
- Overall project completion: 10/16 major stages (62.5%).

External identity-provider compatibility, production business endpoint
authorization and full E10 integrated regression remain outstanding.

E10 remains OPEN. Next: E10.2 - trusted workflow, document and
retrieval authorization.

Cloud expenditure: EUR 0.


### E10.2 trusted resource authorization foundation

- Configured JWT authentication protects workflow creation and
  inspection, document operations, search and grounded questions.
- Tenant and requester identities derive from validated claims.
- Unconfigured non-development environments remain closed.
- Invalid bearer credentials cannot fall back to development identity.
- Manual production workflow transitions remain disabled.
- Release build and targeted regression: 90 passed, zero failed
  and zero skipped.
- Ten protected resource routes exercised against five invalid
  credential conditions.
- Six additional permanent identity tests.
- Verified distinct automated test inventory: 992.
- Authenticated PostgreSQL resource isolation acceptance remains pending.
- Production transport-level request-size enforcement remains pending.
- Cloud expenditure: EUR 0.


### E10.2 authenticated PostgreSQL workflow isolation

- Actual Production application with real JWT authentication.
- Authenticated workflow creation and owner retrieval verified.
- Forged identity headers ignored during persistence.
- Cross-tenant and cross-requester workflow access rejected.
- Authoritative PostgreSQL ownership independently verified.
- Manual production transitions rejected without changing workflow state.
- Synthetic workflow cleanup verified.
- Targeted security regression: 27/27 passed.
- Verified distinct test inventory: 992.
- Document and retrieval isolation acceptance remains pending.
- Transport-level request-size enforcement remains pending.
- Cloud expenditure: EUR 0.


### E10.2 authenticated document and lexical retrieval isolation

- Production JWT-authenticated document creation and content retrieval.
- Trusted PostgreSQL tenant, owner and ACL persistence verified.
- Cross-tenant and cross-requester reads and mutations rejected.
- Rejected mutations preserve document metadata and content.
- Authorized lexical search and grounded citations verified.
- Unauthorized retrieval excluded; grounded questions abstain.
- Owner deletion and subsequent retrieval exclusion verified.
- Synthetic document removal verified.
- Targeted regression: 90/90 passed.
- Verified distinct test inventory: 992.

The lexical index was seeded deterministically, including its mandatory indexed_at timestamp. Hybrid-vector retrieval,
explicit shared-principal access and transport-level request-size
acceptance remain outstanding.

Cloud expenditure: EUR 0.


### E10.2 authenticated hybrid retrieval and shared-principal isolation

- Real Production JWT authentication and PostgreSQL/pgvector retrieval.
- Semantic-only positive control and lexical negative control verified.
- Cross-tenant and cross-requester hybrid retrieval rejected.
- Explicit shared-principal metadata, content, lexical, hybrid and
  grounded citation access verified.
- Cross-tenant sharing rejected.
- ACL revocation enforced across subsequent retrieval requests.
- Stale vector and deleted-document exclusion verified.
- Targeted regression: 91/91 passed.
- Verified distinct test inventory: 992.

Deterministic embeddings and directly seeded vector/ACL fixtures were
used. Live embedding inference, public ACL management, shared-principal
mutation policy and asynchronous indexing were not validated here.

Production Kestrel request-size acceptance remains pending.

Cloud expenditure: EUR 0.


### E10.2 Kestrel request-size enforcement

- Explicit 11 MiB server request-body ceiling.
- JSON request-body ceiling: 64 KiB.
- Existing document-specific upload limits retained.
- Request headers limited to 32 KiB and 100 headers.
- Request-header timeout: 15 seconds.
- Keep-alive timeout: 120 seconds.
- Real Kestrel HTTP/1.1 fixed-length and chunked transport tests.
- Fixed-length JSON payloads of exactly 64 KiB accepted.
- Chunked JSON payloads of 32,768 and 64,512 bytes accepted.
- Chunked JSON payloads of 65,536 and 65,537 bytes rejected.
- Oversized requests return HTTP 413.
- Twelve additional permanent transport and configuration tests.
- Targeted regression: 103/103 passed.
- Verified distinct automated test inventory: 1004.

The initial chunked exact-ceiling test exposed stricter transport
behavior than expected. The production security ceiling was retained.
Chunked framing overhead is suspected but not independently established.

Transport acceptance uses an isolated Kestrel host with the same
request-size policy registered in the production application.
Authenticated business-endpoint transport acceptance, exact chunked
payload boundary characterization and header-limit transport testing
remain outstanding.

Cloud expenditure: EUR 0.


### E10.2 final resource security acceptance

- Actual Production application using real Kestrel transport.
- Signed JWT authentication and PostgreSQL resource isolation.
- Authenticated oversized workflow requests rejected with HTTP 413.
- Excessive header size and count rejected with HTTP 431.
- Server remains operational following transport rejection.
- Oversized workflow requests create no persisted records.
- Shared principals retain read access without acquiring mutation rights.
- Unauthorized shared-principal metadata changes, content changes and
  deletion rejected without altering persisted document state.
- Consolidated security regression: 103/103 passed.
- Verified distinct automated test inventory: 1004.

Formal closure review remains required. Exact chunked payload boundary,
authenticated business-endpoint chunked acceptance, external identity
provider validation and public ACL management are not established by
this acceptance.

Cloud expenditure: EUR 0.


### E10.2 formally closed — local resource and transport security

Authenticated workflow, document, lexical, hybrid-vector and grounded
retrieval isolation passed. Explicit ACL sharing grants read access
without granting ownership or mutation rights.

The actual Production application was exercised through Kestrel with
signed JWTs and real PostgreSQL persistence.

Authenticated chunked JSON requests of 32,768 and 64,512 bytes reached
normal business validation. Requests of 65,537 and 131,072 bytes were
rejected with HTTP 413. Invalid-token chunked requests returned HTTP 401.
Rejected requests created no additional workflow records.

Excessive request-header size and count returned HTTP 431.

- E10.2: CLOSED within local resource and transport security scope.
- Final targeted security regression: 103/103 passed.
- Verified distinct automated test inventory: 1004.
- Overall E10: OPEN.
- Overall project completion: 62.5%.
- Cloud expenditure: EUR 0.

The exact maximum accepted chunked payload, public ACL management,
live embedding inference, external identity-provider integration and
deployed production infrastructure are not established by this closure.

Next: production agent execution and trusted approver authorization.


### E10.3 production execution and approval authorization foundation

- Production execution, inspection and cancellation routes require
  the NexusAgent.AgentExecutor role.
- Execution identity is derived from validated JWT claims.
- Executor authorization binds tenant, requester and permitted agent.
- Production approval inspection and decision routes require
  the NexusAgent.Approver role.
- Approval decisions use the authenticated approver identity and tenant.
- Cross-tenant approval access is rejected.
- Self-approval and self-denial are prohibited.
- Existing durable approval service remains authoritative.
- Fourteen additional executor authorization tests.
- Targeted regression: 117/117 passed.
- Verified distinct automated test inventory: 1018.

End-to-end production execution, cancellation, durable worker recovery,
approval discovery and persisted approval decisions require additional
acceptance. E10.3 remains open.

Cloud expenditure: EUR 0.


### E10.3 authenticated durable execution and approval security

- Production execution, inspection and cancellation exercised through
  real Kestrel transport with signed JWTs and PostgreSQL.
- An authorized invocation against an existing leased execution
  returns HTTP 202 without bypassing the agent verifier.
- Foreign tenants and requesters cannot execute, inspect or cancel
  another caller's execution.
- Pending and Running executions can be cancelled by their authorized
  owner. Cancelled executions cannot be reclaimed.
- Trusted approvers can discover approvals for workflows within
  their authenticated tenant.
- Approval and denial persist the authenticated approver identity.
- Self-approval, self-denial, forged decision identity, cross-tenant
  decisions and duplicate decisions are rejected.
- Independent PostgreSQL contexts verify durable state.
- Local development approval and cancellation regressions retained.
- Consolidated targeted regression: 119/119 passed.
- Verified distinct automated test inventory: 1018.

Acceptance uses seeded execution and approval fixtures. A completed
production agent plan, expired-lease recovery, autonomous worker
authorization and live high-risk tool invocation are not established.

E10.3 remains open pending those acceptance requirements.

Cloud expenditure: EUR 0.

### E10.3 - Durable authenticated agent recovery

Authenticated execution admission atomically persists an execution-bound
authorization grant. Recovery validates tenant, requester, workflow,
input digest, scope and deadline before claiming or updating execution
state. Historical executions receive no automatic grants, and retries
cannot extend authorization.

The autonomous worker is explicitly enabled through
Agents__EnableAuthenticatedRecovery=true. Recovery does not fabricate
an HTTP principal or relax trusted HTTP authorization.

Local acceptance verifies concurrent admission, atomic rollback,
grant revocation, lease fencing, expiration finalization and autonomous
checkpoint progression through the actual worker executable.

Fresh PostgreSQL databases require pgvector provisioning before
applying the EF Core migration chain:

    CREATE EXTENSION IF NOT EXISTS vector;

The provisioned migration chain and selected schema inventories
were verified against the existing local database.

Acceptance results:

- Dedicated recovery tests: 32.
- Original worker and persistence acceptance: 49/49.
- Combined security and recovery regression: 97/97.
- Repeated isolated JWT acceptance: 3/3.
- Dedicated Kestrel transport acceptance: 12/12.
- Cumulative distinct project test inventory: 1,050.

An earlier chunked-request transport connection reset was not
reproduced during subsequent acceptance runs. Its root cause remains
unconfirmed. Request-size limits and HTTP 413 assertions were preserved.

Evidence: docs/architecture/e103-durable-recovery-acceptance.json.

Authenticated live inference and successful grounded-answer completion
remain outstanding. E10.3 and E10 remain open.

## How can I run or inspect the demo?

Multi-agent execution is disabled by default and requires
explicit development opt-in: `Agents__EnableDevelopmentExecution=true`.

E3 corrective acceptance: 314 cumulative passing tests across
.NET and Python, including live local inference.


The local demo requires .NET 10, PostgreSQL 17 with pgvector, and configured Development database and document-storage settings. From the repository root, run these PowerShell commands:

    dotnet restore NexusAgent.slnx
    dotnet build NexusAgent.slnx
    dotnet run --project src/NexusAgent.Api

To run the complete automated test suite:

    dotnet test NexusAgent.slnx

The API exposes /health and /health/ready. Business endpoints are available only in Development. Application code is in src, automated tests in tests, Azure infrastructure definitions in infra/terraform, and operational procedures in docs/runbooks/production-operations.md. Azure deployment is not required for the local demo.


### Authenticated local inference

Generate a strong session credential before starting either service.
Both Python and .NET must inherit the same NEXUS_INFERENCE_API_KEY
environment variable.

    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $env:NEXUS_INFERENCE_API_KEY = [BitConverter]::ToString($bytes).Replace("-", "").ToLowerInvariant()

Start Python in a child process inheriting that environment:

    Start-Process powershell.exe -ArgumentList '-NoExit','-File','services/nexusagent-ai/Start-LocalInference.ps1'

The inference service binds to 127.0.0.1:8001 with one worker.
Do not commit credentials or expose the local service publicly.

E5 consolidated regression: 486 passing tests, eight benchmark
gates and eight security holdout cases.
