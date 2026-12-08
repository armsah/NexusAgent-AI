# NexusAgent AI

**Governed enterprise agentic RAG and knowledge automation platform built with .NET, Python, Java, Angular and Microsoft Azure technologies.**

NexusAgent AI demonstrates my approach to building enterprise AI systems that combine probabilistic model reasoning with deterministic application controls.

The platform focuses on tenant isolation, evidence-based answers, governed multi-agent orchestration, durable workflow execution, human approval and reliable event processing.

The implementation combines PostgreSQL and pgvector, Python-based local AI inference, Kafka Streams, MongoDB and an Angular monitoring dashboard. Microsoft Azure provides the target cloud architecture.

The current implementation has been validated within a local development environment. Production deployment and operational acceptance remain future milestones.

## 1. What problem is solved?

Enterprise AI assistants need to retrieve relevant information, respect document access permissions and provide answers supported by verifiable evidence.

Introducing autonomous agents creates additional engineering challenges. An agent must not independently grant permissions, access another tenant's information, bypass organizational policy or execute sensitive operations without authorization.

NexusAgent AI addresses these requirements by separating AI reasoning from application authority.

The application remains responsible for authorization, workflow state, policy enforcement, execution limits, approval decisions and auditability. AI models assist with retrieval, interpretation, planning and answer generation within those boundaries.

The current implementation covers:

- Tenant-aware document ingestion and retrieval.
- Hybrid lexical and semantic search.
- Evidence-backed answer generation and citation verification.
- Governed multi-agent orchestration.
- Durable workflow execution and recovery.
- Human approval for sensitive actions.
- Asynchronous event processing and tenant-level analytics.
- Workflow monitoring and approval through an Angular dashboard.

## 2. What is the architecture?

NexusAgent AI follows Clean Architecture, separating domain rules, application orchestration, infrastructure integrations and API delivery.

The application uses .NET 10 for its control plane, PostgreSQL 17 with pgvector for transactional and vector persistence, Python for AI inference, Java for event processing and Angular for the user interface.

The following diagram represents the target Microsoft Azure architecture rather than an already deployed production environment.

![Target Azure architecture](docs/images/target-azure-architecture.png)

### Application architecture

| Component             | Responsibility                                                       |
| --------------------- | -------------------------------------------------------------------- |
| ASP.NET Core API      | HTTP endpoints, request validation and application access boundaries |
| Application layer     | Use cases, retrieval, agent orchestration and workflow coordination  |
| Domain layer          | Business rules, workflow state and approval constraints              |
| Infrastructure layer  | Persistence, messaging and external service integrations             |
| Background processing | Document processing, event publication and durable execution         |
| Python AI service     | Text generation, semantic embeddings and grounded inference          |
| Java event service    | Functional event processing, Kafka Streams and analytics             |
| Angular dashboard     | Workflow monitoring, execution controls and approval management      |

Architecture tests enforce dependency boundaries between the application layers.

### Data and messaging

PostgreSQL provides transactional persistence for documents, workflow state, approvals, execution checkpoints and publication records.

The pgvector extension supports semantic document retrieval alongside lexical search.

Kafka provides asynchronous event transport. Kafka Streams processes document and workflow lifecycle events, maintains durable streaming state and produces tenant-level analytics.

MongoDB provides persistence for governed agent artifacts and derived projections. PostgreSQL remains authoritative for transactional workflow state and admission decisions.

### AI inference

The application accesses AI capabilities through interfaces rather than depending directly on a particular model provider.

Local inference uses Python, FastAPI and Ollama.

| Capability                 | Technology          |
| -------------------------- | ------------------- |
| Text generation            | Qwen 2.5 3B         |
| Semantic embeddings        | Qwen 3 Embedding 4B |
| Embedding dimensions       | 1536                |
| Inference API              | FastAPI             |
| Application integration    | HTTP REST / JSON    |
| Cloud provider integration | Azure OpenAI        |

Local inference allows development and evaluation without requiring continuous cloud inference expenditure.

### Agent orchestration

Four agents participate in a governed execution pipeline.

| Agent      | Responsibility                                        |
| ---------- | ----------------------------------------------------- |
| Supervisor | Coordinates execution and planning                    |
| Policy     | Evaluates applicable policy and execution constraints |
| Knowledge  | Retrieves authorized evidence                         |
| Verifier   | Checks generated answers and supporting citations     |

