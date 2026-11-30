import { describe, expect, it, beforeEach, afterEach } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import {
  provideHttpClientTesting,
  HttpTestingController
} from '@angular/common/http/testing';
import { ApprovalApi, decodeApproval } from './approval-api';

const id = '18bf1fb4-662c-42d6-b0ca-80c9e4f12c4c';

const valid = {
  approvalId: id,
  workflowId: '28bf1fb4-662c-42d6-b0ca-80c9e4f12c4c',
  tenantId: 'local-development',
  requesterId: 'local-developer',
  toolName: 'governed-tool',
  payloadDigest: 'A'.repeat(64),
  risk: 'High',
  status: 'Pending',
  approverId: null,
  createdAt: '2026-11-30T12:00:00Z',
  expiresAt: '2026-11-30T13:00:00Z',
  canDecide: true
};

describe('approval decoder', () => {
  it('accepts a valid approval', () => {
    expect(decodeApproval(valid, id).approvalId).toBe(id);
  });

  it('rejects another tenant', () => {
    expect(() => decodeApproval(
      { ...valid, tenantId: 'another-tenant' }, id
    )).toThrow();
  });

  it('rejects another requester', () => {
    expect(() => decodeApproval(
      { ...valid, requesterId: 'another-user' }, id
    )).toThrow();
  });

  it('rejects an invalid digest', () => {
    expect(() => decodeApproval(
      { ...valid, payloadDigest: 'invalid' }, id
    )).toThrow();
  });

  it('rejects an unknown status', () => {
    expect(() => decodeApproval(
      { ...valid, status: 'Unknown' }, id
    )).toThrow();
  });

  it('rejects actionable terminal approvals', () => {
    expect(() => decodeApproval(
      { ...valid, status: 'Denied' }, id
    )).toThrow();
  });

  it('rejects a mismatched approval identity', () => {
    expect(() => decodeApproval(valid, valid.workflowId)).toThrow();
  });

  it('rejects malformed expiry', () => {
    expect(() => decodeApproval(
      { ...valid, expiresAt: 'invalid' }, id
    )).toThrow();
  });
});

describe('ApprovalApi', () => {
  let api: ApprovalApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    api = TestBed.inject(ApprovalApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('discovers workflow-bound approvals', () => {
    api.discover(valid.workflowId).subscribe(value => {
      expect(value.length).toBe(1);
      expect(value[0].approvalId).toBe(id);
    });

    http.expectOne(
      `/api/dashboard/workflows/${valid.workflowId}/approvals`
    ).flush([valid]);
  });

  it('accepts an empty discovery result', () => {
    api.discover(valid.workflowId).subscribe(value =>
      expect(value).toEqual([])
    );

    http.expectOne(
      `/api/dashboard/workflows/${valid.workflowId}/approvals`
    ).flush([]);
  });

  it('rejects approvals belonging to another workflow', () => {
    api.discover(id).subscribe({
      next: () => { throw new Error('Unexpected success'); },
      error: error => expect(error.message).toContain(
        'Approval workflow mismatch'
      )
    });

    http.expectOne(
      `/api/dashboard/workflows/${id}/approvals`
    ).flush([valid]);
  });

  it('rejects duplicate approval identities', () => {
    api.discover(valid.workflowId).subscribe({
      next: () => { throw new Error('Unexpected success'); },
      error: error => expect(error.message).toContain(
        'Duplicate approval identities'
      )
    });

    http.expectOne(
      `/api/dashboard/workflows/${valid.workflowId}/approvals`
    ).flush([valid, valid]);
  });

  it('rejects invalid discovery identifiers', () => {
    expect(() => api.discover('../invalid')).toThrow();
  });

  it('reads the capability', () => {
    api.capability().subscribe(value => expect(value).toBe(false));

    http.expectOne('/api/dashboard/approval-capability')
      .flush({ enabled: false });
  });

  it('retrieves an approval', () => {
    api.get(id).subscribe(value => expect(value.approvalId).toBe(id));

    const request = http.expectOne(`/api/dashboard/approvals/${id}`);
    expect(request.request.method).toBe('GET');
    request.flush(valid);
  });

  it('submits only the boolean decision', () => {
    api.decide(id, true).subscribe(value =>
      expect(value.status).toBe('Approved')
    );

    const request = http.expectOne(
      `/api/dashboard/approvals/${id}/decision`
    );

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ approved: true });

    request.flush({
      ...valid,
      status: 'Approved',
      canDecide: false,
      approverId: 'local-dashboard-approver'
    });
  });

  it('rejects path injection before sending HTTP', () => {
    expect(() => api.get('../other')).toThrow();
  });

  it('propagates a decision conflict without retrying', () => {
    api.decide(id, false).subscribe({
      next: () => { throw new Error('Unexpected success'); },
      error: error => expect(error.status).toBe(409)
    });

    http.expectOne(`/api/dashboard/approvals/${id}/decision`)
      .flush(null, { status: 409, statusText: 'Conflict' });
  });
});