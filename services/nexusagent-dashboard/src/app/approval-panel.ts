import {
  Component, DestroyRef, inject, signal
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';
import { ApprovalApi, DashboardApproval } from './approval-api';
import { isWorkflowId } from './workflow-api';

@Component({
  selector: 'app-approval-panel',
  standalone: true,
  imports: [FormsModule, DatePipe],
  templateUrl: './approval-panel.html',
  styleUrl: './approval-panel.scss'
})
export class ApprovalPanel {
  private readonly api = inject(ApprovalApi);
  private readonly destroyRef = inject(DestroyRef);

  protected approvalId = '';
  protected readonly enabled = signal(false);
  protected readonly checking = signal(true);
  protected readonly busy = signal(false);
  protected readonly approval = signal<DashboardApproval | null>(null);
  protected readonly error = signal('');
  protected readonly message = signal('');

  constructor() {
    this.api.capability().pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.checking.set(false))
    ).subscribe({
      next: enabled => this.enabled.set(enabled),
      error: () => this.error.set(
        'Approval capability could not be verified.'
      )
    });
  }

  protected inspect(): void {
    if (!this.enabled() || this.busy()) return;

    this.approval.set(null);
    this.error.set('');
    this.message.set('');

    const id = this.approvalId.trim();

    if (!isWorkflowId(id)) {
      this.error.set('Enter a valid nonempty approval UUID.');
      return;
    }

    this.busy.set(true);

    this.api.get(id).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.busy.set(false))
    ).subscribe({
      next: approval => this.approval.set(approval),
      error: error => this.fail(error)
    });
  }

  protected decide(approved: boolean): void {
    const current = this.approval();

    if (
      !this.enabled() || this.busy() ||
      !current?.canDecide ||
      current.status !== 'Pending' ||
      Date.parse(current.expiresAt) <= Date.now() ||
      current.approvalId.toLowerCase() !==
        this.approvalId.trim().toLowerCase()
    ) {
      return;
    }

    this.busy.set(true);
    this.error.set('');
    this.message.set('');

    this.api.decide(current.approvalId, approved).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.busy.set(false))
    ).subscribe({
      next: approval => {
        this.approval.set(approval);
        this.message.set('Decision recorded: ' + approval.status);
      },
      error: error => this.fail(error, true)
    });
  }

  protected clearSelection(): void {
    this.approval.set(null);
    this.message.set('');
    this.error.set('');
  }

  private fail(error: unknown, decision = false): void {
    this.approval.set(null);

    if (error instanceof HttpErrorResponse) {
      if ([401, 403, 404].includes(error.status)) {
        this.error.set('Approval unavailable or not accessible.');
        return;
      }

      if (error.status === 409) {
        this.error.set('Approval state changed. Inspect again.');
        return;
      }
    }

    this.error.set(decision
      ? 'Decision outcome unknown. Inspect again before retrying.'
      : 'Approval inspection failed.');
  }
}