Agents operate through typed contracts and bounded execution. The application controls workflow ownership, authorization, retries, cancellation and approval requirements.

![End-to-end governed workflow](docs/images/end-to-end-workflow.png)

Architecture specifications, implementation decisions and acceptance evidence are maintained in [docs/architecture](docs/architecture).

## 3. What senior engineering problems are solved?

### Tenant isolation and authorization

Document retrieval and workflow execution must respect tenant ownership and application authorization boundaries.

The application applies authorization before retrieved content reaches the AI model. Workflow ownership checks, scoped execution contexts and deny-by-default authorization prevent agents from independently expanding their access.

Development identity endpoints are excluded from Production and Staging environments.

Production identity integration and trusted caller binding remain outstanding.

### Grounded retrieval and answer verification

Language models can generate plausible answers that are not supported by the available documents.

NexusAgent AI combines lexical and semantic retrieval with evidence-constrained generation, citation validation and independent extractive verification.

The retrieval pipeline includes relevance thresholds, candidate backfill and abstention when sufficient evidence is unavailable.

Versioned evaluation datasets and adversarial security cases provide repeatable checks for retrieval quality, grounding and prompt-injection resistance.

The evaluation framework includes 12 benchmark cases, eight metric gates and eight security holdout cases.

These checks establish behavior within the recorded evaluation scope rather than guaranteeing factual correctness for arbitrary enterprise documents.

### Governed multi-agent execution

Agent orchestration introduces risks associated with uncontrolled execution, repeated operations and unauthorized tool invocation.

The application uses typed execution contracts, bounded planning, cooperative cancellation, scoped dependency injection and explicit authorization.

Agent execution is disabled by default and requires an explicit development configuration.

Sensitive actions remain subject to application policy and approval requirements. Agents cannot independently authorize their own operations.

### Durable workflows and recovery

Long-running workflows must survive application restarts, process failures and interrupted execution.

Workflow state, agent memory and execution checkpoints are persisted in PostgreSQL.

The implementation uses transactional checkpoints, lease fencing, bounded retries, idempotency and replay verification to support resumable execution.

Recovery acceptance includes actual API-host termination, checkpoint recovery and successful execution after restart.

Database integration tests cover lease contention, delayed checkpoint rollback and cancellation behavior.

### Human approval

Sensitive operations require approval associated with the relevant workflow and proposed action.

Approval state is persisted independently of the AI conversation.

The application verifies workflow ownership, caller binding and approval state before allowing execution to continue.

Single-use approval consumption, expiration handling and durable execution receipts reduce the risk of duplicate or unauthorized operations.

Local HTTP acceptance covers approval discovery, approval and denial decisions, duplicate-decision rejection and tenant isolation.

### Transactional consistency and event publication

Database transactions and Kafka publication cannot be treated as a single atomic operation.

The implementation uses durable publication records and transactional outbox patterns to retain event intent before publication.

Immutable wire envelopes support recovery and exact retransmission following interrupted publication.

Document and workflow lifecycle events include ordering and identity information used by downstream consumers.

Acceptance tests cover publication failure, process interruption, rollback and duplicate handling.

### Cross-language event processing

The Java event service consumes versioned event contracts produced by the .NET application.

Immutable event representations and functional transformations support validation, lifecycle processing and analytics.

Cross-language acceptance verifies that actual C# serialized events can be consumed by Java.

Kafka Streams maintains persistent state for event identity, sequence ordering, pending predecessors and tenant-level aggregates.

The streaming implementation uses Kafka Streams exactly-once processing semantics within its configured processing boundary. This does not imply distributed atomicity across PostgreSQL, Kafka and MongoDB.

### Streaming recovery and reconciliation

Stateful stream processing must account for broker failures, interrupted transactions, missing predecessors and duplicate events.

The implementation includes:

- Persistent identity and sequence tracking.
- Buffered-event recovery and overdue-gap monitoring.
- Auditable reconciliation transitions.
- Dead-letter processing with sensitive-data redaction.
- Changelog-based state restoration.
- Generation-aware topic and application routing.
- PostgreSQL-backed authoritative admission checks.

Local acceptance includes broker interruption, separate-process termination, aborted transaction isolation and state restoration from a fresh local directory.

Historical migration and production streaming cutover remain subject to separate authorization and evidence requirements.

