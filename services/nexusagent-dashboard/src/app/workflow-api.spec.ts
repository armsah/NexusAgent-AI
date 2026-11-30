import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import {
  WorkflowApi,
  decodeWorkflow,
  isTerminal,
  isWorkflowId,
  workflowStatuses,
} from './workflow-api';

const id = 'aabbccdd-1234-4567-89ab-0123456789ab';

function response() {
  return {
    id,
    requesterId: 'local-developer',
    tenantId: 'local-development',
    request: 'Inspect governed workflow',
    status: 'Created',
    createdAtUtc: '2026-11-30T12:00:00Z',
    updatedAtUtc: '2026-11-30T12:00:00Z',
    failureReason: null,
    steps: [],
  };
}

describe('Workflow contract', () => {
  it('accepts a valid workflow', () => {
    expect(decodeWorkflow(response()).id).toBe(id);
  });

  it('rejects unknown status', () => {
    expect(() => decodeWorkflow({
      ...response(), status: 'Unknown',
    })).toThrow();
  });

  it('rejects numeric status', () => {
    expect(() => decodeWorkflow({
      ...response(), status: 0,
    })).toThrow();
  });

  it('rejects missing tenant', () => {
    expect(() => decodeWorkflow({
      ...response(), tenantId: undefined,
    })).toThrow();
  });

  it('rejects malformed steps', () => {
    expect(() => decodeWorkflow({
      ...response(), steps: {},
    })).toThrow();
  });

  it('rejects invalid timestamps', () => {
    expect(() => decodeWorkflow({
      ...response(), updatedAtUtc: 'invalid',
    })).toThrow();
  });

  it('rejects malformed step identity', () => {
    expect(() => decodeWorkflow({
      ...response(), steps: [{ id: 'invalid' }],
    })).toThrow();
  });

  it('rejects null workflow responses', () => {
    expect(() => decodeWorkflow(null)).toThrow();
  });

  it('validates workflow UUIDs', () => {
    expect(isWorkflowId(id)).toBe(true);
    expect(isWorkflowId('../admin')).toBe(false);
    expect(isWorkflowId('00000000-0000-0000-0000-000000000000')).toBe(false);
  });

  it('classifies all terminal states', () => {
    expect(workflowStatuses.filter(isTerminal)).toEqual([
      'Completed', 'Failed', 'Cancelled', 'Rejected',
    ]);
  });
});

describe('Workflow API', () => {
  let api: WorkflowApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(WorkflowApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('creates without accepting client identity', () => {
    api.create('  Test request  ').subscribe(workflow => {
      expect(workflow.id).toBe(id);
    });

    const request = http.expectOne('/api/workflows/');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ request: 'Test request' });
    request.flush(response());
  });

  it('rejects blank requests before network access', () => {
    expect(() => api.create('   ')).toThrow();
    http.expectNone('/api/workflows/');
  });

  it('rejects oversized requests', () => {
    expect(() => api.create('x'.repeat(4001))).toThrow();
    http.expectNone('/api/workflows/');
  });

  it('retrieves a workflow by UUID', () => {
    api.get(id).subscribe(workflow => expect(workflow.id).toBe(id));
    const request = http.expectOne(`/api/workflows/${id}`);
    expect(request.request.method).toBe('GET');
    request.flush(response());
  });

  it('rejects path injection before network access', () => {
    expect(() => api.get('../admin')).toThrow();
    http.expectNone(() => true);
  });

  it('rejects a mismatched response identity', () => {
    let rejected = false;

    api.get(id).subscribe({
      next: () => { throw new Error('Unexpected successful response'); },
      error: () => { rejected = true; },
    });

    http.expectOne(`/api/workflows/${id}`).flush({
      ...response(),
      id: 'ffffffff-1234-4567-89ab-0123456789ab',
    });

    expect(rejected).toBe(true);
  });

  it('propagates access denial without fabricating a workflow', () => {
    let status = 0;

    api.get(id).subscribe({
      next: () => { throw new Error('Unexpected successful response'); },
      error: error => { status = error.status; },
    });

    http.expectOne(`/api/workflows/${id}`).flush(null, {
      status: 404,
      statusText: 'Not Found',
    });

    expect(status).toBe(404);
  });
});