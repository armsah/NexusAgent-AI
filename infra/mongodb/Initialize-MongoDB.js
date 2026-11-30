const app = db.getSiblingDB("nexusagent_artifacts");

app.createCollection("tenant_analytics", {
    validator: {
        $jsonSchema: {
            bsonType: "object",
            required: ["tenantId", "generation", "schemaVersion"],
            properties: {
                tenantId: {bsonType: "string", minLength: 1, maxLength: 256},
                generation: {enum: ["v2"]},
                schemaVersion: {enum: [1]}
            }
        }
    },
    validationLevel: "strict",
    validationAction: "error"
});

app.tenant_analytics.createIndex(
    {tenantId: 1, generation: 1},
    {unique: true, name: "uq_tenant_generation"}
);

app.createCollection("agent_artifacts", {
    validator: {
        $jsonSchema: {
            bsonType: "object",
            required: ["tenantId", "artifactId", "artifactType", "schemaVersion", "payload", "payloadSha256"],
            properties: {
                tenantId: {bsonType: "string", minLength: 1, maxLength: 256},
                artifactId: {bsonType: "string", minLength: 1, maxLength: 128},
                artifactType: {bsonType: "string", minLength: 1, maxLength: 64},
                payload: {bsonType: "string", minLength: 1, maxLength: 262144},
                payloadSha256: {bsonType: "string", pattern: "^[a-f0-9]{64}$"},
                schemaVersion: {enum: [1]}
            }
        }
    },
    validationLevel: "strict",
    validationAction: "error"
});

app.agent_artifacts.createIndex(
    {tenantId: 1, artifactId: 1},
    {unique: true, name: "uq_tenant_artifact"}
);

app.createRole({
    role: "nexusagentArtifactWriter",
    privileges: [
        {
            resource: {db: "nexusagent_artifacts", collection: "tenant_analytics"},
            actions: ["find", "insert", "update"]
        },
        {
            resource: {db: "nexusagent_artifacts", collection: "agent_artifacts"},
            actions: ["find", "insert"]
        }
    ],
    roles: []
});

print("MONGODB_SCHEMA_INITIALIZED");