### NoSQL persistence and projection consistency

MongoDB stores governed agent artifacts and derived projections.

The persistence implementation includes immutable artifact handling, tenant admission checks, logical source-version protection and optimistic concurrency controls.

Isolated rebuild and replay acceptance verifies projection recovery within the documented local scope.

Distributed atomicity and complete historical migration across PostgreSQL, Kafka and MongoDB have not been established.

### Workflow monitoring and operational controls

The Angular dashboard provides workflow monitoring, execution selection, approval discovery and cancellation controls.

The frontend handles inaccessible workflows, stale responses, execution selection changes and responsive layouts.

Local browser and HTTP acceptance cover workflow monitoring, approval decisions, authorization boundaries and durable cancellation state.

Cancellation of persisted workflow executions has been verified. Immediate interruption of an active inference operation remains outstanding.

### Automated testing and engineering validation

The latest recorded local acceptance contains the following verified test inventory.

| Test suite | Verified tests |
| ---------- | -------------: |
| C# / .NET  |            408 |
| Python     |            151 |
| Java       |            338 |
| Angular    |             57 |
| Playwright |             16 |
| **Total**  |        **970** |

The inventory combines a previous 968-test regression with two additional passing HTTP integration tests. It does not represent a single combined 970-test execution.

The recorded acceptance covers domain behavior, architecture boundaries, persistence, retrieval, inference, authorization, workflow recovery, event processing and browser interactions.

Detailed implementation and acceptance records are available below.

| Engineering area           | Documentation                                                             |
| -------------------------- | ------------------------------------------------------------------------- |
| Governed agent execution   | [Agent harness](docs/architecture/e1-agent-harness.md)                    |
| Local AI inference         | [Offline inference](docs/architecture/e2-offline-llm.md)                  |
| Multi-agent orchestration  | [Agent coordination](docs/architecture/e3-multi-agent-orchestration.md)   |
| Durable execution          | [Workflow recovery](docs/architecture/e4-durable-agent-execution.md)      |
| AI evaluation and security | [Evaluation and security](docs/architecture/e5-ai-evaluation-security.md) |
| Java event processing      | [Event processing](docs/architecture/e6-java-event-processing.md)         |
| Kafka Streams              | [Streaming architecture](docs/architecture/e7-kafka-streaming.md)         |
| Streaming acceptance       | [Streaming closure evidence](docs/architecture/e7-formal-closure.json)    |
| MongoDB persistence        | [NoSQL acceptance evidence](docs/architecture/e8-formal-closure.json)     |
| Angular dashboard          | [Dashboard architecture](docs/architecture/e9-angular-dashboard.md)       |
| Latest acceptance          | [Dashboard closure evidence](docs/architecture/e9-formal-closure.json)    |

## 4. How can I run or inspect the demo?

### Prerequisites

- .NET 10 SDK
- Git
- Docker and Docker Compose
- PostgreSQL 17 with pgvector
- Python 3.12
- Ollama
- Java 21
- Node.js and npm for the Angular dashboard
- Kafka and MongoDB for the corresponding integration scenarios

Azure deployment is not required for local development.

### Clone and build

From PowerShell:

```powershell
git clone https://github.com/armsah/NexusAgent-AI.git
cd NexusAgent-AI

docker compose up -d

dotnet restore NexusAgent.slnx
dotnet build NexusAgent.slnx
```

The repository's Docker Compose configuration provisions PostgreSQL with pgvector on local port `15432`.

Configure the Development database and document-storage settings before starting the API.

### Run the API

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"

dotnet run --project src/NexusAgent.Api
```

The API exposes the following health endpoints:

| Endpoint        | Purpose              |
| --------------- | -------------------- |
| `/health`       | Application health   |
| `/health/ready` | Dependency readiness |

Development business endpoints are not exposed in Production or Staging.

### Configure local AI inference

Install Python 3.12 and Ollama, then download the required models.

```powershell
ollama pull qwen2.5:3b
ollama pull qwen3-embedding:4b
```

Create a Python virtual environment and install the inference dependencies.

```powershell
Push-Location services/nexusagent-ai

py -3.12 -m venv .venv

.\.venv\Scripts\python.exe -m pip install -r requirements.txt

Pop-Location
```

Generate a session credential for authenticated communication between the .NET application and the Python inference service.

```powershell
$bytes = New-Object byte[] 32
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()

