# E738-04 — Durable streaming recovery policy

## Scope

This policy governs NexusAgent Kafka Streams recovery,
state retention and prospective generation initialization.

The supported recovery boundary is the retained, verified
prospective event history. Complete historical reconstruction
of the legacy generation is not established.

## Mandatory retention

| Resource | Required policy |
|---|---|
| Document event source | Delete policy; unlimited time and size retention |
| Workflow event source | Delete policy; unlimited time and size retention |
| Durable state changelogs | Compaction without independent time-based deletion |
| Event identity state | No independent identity expiration |
| Aggregate ordering state | Preserve accepted ordering history |
| Pending aggregate state | Preserve unresolved events |
| Tenant analytics state | Preserve recoverable materialized state |

Independent identity expiration is prohibited because it
would permit previously accepted events to be counted again.

Administrative deletion, retention reductions and offset
resets are not routine maintenance operations.

## Established-generation restart

1. Stop the application cleanly.
2. Preserve source topics, internal topics and committed offsets.
3. Verify the configured generation, application ID and topic binding.
4. Verify broker retention requirements.
5. Verify durable state inventory and retained offset boundaries.
6. Reject continuation if required history or checkpoints are missing.
7. Restart using the established application ID.
8. Restore durable state from changelogs.
9. Verify recovery and duplicate-event suppression.

Continuation must not silently reset missing offsets.

## Fresh prospective generation

A new generation may be initialized only when its application
topics and local state are empty, its inventory is complete,
and explicit initialization approval has been supplied.

A new generation is not evidence of complete historical migration.

The legacy generation must remain preserved unless a separate,
authoritative reconciliation establishes safe migration.

## Pristine checkpoint preparation

Checkpoint preparation is permitted only for missing checkpoints
on verified pristine partitions with beginning and end offsets
both equal to zero.

Existing checkpoints must not be overwritten.

The application consumer group must be inactive.

## Independent rebuild

Independent rebuilds must use isolated topics, application IDs
and local state directories.

Only verified source history may be used.

Compare rebuilt materializations and duplicate-event behavior
before accepting the result.

Do not replace an operational generation with an isolated
acceptance materialization.

## Historical migration restrictions

Historical migration remains prohibited where authoritative
event history is incomplete or conflicting.

Prospective initialization does not authorize migration of
existing aggregate lifecycles or pending publication journals.

A future migration must establish exact event identity,
aggregate continuity, publication-journal reconciliation,
complete retained history and an approved cutover boundary.

## Synthetic and unverified records

Preserve original records.

Operational exports must exclude unverified tenant identities
by default. Registered acceptance identities override admission.

No deletion or tombstone is authorized solely by a tenant name,
topic name, naming convention or missing authoritative reference.

## Verified implementation

- StreamRetentionPolicy
- BrokerRetentionGuard
- ProductionRecoveryGuard
- StreamInitializationPolicy
- RecoveryBaselinePolicy
- PristineCheckpointInitializer
- StreamGeneration
- StreamRuntime

## Existing acceptance evidence

- e738-materialized-baseline.json
- e738-cross-language-rebuild.json
- e738-live-operational-generation.json
- e738-spring-operational-recovery.json
- e738-final-disposition.json

## Operational limitations

The current local broker uses single-replica storage.
This does not establish production high availability.

Legacy historical completeness is not established.
No production migration or cutover is authorized by this policy.

Registry authority and durability are addressed separately
under E738-06.

Cloud expenditure: EUR 0.
