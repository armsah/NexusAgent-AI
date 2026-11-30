# E10 - REST integration and production security

## Implementation gates

| Stage | Deliverable | Status |
|---|---|---|
| E10.1 | Authentication and trusted identity foundation | OPEN |
| E10.2 | Trusted workflow, document and retrieval authorization | OPEN |
| E10.3 | Governed agent and approval authorization | OPEN |
| E10.4 | REST contracts, request protection and dashboard authentication | OPEN |
| E10.5 | Integrated acceptance, regression and formal closure | OPEN |

## Mandatory completion-register obligations

- CR-004: Trusted identity and authentication.
- CR-019: REST API integration.
- CR-020: Production authentication and authorization.
- CR-035: Production request-size enforcement, including E10 obligations.
- CR-040: Trusted approver authentication.
- CR-041: Trusted requester binding for retrieval.

Existing register requirements remain authoritative.

## E10.1 implementation

JWT bearer authentication is configured with HTTPS metadata,
issuer, audience, signature and lifetime validation.

The authenticated identity requires exact single-valued tenant_id
and sub claims. Caller, approver and agent-executor policies
are independently defined.

The identity endpoint is registered only when authentication
authority and audience are configured.

Configuration:

- Authentication__Authority
- Authentication__Audience

Application roles:

- NexusAgent.Approver
- NexusAgent.AgentExecutor

## E10.1 acceptance

- Release build: passed.
- Trusted identity tests: 15 passed.
- Existing production hardening tests: 5 passed.
- Signed-token HTTP acceptance: pending.
- Invalid token and role-policy HTTP acceptance: pending.
- External identity-provider compatibility: pending.

Production business endpoints remain subject to their existing
environment restrictions until trusted authorization integration
is implemented and verified.

## Closure policy

No mandatory E10 requirement may remain incomplete at closure.
All applicable register obligations must be reconciled against
their original requirements and verified acceptance evidence.

Production deployment and cloud expenditure are not authorized.