try {
    $rng.GetBytes($bytes)
}
finally {
    $rng.Dispose()
}

$env:NEXUS_INFERENCE_API_KEY = [BitConverter]::ToString(
    $bytes
).Replace("-", "").ToLowerInvariant()
```

Start the inference service from the same PowerShell session.

```powershell
Start-Process powershell.exe -ArgumentList `
    '-NoExit', `
    '-File', `
    'services/nexusagent-ai/Start-LocalInference.ps1'
```

Configure the application to use local inference.

```powershell
$env:Embeddings__Provider = "LocalPython"
$env:GroundedAnswers__Provider = "LocalPython"
$env:ASPNETCORE_ENVIRONMENT = "Development"

dotnet run --project src/NexusAgent.Api
```

The inference service binds to `127.0.0.1:8001`.

Both services must inherit the same inference credential. Do not commit credentials or expose the local inference service publicly.

Multi-agent execution requires explicit development opt-in.

```powershell
$env:Agents__EnableDevelopmentExecution = "true"
```

Set this variable before starting the API when testing governed agent execution.

### Run automated tests

Run the .NET regression suite from the repository root.

```powershell
dotnet test NexusAgent.slnx -c Release
```

Run the Python evaluation and inference tests.

```powershell
Push-Location services/nexusagent-ai

.\.venv\Scripts\python.exe -m pytest -q

Pop-Location
```

Additional service-specific integration tests require their corresponding local dependencies and acceptance fixtures.

See the Java [event processing service](services/nexusagent-events), Angular [dashboard](services/nexusagent-dashboard) and associated architecture documentation for service-specific configuration and acceptance procedures.

### Repository structure

| Directory                        | Contents                                            |
| -------------------------------- | --------------------------------------------------- |
| `src/`                           | .NET application, domain, API and infrastructure    |
| `services/nexusagent-ai/`        | Python inference and evaluation service             |
| `services/nexusagent-events/`    | Java event processing and streaming                 |
| `services/nexusagent-dashboard/` | Angular monitoring dashboard                        |
| `tests/`                         | .NET unit, architecture and integration tests       |
| `infra/`                         | Infrastructure definitions                          |
| `docs/`                          | Architecture, security and acceptance documentation |
| `tools/`                         | Supporting development and verification utilities   |

### Azure infrastructure

Terraform definitions are maintained in [infra/terraform](infra/terraform).

The target Azure architecture includes managed application hosting, enterprise identity, AI inference, search, messaging, storage, networking and observability.

The infrastructure represents the intended cloud deployment architecture. Its presence in the repository does not establish successful production deployment or operational acceptance.

Operational documentation is maintained in [docs/runbooks](docs/runbooks).

## 5. Current limitations and next milestones

The current implementation covers governed retrieval, local AI inference, multi-agent orchestration, durable workflows, approval controls, event processing, NoSQL persistence and an Angular monitoring dashboard.

Engineering stages E0–E9 have been completed within their documented local acceptance scope.

The latest recorded completion register status is 23 closed requirements and 18 open requirements.

### Production identity and authorization

The next engineering milestone is production authentication and trusted caller integration.

This includes enterprise identity, endpoint authorization, trusted requester and approver binding, and further REST contract verification.

### Deployment and automation

Remaining infrastructure work includes:

- Docker and Kubernetes deployment acceptance.
- Ansible configuration automation.
- GitHub Actions and Jenkins CI/CD.
- Distributed telemetry and trace export.
- Azure infrastructure and AI service validation.
- Production networking and deployment security.
- Cloud cost attribution and budget controls.

### Operational readiness

Production streaming cutover and historical migration remain unauthorized.

Further verification is required for historical cross-system reconciliation, active inference interruption, production recovery and distributed consistency.

The recorded frontend dependency assessment identified 16 moderate development dependency findings. These remain tracked for dependency remediation.

Production-level availability, capacity testing, disaster recovery, rollback procedures and operational service-level objectives require further acceptance.

### Final acceptance

The platform is not currently authorized for production release.

The remaining engineering stages must be implemented, integrated, tested and documented before final project acceptance.

Detailed outstanding requirements and closure criteria are maintained in the [completion register](docs/architecture/completion-register.md).

Historical implementation records and acceptance evidence remain available in [docs/architecture](docs/architecture) and the repository's Git history.
