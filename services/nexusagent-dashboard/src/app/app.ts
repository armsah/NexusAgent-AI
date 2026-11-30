import { ExecutionPanel } from './execution-panel';
import { ApprovalPanel } from './approval-panel';
import {
  Component,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  EMPTY,
  Subject,
  catchError,
  exhaustMap,
  finalize,
  switchMap,
  takeWhile,
  tap,
  timer,
} from 'rxjs';
import {
  Workflow,
  WorkflowApi,
  isTerminal,
  isWorkflowId,
} from './workflow-api';

@Component({
  selector: 'app-root',
  imports: [ExecutionPanel, ApprovalPanel, FormsModule, DatePipe],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  private readonly api = inject(WorkflowApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly selection = new Subject<string | null>();

  protected request = '';
  protected lookupId = '';

  protected readonly workflow = signal<Workflow | null>(null);
  protected readonly busy = signal(false);
  protected readonly monitoring = signal(false);
  protected readonly error = signal('');
  protected readonly refreshedAt = signal<Date | null>(null);

  constructor() {
    this.selection.pipe(
      switchMap(id => {
        if (id === null) {
          return EMPTY;
        }

        this.monitoring.set(true);

        return timer(0, 5000).pipe(
          exhaustMap(() => this.api.get(id).pipe(
            catchError(error => {
              this.error.set(this.describeError(error));

            if (
              error instanceof HttpErrorResponse &&
              [401, 403, 404].includes(error.status)
            ) {
              this.workflow.set(null);
              this.refreshedAt.set(null);
              this.selection.next(null);
            }
              return EMPTY;
            }),
          )),
          tap(workflow => {
            this.workflow.set(workflow);
            this.error.set('');
            this.refreshedAt.set(new Date());
          }),
          takeWhile(workflow => !isTerminal(workflow.status), true),
          finalize(() => this.monitoring.set(false)),
        );
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe();
  }

  protected create(): void {
    if (this.busy()) {
      return;
    }

    const request = this.request.trim();

    if (!request || request.length > 4000) {
      this.error.set('Enter a request containing 1-4000 characters.');
      return;
    }

    this.stop();
    this.workflow.set(null);
    this.refreshedAt.set(null);
    this.error.set('');
    this.busy.set(true);

    this.api.create(request).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.busy.set(false)),
    ).subscribe({
      next: workflow => {
        this.request = '';
        this.lookupId = workflow.id;
        this.workflow.set(workflow);
        this.refreshedAt.set(new Date());

        if (!isTerminal(workflow.status)) {
          this.selection.next(workflow.id);
        }
      },
      error: error => {
        this.error.set(
          `${this.describeError(error)} Creation outcome may be unknown; do not retry blindly.`,
        );
      },
    });
  }

  protected inspect(): void {
    if (this.busy()) {
      return;
    }

    const id = this.lookupId.trim();

    if (!isWorkflowId(id)) {
      this.error.set('Enter a valid nonempty workflow UUID.');
      return;
    }

    this.stop();
    this.workflow.set(null);
    this.refreshedAt.set(null);
    this.error.set('');
    this.selection.next(id);
  }

  protected stop(): void {
    this.selection.next(null);
    this.monitoring.set(false);
  }

  private describeError(error: unknown): string {
    if (error instanceof HttpErrorResponse) {
      switch (error.status) {
        case 0:
          return 'API unavailable. Check the local backend.';
        case 401:
        case 403:
          return 'Access denied.';
        case 404:
          return 'Workflow unavailable or not accessible.';
        case 409:
          return 'Workflow state changed. Refresh before continuing.';
        case 429:
          return 'API rate limit reached.';
        default:
          return 'API request failed.';
      }
    }

    return 'API response invalid or request timed out.';
  }
}