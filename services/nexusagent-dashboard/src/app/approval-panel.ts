import {
  Component, DestroyRef, inject, signal, input, effect
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize, Subscription } from 'rxjs';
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

  readonly workflowId = input<string | null>(null);
  protected readonly discovered =
    signal<DashboardApproval[]>([]);
  protected readonly discovering = signal(false);
  protected readonly discoveryError = signal('');
  private discoverySubscription?: Subscription;
  private selectionGeneration = 0;

  protected approvalId = '';
  protected readonly enabled = signal(false);
  protected readonly checking = signal(true);
  protected readonly busy = signal(false);
  protected readonly approval = signal<DashboardApproval | null>(null);
  protected readonly error = signal('');
  protected readonly message = signal('');

  constructor() {
    effect(() => {
      const id = this.workflowId();
      const enabled = this.enabled();

      this.selectionGeneration++;
      this.approvalId = '';
      this.approval.set(null);
      this.message.set('');
      this.error.set('');

      this.discoverySubscription?.unsubscribe();
      this.discovered.set([]);
      this.discoveryError.set('');
      this.discovering.set(false);

      if (enabled && id && isWorkflowId(id)) {
        this.refreshDiscovery(id);
      }
    });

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

  protected refreshDiscovery(id = this.workflowId()): void {
    this.discoverySubscription?.unsubscribe();
    this.discovered.set([]);
    this.discoveryError.set('');
    this.discovering.set(false);

    if (!this.enabled() || !id || !isWorkflowId(id)) {
      return;
    }

    this.discovering.set(true);

    this.discoverySubscription = this.api.discover(id).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.discovering.set(false))
    ).subscribe({
      next: approvals => this.discovered.set(approvals),
      error: () => {
        this.discovered.set([]);
        this.discoveryError.set(
          'Workflow approvals could not be retrieved.'
        );
      }
    });
  }

  protected selectApproval(id: string): void {
    if (this.busy()) return;

    this.approvalId = id;
    this.inspect();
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

    const generation = this.selectionGeneration;

    this.api.get(id).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.busy.set(false))
    ).subscribe({
      next: approval => {
        if (generation !== this.selectionGeneration) return;

        const workflowId = this.workflowId();

        if (
          workflowId &&
          approval.workflowId.toLowerCase() !==
            workflowId.toLowerCase()
        ) {
          this.approval.set(null);
          this.error.set('Approval belongs to another workflow.');
          return;
        }

        this.approval.set(approval);
      },
      error: error => {
        if (generation === this.selectionGeneration) {
          this.fail(error);
        }
      }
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

    const generation = this.selectionGeneration;

    this.api.decide(current.approvalId, approved).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.busy.set(false))
    ).subscribe({
      next: approval => {
        if (generation !== this.selectionGeneration) return;
        this.approval.set(approval);
        this.message.set('Decision recorded: ' + approval.status);
        this.refreshDiscovery();
      },
      error: error => {
        if (generation === this.selectionGeneration) {
          this.fail(error, true);
        }
      }
    });
  }

  protected clearSelection(): void {
    this.selectionGeneration++;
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