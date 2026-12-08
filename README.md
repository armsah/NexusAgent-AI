# NexusAgent AI

Enterprise-grade agentic RAG platform designed for secure document retrieval, grounded AI responses and governed autonomous workflows.

**.NET 10 · Python · Java 21 · Angular · PostgreSQL · pgvector · Kafka Streams · MongoDB · Terraform · Azure**

## 1. What problem is solved?

Enterprise AI systems must retrieve sensitive information without crossing tenant boundaries, generate verifiable answers and prevent autonomous agents from bypassing authorization policies.

NexusAgent AI addresses these challenges through:

- Tenant-isolated document ingestion and hybrid retrieval.
- Grounded AI responses with independent citation verification.
- Policy-driven multi-agent orchestration.
- Durable workflows with human approval and cancellation.
- Recoverable event processing and operational monitoring.

The platform separates AI reasoning from authorization, persistence and execution authority.

## 2. What is the architecture?

### System architecture

```mermaid
flowchart TB
    U["Enterprise users"]
    UI["Angular<br/>Workflow dashboard"]

    subgraph APP["Application and governance"]
        API[".NET 10 API<br/>Authorization and validation"]
        AG["Agent orchestration<br/>Policy and verification"]
        WF["Durable workflows<br/>Human approval"]
    end

    subgraph AI["AI inference"]
        PY["Python / FastAPI"]
        LLM["Ollama<br/>Generation and embeddings"]
    end

    subgraph DATA["Authoritative persistence"]
        PG[("PostgreSQL / pgvector<br/>Documents, vectors and workflow state")]
    end

    subgraph EVENT["Event processing and projections"]
        K["Apache Kafka"]
        J["Java 21 / Kafka Streams<br/>Event processing and analytics"]
        M[("MongoDB<br/>Artifacts and projections")]
    end

    U --> UI --> API
    API --> AG
    API --> WF
    AG --> PY --> LLM
    AG --> PG
    WF --> PG
    PG -->|"Durable publication"| K
    K --> J --> M

    classDef client fill:#DBEAFE,stroke:#2563EB,color:#172554
    classDef app fill:#E0E7FF,stroke:#4F46E5,color:#1E1B4B
    classDef ai fill:#CCFBF1,stroke:#0D9488,color:#134E4A
    classDef data fill:#F1F5F9,stroke:#475569,color:#0F172A
    classDef event fill:#FEF3C7,stroke:#D97706,color:#78350F

    class U,UI client
    class API,AG,WF app
    class PY,LLM ai
    class PG,M data
    class K,J event
```

PostgreSQL remains the authoritative source for tenant admission and workflow state. Kafka Streams supports recoverable event processing, while MongoDB maintains governed artifacts and derived projections.

### Governed agent execution

```mermaid
flowchart TD
    R["User request"]
    A{"Authorized?"}
    S["Supervisor agent<br/>Bounded execution planning"]
    P["Policy agent<br/>Permission and policy evaluation"]
    K["Knowledge agent<br/>Tenant-scoped hybrid retrieval"]
    V["Verifier agent<br/>Evidence and citation validation"]
    H{"Human approval required?"}
    Q["Durable approval request"]
    D{"Approved?"}
    E["Governed execution"]
    O["Grounded response or result"]
    X["Reject or stop"]
    DB[("Durable checkpoints<br/>Execution state and audit records")]

    R --> A
    A -->|Yes| S
    A -->|No| X
    S --> P
    P -->|Allowed| K
    P -->|Denied| X
    K --> V
    V -->|Verified| H
    V -->|Rejected| X
    H -->|No| E
    H -->|Yes| Q --> D
    D -->|Yes| E
    D -->|No| X
    E --> O

    S -.-> DB
    Q -.-> DB
    E -.-> DB

    classDef process fill:#DBEAFE,stroke:#2563EB,color:#172554
    classDef decision fill:#FEF3C7,stroke:#D97706,color:#78350F
    classDef success fill:#DCFCE7,stroke:#16A34A,color:#14532D
    classDef reject fill:#FEE2E2,stroke:#DC2626,color:#7F1D1D
    classDef storage fill:#F1F5F9,stroke:#475569,color:#0F172A

    class R,S,P,K,V,Q,E process
    class A,H,D decision
    class O success
    class X reject
    class DB storage
```

