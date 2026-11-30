import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import {
  provideHttpClientTesting,
  HttpTestingController
} from '@angular/common/http/testing';
import {
  ExecutionApi, decodeExecution, decodeExecutionResult
} from './execution-api';

const id = '18bf1fb4-662c-42d6-b0ca-80c9e4f12c4c';

const state = {
  executionId: id,
  workflowId: id,
  status: 'Running',
  nextStage: 2,
  attemptCount: 1,
  deadlineAt: '2026-11-30T18:00:00Z',
  failureCode: null
};

const result = {
  succeeded: true,
  answer: 'Verified result.',
  stages: [{ agentName: 'supervisor', succeeded: true }]
};

describe('Execution contracts', () => {
  it('accepts a valid execution state', () => {
    expect(decodeExecution(state, id).status).toBe('Running');
  });

  it('rejects mismatched workflow identity', () => {
    expect(() => decodeExecution({
      ...state,
      workflowId: '28bf1fb4-662c-42d6-b0ca-80c9e4f12c4c'
    }, id)).toThrow();
  });

  it('rejects unknown status', () => {
    expect(() => decodeExecution({
      ...state, status: 'Unknown'
    }, id)).toThrow();
  });

  it('rejects invalid stage index', () => {
    expect(() => decodeExecution({
      ...state, nextStage: 5
    }, id)).toThrow();
  });

  it('rejects malformed deadlines', () => {
    expect(() => decodeExecution({
      ...state, deadlineAt: 'invalid'
    }, id)).toThrow();
  });

  it('accepts a valid result', () => {
    expect(decodeExecutionResult(result).succeeded).toBe(true);
  });

  it('rejects an unauthorized agent name', () => {
    expect(() => decodeExecutionResult({
      ...result,
      stages: [{ agentName: 'unknown', succeeded: true }]
    })).toThrow();
  });
});

describe('ExecutionApi', () => {
  let api: ExecutionApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    api = TestBed.inject(ExecutionApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('executes without browser-supplied identity', () => {
    api.execute(id).subscribe(value =>
      expect(value?.succeeded).toBe(true)
    );

    const request = http.expectOne(
      `/api/workflows/${id}/agents/execute`
    );

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeNull();
    request.flush(result);
  });

  it('handles accepted asynchronous execution', () => {
    api.execute(id).subscribe(value => expect(value).toBeNull());

    http.expectOne(
      `/api/workflows/${id}/agents/execute`
    ).flush({
      executionId: id,
      status: 'Running',
      nextStage: 1,
      deadlineAt: state.deadlineAt
    }, { status: 202, statusText: 'Accepted' });
  });

  it('inspects the stable execution identifier', () => {
    api.inspect(id).subscribe(value =>
      expect(value.executionId).toBe(id)
    );

    http.expectOne(
      `/api/workflows/${id}/agents/executions/${id}`
    ).flush(state);
  });

  it('cancels using the governed endpoint', () => {
    api.cancel(id).subscribe();

    const request = http.expectOne(
      `/api/workflows/${id}/agents/executions/${id}/cancel`
    );

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeNull();
    request.flush(null, {
      status: 204,
      statusText: 'No Content'
    });
  });

  it('rejects path injection', () => {
    expect(() => api.execute('../invalid')).toThrow();
  });
});