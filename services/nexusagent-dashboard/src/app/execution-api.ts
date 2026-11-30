import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { map, timeout } from 'rxjs';
import { isWorkflowId } from './workflow-api';

export interface ExecutionState {
  executionId: string;
  workflowId: string;
  status: string;
  nextStage: number;
  attemptCount: number;
  deadlineAt: string;
  failureCode: string | null;
}

export interface ExecutionResult {
  succeeded: boolean;
  answer: string;
  stages: { agentName: string; succeeded: boolean }[];
}

export function decodeExecution(
  value: unknown,
  workflowId: string
): ExecutionState {
  if (!value || typeof value !== 'object') {
    throw new Error('Invalid execution state.');
  }

  const s = value as Record<string, unknown>;

  if (
    typeof s['executionId'] !== 'string' ||
    typeof s['workflowId'] !== 'string' ||
    s['executionId'].toLowerCase() !== workflowId.toLowerCase() ||
    s['workflowId'].toLowerCase() !== workflowId.toLowerCase() ||
    !['Pending', 'Running', 'Completed', 'Failed', 'Cancelled']
      .includes(s['status'] as string) ||
    !Number.isInteger(s['nextStage']) ||
    Number(s['nextStage']) < 0 ||
    Number(s['nextStage']) > 4 ||
    !Number.isInteger(s['attemptCount']) ||
    Number(s['attemptCount']) < 0 ||
    typeof s['deadlineAt'] !== 'string' ||
    !Number.isFinite(Date.parse(s['deadlineAt'])) ||
    (s['failureCode'] !== null && typeof s['failureCode'] !== 'string')
  ) {
    throw new Error('Invalid execution contract.');
  }

  return s as unknown as ExecutionState;
}

export function decodeExecutionResult(value: unknown): ExecutionResult {
  if (!value || typeof value !== 'object') {
    throw new Error('Invalid execution result.');
  }

  const r = value as Record<string, unknown>;

  if (
    typeof r['succeeded'] !== 'boolean' ||
    typeof r['answer'] !== 'string' ||
    !Array.isArray(r['stages']) ||
    r['stages'].length > 4 ||
    !r['stages'].every(stage =>
      stage &&
      typeof stage.agentName === 'string' &&
      ['supervisor', 'policy', 'knowledge', 'verifier']
        .includes(stage.agentName) &&
      typeof stage.succeeded === 'boolean'
    )
  ) {
    throw new Error('Invalid execution result contract.');
  }

  return r as unknown as ExecutionResult;
}

@Injectable({ providedIn: 'root' })
export class ExecutionApi {
  private readonly http = inject(HttpClient);

  private path(id: string): string {
    if (!isWorkflowId(id)) {
      throw new Error('Invalid workflow UUID.');
    }

    return `/api/workflows/${id}/agents`;
  }

  execute(id: string) {
    return this.http.post<unknown>(
      `${this.path(id)}/execute`, null,
      { observe: 'response' }
    ).pipe(
      timeout(330000),
      map(response => {
        if (response.status === 202) {
          const value = response.body as Record<string, unknown> | null;

          if (
            !value ||
            typeof value['executionId'] !== 'string' ||
            value['executionId'].toLowerCase() !== id.toLowerCase() ||
            !['Pending', 'Running', 'Completed']
              .includes(value['status'] as string)
          ) {
            throw new Error('Invalid execution acceptance.');
          }

          return null;
        }

        return decodeExecutionResult(response.body);
      })
    );
  }

  inspect(id: string) {
    return this.http.get<unknown>(
      `${this.path(id)}/executions/${id}`
    ).pipe(
      timeout(15000),
      map(value => decodeExecution(value, id))
    );
  }

  cancel(id: string) {
    return this.http.post<void>(
      `${this.path(id)}/executions/${id}/cancel`, null
    ).pipe(timeout(15000));
  }
}