The diagrams represent logical component relationships and governance decisions rather than an exact runtime call sequence.

The application has been verified within its documented local acceptance scope. Terraform defines the target Azure infrastructure; production deployment remains outstanding.

[Architecture documentation](docs/architecture/architecture.md) · [Azure infrastructure](infra/terraform)

## 3. What senior engineering problems are solved?

| Engineering challenge      | Implemented solution                                                              |
| -------------------------- | --------------------------------------------------------------------------------- |
| Tenant isolation           | Scoped retrieval, ownership checks and deny-by-default authorization              |
| AI hallucinations          | Grounded generation and independent citation verification                         |
| AI security                | Security holdout evaluation, authenticated inference and bounded execution        |
| Multi-agent coordination   | Typed execution contracts, policy evaluation and controlled orchestration         |
| Workflow durability        | Transactional checkpoints, resumable execution, lease fencing and idempotency     |
| Human oversight            | Persisted approval decisions and governed cancellation                            |
| Distributed consistency    | Transactional outbox and durable publication journals                             |
| Event reliability          | Kafka Streams exactly-once processing, deduplication and ordered event handling   |
| Failure recovery           | Process-crash acceptance, replay and changelog restoration                        |
| Cross-language integration | Versioned .NET and Java event contracts                                           |
| NoSQL consistency          | Immutable artifacts, optimistic concurrency and logical source-version protection |
| Operational visibility     | Angular workflow monitoring, approval and execution controls                      |

### Automated verification

| Test suite | Verified tests |
| ---------- | -------------: |
| C# / .NET  |            408 |
| Python     |            151 |
| Java       |            338 |
| Angular    |             57 |
| Playwright |             16 |
| **Total**  |        **970** |

The recorded inventory combines a 968-test regression with two additional passing HTTP integration tests.

Detailed engineering evidence:

- [Agent orchestration](docs/architecture/e3-multi-agent-orchestration.md)
- [Durable execution](docs/architecture/e4-durable-agent-execution.md)
- [AI evaluation and security](docs/architecture/e5-ai-evaluation-security.md)
- [Kafka Streams acceptance](docs/architecture/e7-formal-closure.json)
- [MongoDB acceptance](docs/architecture/e8-formal-closure.json)
- [Dashboard acceptance](docs/architecture/e9-formal-closure.json)

## 4. How can I run or inspect the demo?

The local backend requires .NET 10, Docker and configured Development database and document-storage settings.

```powershell
git clone https://github.com/armsah/NexusAgent-AI.git
cd NexusAgent-AI

docker compose up -d

dotnet restore NexusAgent.slnx
dotnet build NexusAgent.slnx
dotnet run --project src/NexusAgent.Api
```

PostgreSQL with pgvector is exposed locally on port `15432`.

Health endpoints: `/health` and `/health/ready`.

Run the .NET tests:

```powershell
dotnet test NexusAgent.slnx -c Release
```

Local AI inference requires Python 3.12, Ollama and a shared inference credential. Multi-agent execution requires explicit development opt-in.

| Component              | Documentation                                          |
| ---------------------- | ------------------------------------------------------ |
| .NET backend           | [src](src)                                             |
| Python inference       | [Inference setup](docs/architecture/e2-offline-llm.md) |
| Java event processing  | [Event service](services/nexusagent-events)            |
| Angular dashboard      | [Dashboard](services/nexusagent-dashboard)             |
| Infrastructure         | [Terraform](infra/terraform)                           |
| Operational procedures | [Runbooks](docs/runbooks)                              |

Azure deployment is not required for local development.

## 5. Current limitations and next milestones

Engineering stages E0–E9 are closed within their documented local acceptance scope. The completion register records 23 closed and 18 open requirements.

Remaining work includes:

- Production authentication and trusted caller authorization.
- Docker, Kubernetes and Ansible deployment automation.
- GitHub Actions, Jenkins and distributed observability.
- Azure deployment, networking and cost controls.
- Production load testing, disaster recovery and operational acceptance.

Historical streaming migration, active inference interruption, distributed atomicity and production release readiness are not established.

[Completion register](docs/architecture/completion-register.md) · [Engineering evidence](docs/architecture)
