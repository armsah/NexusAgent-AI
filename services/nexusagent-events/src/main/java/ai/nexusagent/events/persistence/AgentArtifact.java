package ai.nexusagent.events.persistence;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.Objects;

public record AgentArtifact(
        String tenantId,
        String artifactId,
        String artifactType,
        String payload) {

    public static final int MAX_PAYLOAD_BYTES = 262144;

    public AgentArtifact {
        validateIdentity(tenantId, 256);
        validateIdentity(artifactId, 128);
        validateIdentity(artifactType, 64);

        Objects.requireNonNull(payload, "Payload required");

        if (payload.isBlank()
                || payload.getBytes(StandardCharsets.UTF_8).length
                    > MAX_PAYLOAD_BYTES) {
            throw new IllegalArgumentException(
                    "Invalid artifact payload size");
        }
    }

    static void validateIdentity(String value, int maximum) {
        if (value == null || value.isBlank()
                || value.length() > maximum
                || !value.equals(value.strip())
                || value.codePoints().anyMatch(Character::isISOControl)) {
            throw new IllegalArgumentException(
                    "Invalid artifact identity");
        }
    }

    public String payloadSha256() {
        try {
            return HexFormat.of().formatHex(
                    MessageDigest.getInstance("SHA-256")
                            .digest(payload.getBytes(
                                    StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException ex) {
            throw new IllegalStateException(ex);
        }
    }
}
