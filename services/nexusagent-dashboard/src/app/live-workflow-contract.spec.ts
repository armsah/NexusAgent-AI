import { decodeWorkflow } from './workflow-api';
import {
  liveCreatedResponse,
  liveRetrievedResponse,
} from './testing/live-workflow-responses';

describe('Captured live backend workflow contract', () => {
  it('decodes the actual workflow creation response', () => {
    const workflow = decodeWorkflow(liveCreatedResponse);

    expect(workflow.id).toBe(liveCreatedResponse.id);
    expect(workflow.status).toBe('Created');
    expect(workflow.request).toBe(liveCreatedResponse.request);
    expect(workflow.tenantId).toBe('local-development');
    expect(workflow.requesterId).toBe('local-developer');
    expect(workflow.failureReason).toBeNull();
    expect(workflow.steps).toEqual([]);
  });

  it('decodes the actual PostgreSQL-backed retrieval response', () => {
    const workflow = decodeWorkflow(liveRetrievedResponse);

    expect(workflow.id).toBe(liveCreatedResponse.id);
    expect(workflow.request).toBe(liveCreatedResponse.request);
    expect(workflow.status).toBe('Created');
    expect(workflow.failureReason).toBeNull();
    expect(workflow.steps).toEqual([]);
  });

  it('preserves actual timestamps across database precision differences', () => {
    const created = decodeWorkflow(liveCreatedResponse);
    const retrieved = decodeWorkflow(liveRetrievedResponse);

    expect(Number.isFinite(Date.parse(created.createdAtUtc))).toBe(true);
    expect(Number.isFinite(Date.parse(retrieved.createdAtUtc))).toBe(true);

    expect(Date.parse(created.createdAtUtc))
      .toBe(Date.parse(retrieved.createdAtUtc));

    expect(Date.parse(created.updatedAtUtc))
      .toBe(Date.parse(retrieved.updatedAtUtc));
  });

  it('preserves server-controlled identity across creation and retrieval', () => {
    const created = decodeWorkflow(liveCreatedResponse);
    const retrieved = decodeWorkflow(liveRetrievedResponse);

    expect(created.id).toBe(retrieved.id);
    expect(created.tenantId).toBe(retrieved.tenantId);
    expect(created.requesterId).toBe(retrieved.requesterId);
  });
});
