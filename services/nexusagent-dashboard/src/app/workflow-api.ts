import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map, timeout } from 'rxjs';

export const workflowStatuses = [
  'Created',
  'Running',
  'WaitingForApproval',
  'Completed',
  'Failed',
  'Cancelled',
  'Rejected',
] as const;

export type WorkflowStatus = typeof workflowStatuses[number];

export interface WorkflowStep {
  readonly id: string;
  readonly name: string;
  readonly startedAtUtc: string;
  readonly completedAtUtc: string | null;
  readonly outcome: string | null;
}

export interface Workflow {
  readonly id: string;
  readonly requesterId: string;
  readonly tenantId: string;
  readonly request: string;
  readonly status: WorkflowStatus;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
  readonly failureReason: string | null;
  readonly steps: readonly WorkflowStep[];
}

export function isWorkflowId(value: string): boolean {
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
    && value !== '00000000-0000-0000-0000-000000000000';
}

function object(value: unknown): Record<string, unknown> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    throw new Error('Invalid API response.');
  }
  return value as Record<string, unknown>;
}

function text(value: unknown): string {
  if (typeof value !== 'string' || value.trim().length === 0) {
    throw new Error('Invalid API text field.');
  }
  return value;
}

function nullableText(value: unknown): string | null {
  return value === null ? null : text(value);
}

function identifier(value: unknown): string {
  const id = text(value);
  if (!isWorkflowId(id)) {
    throw new Error('Invalid API identifier.');
  }
  return id;
}

function timestamp(value: unknown): string {
  const result = text(value);
  if (!Number.isFinite(Date.parse(result))) {
    throw new Error('Invalid API timestamp.');
  }
  return result;
}

export function decodeWorkflow(value: unknown): Workflow {
  const data = object(value);
  const status = text(data['status']);

  if (!(workflowStatuses as readonly string[]).includes(status)) {
    throw new Error('Unknown workflow status.');
  }

  if (!Array.isArray(data['steps'])) {
    throw new Error('Invalid workflow steps.');
  }

  const steps = data['steps'].map((raw: unknown): WorkflowStep => {
    const step = object(raw);
    return {
      id: identifier(step['id']),
      name: text(step['name']),
      startedAtUtc: timestamp(step['startedAtUtc']),
      completedAtUtc: step['completedAtUtc'] === null
        ? null : timestamp(step['completedAtUtc']),
      outcome: nullableText(step['outcome']),
    };
  });

  if (new Set(steps.map(step => step.id)).size !== steps.length) {
    throw new Error('Duplicate workflow step identifier.');
  }

  return {
    id: identifier(data['id']),
    requesterId: text(data['requesterId']),
    tenantId: text(data['tenantId']),
    request: text(data['request']),
    status: status as WorkflowStatus,
    createdAtUtc: timestamp(data['createdAtUtc']),
    updatedAtUtc: timestamp(data['updatedAtUtc']),
    failureReason: nullableText(data['failureReason']),
    steps,
  };
}

export function isTerminal(status: WorkflowStatus): boolean {
  return status === 'Completed' || status === 'Failed'
    || status === 'Cancelled' || status === 'Rejected';
}

@Injectable({ providedIn: 'root' })
export class WorkflowApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/workflows';

  create(request: string): Observable<Workflow> {
    const normalized = request.trim();

    if (!normalized || normalized.length > 4000) {
      throw new Error('Request must contain 1-4000 characters.');
    }

    return this.http.post<unknown>(`${this.base}/`, {
      request: normalized,
    }).pipe(timeout(15000), map(decodeWorkflow));
  }

  get(id: string): Observable<Workflow> {
    if (!isWorkflowId(id)) {
      throw new Error('Invalid workflow identifier.');
    }

    return this.http.get<unknown>(`${this.base}/${id}`).pipe(
      timeout(15000),
      map(decodeWorkflow),
      map(workflow => {
        if (workflow.id.toLowerCase() !== id.toLowerCase()) {
          throw new Error('Workflow response identity mismatch.');
        }
        return workflow;
      }),
    );
  }
}