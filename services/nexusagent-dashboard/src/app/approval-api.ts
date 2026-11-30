import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { map, timeout } from 'rxjs';
import { isWorkflowId } from './workflow-api';

export interface DashboardApproval {
  approvalId: string;
  workflowId: string;
  tenantId: string;
  requesterId: string;
  toolName: string;
  payloadDigest: string;
  risk: string;
  status: string;
  approverId: string | null;
  createdAt: string;
  expiresAt: string;
  canDecide: boolean;
}

export function decodeApproval(
  value: unknown,
  expectedId: string
): DashboardApproval {
  if (!value || typeof value !== 'object') {
    throw new Error('Invalid approval response.');
  }

  const a = value as Record<string, unknown>;

  for (const key of [
    'approvalId', 'workflowId', 'tenantId', 'requesterId',
    'toolName', 'payloadDigest', 'risk', 'status',
    'createdAt', 'expiresAt'
  ]) {
    if (typeof a[key] !== 'string' || !a[key].trim()) {
      throw new Error('Invalid approval field: ' + key);
    }
  }

  if (
    !isWorkflowId(a['approvalId'] as string) ||
    !isWorkflowId(a['workflowId'] as string) ||
    (a['approvalId'] as string).toLowerCase() !== expectedId.toLowerCase() ||
    a['tenantId'] !== 'local-development' ||
    a['requesterId'] !== 'local-developer' ||
    !/^[a-f0-9]{64}$/i.test(a['payloadDigest'] as string) ||
    !['High', 'Critical'].includes(a['risk'] as string) ||
    !['Pending', 'Approved', 'Denied', 'Expired', 'Consumed']
      .includes(a['status'] as string) ||
    typeof a['canDecide'] !== 'boolean' ||
    (a['approverId'] !== null && typeof a['approverId'] !== 'string') ||
    !Number.isFinite(Date.parse(a['createdAt'] as string)) ||
    !Number.isFinite(Date.parse(a['expiresAt'] as string)) ||
    Date.parse(a['expiresAt'] as string) <= Date.parse(a['createdAt'] as string) ||
    (a['canDecide'] && a['status'] !== 'Pending')
  ) {
    throw new Error('Invalid approval contract.');
  }

  return a as unknown as DashboardApproval;
}

@Injectable({ providedIn: 'root' })
export class ApprovalApi {
  private readonly http = inject(HttpClient);

  capability() {
    return this.http.get<unknown>(
      '/api/dashboard/approval-capability'
    ).pipe(
      timeout(15000),
      map(value => {
        if (
          !value || typeof value !== 'object' ||
          typeof (value as Record<string, unknown>)['enabled'] !== 'boolean'
        ) {
          throw new Error('Invalid capability response.');
        }

        return (value as { enabled: boolean }).enabled;
      })
    );
  }

  discover(workflowId: string) {
    if (!isWorkflowId(workflowId)) {
      throw new Error('Invalid workflow UUID.');
    }

    return this.http.get<unknown>(
      `/api/dashboard/workflows/${workflowId}/approvals`
    ).pipe(
      timeout(15000),
      map(value => {
        if (!Array.isArray(value) || value.length > 100) {
          throw new Error('Invalid approval discovery response.');
        }

        const approvals = value.map(item => {
          if (
            !item || typeof item !== 'object' ||
            typeof item.approvalId !== 'string'
          ) {
            throw new Error('Invalid approval identity.');
          }

          const approval = decodeApproval(item, item.approvalId);

          if (
            approval.workflowId.toLowerCase() !==
              workflowId.toLowerCase()
          ) {
            throw new Error('Approval workflow mismatch.');
          }

          return approval;
        });

        const ids = approvals.map(a => a.approvalId.toLowerCase());

        if (new Set(ids).size !== ids.length) {
          throw new Error('Duplicate approval identities.');
        }

        return approvals;
      })
    );
  }

  get(id: string) {
    if (!isWorkflowId(id)) {
      throw new Error('Invalid approval UUID.');
    }

    return this.http.get<unknown>(
      `/api/dashboard/approvals/${id}`
    ).pipe(
      timeout(15000),
      map(value => decodeApproval(value, id))
    );
  }

  decide(id: string, approved: boolean) {
    if (!isWorkflowId(id) || typeof approved !== 'boolean') {
      throw new Error('Invalid approval decision.');
    }

    return this.http.post<unknown>(
      `/api/dashboard/approvals/${id}/decision`,
      { approved }
    ).pipe(
      timeout(15000),
      map(value => decodeApproval(value, id))
    );
  }
}