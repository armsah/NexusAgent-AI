const app = db.getSiblingDB("nexusagent_artifacts");

assert.commandWorked(app.runCommand({
    updateRole: "nexusagentArtifactWriter",
    privileges: [
        {
            resource: {
                db: "nexusagent_artifacts",
                collection: "tenant_analytics"
            },
            actions: ["find", "insert", "update"]
        },
        {
            resource: {
                db: "nexusagent_artifacts",
                collection: "agent_artifacts"
            },
            actions: ["find", "insert"]
        }
    ],
    roles: []
}));

assert.commandWorked(app.runCommand({
    collMod: "agent_artifacts",
    validator: {
        $jsonSchema: {
            bsonType: "object",
            required: [
                "tenantId", "artifactId", "artifactType",
                "schemaVersion", "payload", "payloadSha256"
            ],
            properties: {
                tenantId: {
                    bsonType: "string", minLength: 1, maxLength: 256
                },
                artifactId: {
                    bsonType: "string", minLength: 1, maxLength: 128
                },
                artifactType: {
                    bsonType: "string", minLength: 1, maxLength: 64
                },
                schemaVersion: {enum: [1]},
                payload: {
                    bsonType: "string", minLength: 1, maxLength: 262144
                },
                payloadSha256: {
                    bsonType: "string", pattern: "^[a-f0-9]{64}$"
                }
            }
        }
    },
    validationLevel: "strict",
    validationAction: "error"
}));

print("MONGODB_IMMUTABILITY_ENFORCED");
