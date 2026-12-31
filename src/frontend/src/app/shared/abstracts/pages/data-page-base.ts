import { effect, inject, untracked } from '@angular/core';
import { injectLogger } from '@core/logging/inject-logger';
import { CurrentPageService } from '@core/services/current-page.service';
import { KubernetesContextStateService } from '@core/state/kubernetes-context-state.service';
import { Observable, Subscription } from 'rxjs';

// data page base class for components that display data retrieved from the API
export abstract class DataPageBase<TData> {
  // data retrieved from the API
  protected dataDtos: TData[] = [];
  protected abstract readonly dataDtosLoader: () => Observable<TData[]>;

  protected isMainTableLoading: boolean = false;
  private dataDtosSubscription?: Subscription;
  // the Kubernetes context of the data shown; undefined: nothing is loaded yet
  private loadedContext?: string | null;

  // injected services for error handling
  protected readonly log = injectLogger(() => this.currentPageService.title());
  private readonly currentPageService = inject(CurrentPageService);
  // injected service for kubernetes context
  protected readonly kubernetesContextService = inject(KubernetesContextStateService);

  constructor() {
    // a change of the selected Kubernetes context is a refresh of the page. Only the page does it: the components in it
    // (master-detail, SBOM) must not ask for a refresh of their own, or everything would be requested twice
    let initialized = false;
    effect(() => {
      this.kubernetesContextService.selectedContext();

      if (!initialized) {
        initialized = true;
        return; // skip initial run
      }

      // untracked: only the context triggers this, not what the request is made of (e.g. the filters of the toolbar)
      untracked(() => this.onRefreshRequested());
    });
  }

  // data retrieval on component initialization
  protected initialize(): void {
    this.getTableDataDtos();
  }

  protected getTableDataDtos(): void {
    this.isMainTableLoading = true;

    // only the last request counts: an older answer (e.g. of the context before) must not replace a newer one
    this.dataDtosSubscription?.unsubscribe();
    this.dataDtosSubscription = this.dataDtosLoader().subscribe({
      next: (dtos) => {
        this.loadedContext = this.currentContext();
        this.onGetDataDtos(dtos);
      },
      error: (err) => {
        this.clearDataOfOtherContext();
        this.onError(err);
      },
    });
  }

  // after a failed load the last data stays, unless it is of another context: it would be taken for the selected one
  private clearDataOfOtherContext(): void {
    if (this.loadedContext === undefined || this.loadedContext === this.currentContext()) return;

    this.loadedContext = undefined;
    this.onGetDataDtos([]);
  }

  private currentContext(): string | null {
    return untracked(() => this.kubernetesContextService.selectedContext());
  }

  protected onGetDataDtos(dtos: TData[]): void {
    this.dataDtos = dtos;
    this.isMainTableLoading = false;
  }

  public onRefreshRequested() {
    this.getTableDataDtos();
  }

  // Handle errors when fetching data
  protected onError(err: any) {
    this.log.error('Error on getting data.', { error: err });
    this.isMainTableLoading = false;
  }

  protected showErrorToast(message: string, title: string) {
    this.log.error(message, { source: title });
    this.isMainTableLoading = false;
  }
}
