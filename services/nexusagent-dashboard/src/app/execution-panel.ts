import {
  Component, DestroyRef, effect, inject, input, signal
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  EMPTY, Subject, catchError, exhaustMap, finalize,
  switchMap, takeWhile, tap, timer
} from 'rxjs';
import {
  ExecutionApi, ExecutionResult, ExecutionState
} from './execution-api';
import { Workflow } from './workflow-api';

@Component({
  selector: 'app-execution-panel',
  standalone: true,
  imports: [DatePipe],
  templateUrl: './execution-panel.html',
  styleUrl: './approval-panel.scss'
})
export class ExecutionPanel {
  private lastSelectedWorkflowId: string | null = null;
  readonly workflow = input<Workflow | null>(null);

  private readonly api = inject(ExecutionApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly selection = new Subject<string | null>();

  protected readonly executing = signal(false);
  protected readonly cancelling = signal(false);
  protected readonly monitoring = signal(false);
  protected readonly state = signal<ExecutionState | null>(null);
  protected readonly result = signal<ExecutionResult | null>(null);
  protected readonly error = signal('');

  constructor() {
    this.selection.pipe(
      switchMap(id => {
        if (!id) return EMPTY;

        this.monitoring.set(true);

        return timer(0, 5000).pipe(
          exhaustMap(() => this.api.inspect(id)),
          tap(state => {
            this.state.set(state);
            this.error.set('');
          }),
          takeWhile(
            state => ['Pending', 'Running'].includes(state.status),
            true
          ),
          catchError(error => {
            this.fail(error);
            return EMPTY;
          }),
          finalize(() => this.monitoring.set(false))
        );
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe();

    effect(() => {
      const selectedId = this.workflow()?.id ?? null;
      if (selectedId === this.lastSelectedWorkflowId) return;
      this.lastSelectedWorkflowId = selectedId;
      this.selection.next(null);
      this.state.set(null);
      this.result.set(null);
      this.error.set('');
    });
  }

  protected execute(): void {
    const workflow = this.workflow();

    if (
      !workflow ||
      workflow.request.length > 2000 ||
      this.executing() ||
      this.cancelling()
    ) return;

    const id = workflow.id;

    this.selection.next(null);
    this.state.set(null);
    this.result.set(null);
    this.error.set('');
    this.executing.set(true);

    this.api.execute(id).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.executing.set(false))
    ).subscribe({
      next: result => {
        if (this.workflow()?.id !== id) return;

        this.result.set(result);
        this.selection.next(id);
      },
      error: error => {
        if (this.workflow()?.id === id) {
          this.fail(error, true);
        }
      }
    });
  }

  protected inspect(): void {
    const id = this.workflow()?.id;

    if (!id || this.executing() || this.cancelling()) return;

    this.error.set('');
    this.selection.next(id);
  }

  protected stop(): void {
    this.selection.next(null);
  }

  protected cancel(): void {
    const state = this.state();
    const id = this.workflow()?.id;

    if (
      !id || !state ||
      state.workflowId !== id ||
      !['Pending', 'Running'].includes(state.status) ||
      this.cancelling() ||
      this.executing()
    ) return;

    this.cancelling.set(true);
    this.selection.next(null);

    this.api.cancel(id).pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.cancelling.set(false))
    ).subscribe({
      next: () => {
        if (this.workflow()?.id === id) {
          this.selection.next(id);
        }
      },
      error: error => {
        if (this.workflow()?.id === id) {
          this.fail(error, true);
        }
      }
    });
  }

  private fail(error: unknown, mutation = false): void {
    this.state.set(null);
    this.result.set(null);

    if (error instanceof HttpErrorResponse) {
      if ([401, 403, 404].includes(error.status)) {
        this.error.set(
          'Execution unavailable, disabled or not accessible.'
        );
        return;
      }

      if (error.status === 409) {
        this.error.set('Execution state changed. Inspect again.');
        return;
      }
    }

    this.error.set(mutation
      ? 'Execution outcome unknown. Inspect before retrying.'
      : 'Execution inspection failed.');
  }
}