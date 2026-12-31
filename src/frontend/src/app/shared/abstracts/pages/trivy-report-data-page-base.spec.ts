import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Observable, of, Subject, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { LOG_SINKS } from '@core/logging/log-sink';
import { PersistenceService } from '@core/persistence/persistence.service';
import { CurrentPageService } from '@core/services/current-page.service';
import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { KubernetesContextStateService } from '@core/state/kubernetes-context-state.service';
import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';
import { InMemoryPersistenceService } from '../../../../testing/in-memory-persistence.service';
import { RecordingLogSink } from '../../../../testing/recording-log-sink';
import {
  ClusteredScopedResourceTrivyReport,
  NamespacedAggregateTrivyReport,
  NamespacedResourceTrivyReport,
  TrivyReportDetail,
} from '../types/trivy-report';
import { ClusteredScopedTrivyReportDataPageBase } from './clustered-scoped-trivy-report-data-page-base';
import {
  NamespacedAggregateTrivyReportDataPageBase,
  NamespacedResourceTrivyReportDataPageBase,
} from './namespaced-trivy-report-data-page-base';
import { ReportToolbarQuery } from './trivy-report-data-page-base';

type Detail = TrivyReportDetail;
type ResourceReport = NamespacedResourceTrivyReport<Detail>;
type ImageReport = NamespacedAggregateTrivyReport<Detail>;

const counts = { criticalCount: 1, highCount: 0, mediumCount: 0, lowCount: 0 };
const noCounts = { criticalCount: 0, highCount: 0, mediumCount: 0, lowCount: 0 };
const detailOf = (id: string) => ({ id, matchKey: id }) as Detail;
const resource = (resourceNamespace: string, resourceName: string, details: string[] = []): ResourceReport => ({
  ...counts,
  uid: `${resourceNamespace}/${resourceName}`,
  resourceNamespace,
  resourceName,
  details: details.map(detailOf),
});
const image = (name: string, namespaceNames: string[]): ImageReport => ({
  ...counts,
  uid: `uid-${name}`,
  digest: `sha256:${name}`,
  lastImageNameAndTag: name,
  namespaceNames,
  details: [],
});

// what a page asked the backend for: the spec answers when it wants
interface Request<T> {
  query: ReportToolbarQuery;
  answer: Subject<T[]>;
}

class ResourcePage extends NamespacedResourceTrivyReportDataPageBase<ResourceReport, Detail> {
  readonly requests: Request<ResourceReport>[] = [];

  open() {
    this.initialize();
  }
  readonly namespaces = vi.fn((): Observable<string[]> => of(['b', 'a']));

  protected detailedPageRoute = 'detailed';
  protected friendlyReportName = 'Resource Reports';
  protected readonly toolbarStateKey = 'Test';
  protected override activeNamespacesLoader?: () => Observable<string[]> = () => this.namespaces();
  protected readonly searchSpec: ReportSearchSpec<ResourceReport, Detail> = {
    reportTexts: (x) => [x.resourceName],
    details: (x) => x.details,
    detailTexts: (x) => [x.matchKey],
  };
  protected readonly dataDtosLoader = () => {
    const answer = new Subject<ResourceReport[]>();
    this.requests.push({ query: this.toolbarQuery(), answer });
    return answer;
  };
}

// a page as they are in the app: the master-detail component in it can ask for a refresh
@Component({
  imports: [GenericMasterDetailComponent],
  template: `<app-generic-master-detail
    [detailsTableColumns]="[]"
    [mainTableColumns]="[]"
    (refreshRequested)="onRefreshRequested()"
  />`,
})
class RenderedPage extends ResourcePage {}

class ClusterPage extends ClusteredScopedTrivyReportDataPageBase<ClusteredScopedResourceTrivyReport<Detail>, Detail> {
  readonly requests: Request<ClusteredScopedResourceTrivyReport<Detail>>[] = [];

  open() {
    this.initialize();
  }

  // as the security assessments: no unknown severity
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];
  protected detailedPageRoute = 'detailed';
  protected friendlyReportName = 'Cluster Reports';
  protected readonly toolbarStateKey = 'Test';
  protected readonly searchSpec = {
    reportTexts: (x: ClusteredScopedResourceTrivyReport<Detail>) => [x.resourceName],
  };
  protected readonly dataDtosLoader = () => {
    const answer = new Subject<ClusteredScopedResourceTrivyReport<Detail>[]>();
    this.requests.push({ query: this.toolbarQuery(), answer });
    return answer;
  };
}

class ImagePage extends NamespacedAggregateTrivyReportDataPageBase<
  ImageReport,
  Detail,
  ImageReport & { sort: string }
> {
  readonly requests: Request<ImageReport>[] = [];

  open() {
    this.initialize();
  }

  protected detailedPageRoute = 'detailed';
  protected friendlyReportName = 'Image Reports';
  protected readonly toolbarStateKey = 'Test';
  protected readonly searchSpec = { reportTexts: (x: ImageReport) => [x.lastImageNameAndTag] };
  protected readonly dataDtosLoader = () => {
    const answer = new Subject<ImageReport[]>();
    this.requests.push({ query: this.toolbarQuery(), answer });
    return answer;
  };

  protected prepareViewDataDtos(dto: ImageReport) {
    return { ...dto, sort: dto.namespaceNames.join() };
  }
}

const NAMESPACES = 'pageToolbar.Test.namespaces';
const SEVERITIES = 'pageToolbar.Test.severities';

describe('the report page bases', () => {
  const selectedContext = signal<string | null>('dev');
  const open = vi.fn();
  let sink: RecordingLogSink;
  let persistence: PersistenceService;

  beforeEach(() => {
    // as the router leaves it
    history.replaceState({ navigationId: 1 }, '');
    selectedContext.set('dev');
    open.mockClear();
    sink = new RecordingLogSink();
    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: LOG_SINKS, useValue: sink, multi: true },
        { provide: CurrentPageService, useValue: { title: () => 'Test page' } },
        { provide: NewTabNavigationService, useValue: { open } },
        { provide: KubernetesContextStateService, useValue: { selectedContext } },
      ],
    });
    TestBed.overrideComponent(GenericMasterDetailComponent, { set: { template: '', imports: [] } });
    persistence = TestBed.inject(PersistenceService);
  });

  // the page as opened: created, initialized (ngOnInit), its effects run
  const start = <T extends ResourcePage | ClusterPage | ImagePage>(type: new () => T): T => {
    const page = TestBed.runInInjectionContext(() => new type());
    page.open();
    TestBed.tick();
    return page;
  };
  const queries = (page: ResourcePage | ClusterPage) => page.requests.map((x) => x.query);

  describe('the filters', () => {
    it('are critical and high at first: one request', () => {
      expect(queries(start(ResourcePage))).toEqual([{ namespaceNames: undefined, excludedSeverities: '2,3,4' }]);
    });

    it('are the kept ones: one request, with them', () => {
      persistence.setObject(NAMESPACES, ['a']);
      persistence.setObject(SEVERITIES, [2, 0]);

      const page = start(ResourcePage);

      expect(queries(page)).toEqual([{ namespaceNames: ['a'], excludedSeverities: '1,3,4' }]);
      expect(page['toolbarSeverityIds']()).toEqual([0, 2]);
    });

    it.each([
      ['a severity the page does not offer', [1, 4], '0,2,3'],
      ['only severities it does not offer', [4], '2,3'],
      ['something else', { a: 1 }, '2,3'],
    ])('leave out %s', (_, saved, excludedSeverities) => {
      persistence.setObject(SEVERITIES, saved);

      expect(queries(start(ClusterPage))).toEqual([{ namespaceNames: undefined, excludedSeverities }]);
    });

    it('leave out nothing when all the severities are chosen', () => {
      persistence.setObject(SEVERITIES, [0, 1, 2, 3]);

      expect(queries(start(ClusterPage))[0].excludedSeverities).toBeUndefined();
    });

    it('have no namespaces on a page of the cluster', () => {
      persistence.setObject(NAMESPACES, ['a']);

      const page = start(ClusterPage);

      expect(queries(page)[0].namespaceNames).toBeUndefined();
      expect(page['toolbarNamespaceOptions']()).toBeNull();
    });

    it('are kept and asked for when they change', () => {
      const page = start(ResourcePage);
      page['toolbarNamespaces'].set(['b']);
      page['toolbarSeverityIds'].set([0]);
      TestBed.tick();

      expect(queries(page).slice(1)).toEqual([{ namespaceNames: ['b'], excludedSeverities: '1,2,3,4' }]);
      expect(persistence.getObject(NAMESPACES)).toEqual(['b']);
      expect(persistence.getObject(SEVERITIES)).toEqual([0]);
    });

    it('are not asked for again when they are set to the same values', () => {
      const page = start(ResourcePage);
      page['toolbarSeverityIds'].set([0, 1]);
      page['toolbarNamespaces'].set([]);
      TestBed.tick();

      expect(page.requests).toHaveLength(1);
    });

    it('do not overwrite the kept ones before they are restored', () => {
      persistence.setObject(SEVERITIES, [3]);
      TestBed.runInInjectionContext(() => new ResourcePage());
      TestBed.tick();

      expect(persistence.getObject(SEVERITIES)).toEqual([3]);
    });

    it('hide the columns of the severities left out', () => {
      const page = start(ResourcePage);
      expect(page['hiddenColumnFields']()).toEqual(['mediumCount', 'lowCount', 'unknownCount']);

      page['toolbarSeverityIds'].set([0, 1, 2, 3, 4]);
      expect(page['hiddenColumnFields']()).toEqual([]);
    });
  });

  describe('the namespaces offered', () => {
    it('are the ones with reports, sorted', () => {
      expect(start(ResourcePage)['toolbarNamespaceOptions']()).toEqual(['a', 'b']);
    });

    it('drop a kept namespace without reports, and the reports are asked for without it', () => {
      persistence.setObject(NAMESPACES, ['a', 'gone']);
      const page = start(ResourcePage);

      expect(page['toolbarNamespaces']()).toEqual(['a']);
      expect(queries(page).at(-1)?.namespaceNames).toEqual(['a']);
      expect(persistence.getObject(NAMESPACES)).toEqual(['a']);
    });

    it('leave the kept ones when they cannot be read', () => {
      persistence.setObject(NAMESPACES, ['gone']);
      const page = TestBed.runInInjectionContext(() => new ResourcePage());
      page.namespaces.mockReturnValue(throwError(() => new Error('down')));
      page.open();
      TestBed.tick();

      expect(page['toolbarNamespaces']()).toEqual(['gone']);
      expect(sink.entries).toMatchObject([{ level: 'error', source: 'Test page' }]);
    });

    it('are read again on refresh, with the reports', () => {
      const page = start(ResourcePage);
      page.onRefreshRequested();

      expect(page.namespaces).toHaveBeenCalledTimes(2);
      expect(page.requests).toHaveLength(2);
    });
  });

  describe('the reports', () => {
    it('are loading until they come', () => {
      const page = start(ResourcePage);
      expect(page['isMainTableLoading']).toBe(true);

      page.requests[0].answer.next([resource('b', 'x'), resource('a', 'y'), resource('b', 'z')]);

      expect(page['isMainTableLoading']).toBe(false);
      expect(page['visibleDataDtos'].map((x) => x.resourceName)).toEqual(['x', 'y', 'z']);
      expect(page['activeNamespaces']).toEqual(['a', 'b']);
    });

    it('stop loading on an error, which is logged', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.error(new Error('down'));

      expect(page['isMainTableLoading']).toBe(false);
      expect(sink.entries).toMatchObject([{ level: 'error', message: 'Error on getting data.', source: 'Test page' }]);
    });

    it('are asked for again when the Kubernetes context changes', () => {
      const page = start(ResourcePage);
      selectedContext.set('prod');
      TestBed.tick();

      expect(page.requests).toHaveLength(2);
    });

    it('are asked for once on a change of context, with the namespaces of the new one', () => {
      const fixture = TestBed.createComponent(RenderedPage);
      const page = fixture.componentInstance;
      page.open();
      fixture.detectChanges();
      page.namespaces.mockReturnValue(of(['c']));

      selectedContext.set('prod');
      fixture.detectChanges();

      expect(page.requests).toHaveLength(2);
      expect(page['toolbarNamespaceOptions']()).toEqual(['c']);
    });

    it('are not asked for again when the filters are set to the same values after a change of context', () => {
      const page = start(ResourcePage);
      selectedContext.set('prod');
      TestBed.tick();
      page['toolbarSeverityIds'].set([0, 1]);
      TestBed.tick();

      expect(page.requests).toHaveLength(2);
    });

    it('of the context before are dropped when the ones of the new context cannot be loaded', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.next([resource('a', 'of dev')]);
      selectedContext.set('prod');
      TestBed.tick();
      expect(page['visibleDataDtos']).toHaveLength(1);

      page.requests[1].answer.error(new Error('down'));

      expect(page['visibleDataDtos']).toEqual([]);
      expect(page['isMainTableLoading']).toBe(false);
    });

    it('stay when a refresh in the same context fails', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.next([resource('a', 'of dev')]);
      page.onRefreshRequested();
      page.requests[1].answer.error(new Error('down'));

      expect(page['visibleDataDtos'].map((x) => x.resourceName)).toEqual(['of dev']);
    });

    it('are the ones of the last request, whichever answer comes last', () => {
      const page = start(ResourcePage);
      selectedContext.set('prod');
      TestBed.tick();

      page.requests[1].answer.next([resource('a', 'of prod')]);
      page.requests[0].answer.next([resource('a', 'of dev')]);

      expect(page['visibleDataDtos'].map((x) => x.resourceName)).toEqual(['of prod']);
    });
  });

  describe('the search', () => {
    const reports = [resource('a', 'nginx', ['CVE-1', 'CVE-2']), resource('a', 'redis', ['CVE-3'])];

    it('keeps the reports with the text, also after they are loaded again, and is not kept', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.next(reports);
      page['toolbarSearch'].set('cve-3');
      TestBed.tick();
      expect(page['visibleDataDtos']).toEqual([reports[1]]);

      page.onRefreshRequested();
      page.requests[1].answer.next([...reports]);
      expect(page['visibleDataDtos']).toEqual([reports[1]]);
      // no request of its own, and nothing kept
      expect(page.requests).toHaveLength(2);
      expect(persistence.keysWithPrefix('pageToolbar.').sort()).toEqual([NAMESPACES, SEVERITIES]);
    });

    it('dims the other details of the selected report', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.next(reports);
      page['toolbarSearch'].set('cve-2');
      TestBed.tick();
      expect(page['detailsRowDimmer']).toBeUndefined();

      page['onMainTableSelectedRowChanged'](reports[0]);
      expect(reports[0].details.map((x) => page['detailsRowDimmer']?.(x))).toEqual([true, false]);

      page['toolbarSearch'].set('');
      TestBed.tick();
      expect(page['detailsRowDimmer']).toBeUndefined();
    });
  });

  describe('the actions', () => {
    const withoutDetails = { ...resource('a', 'empty'), ...noCounts };

    it('opens the detailed page in a new tab', () => {
      start(ResourcePage)['onToolbarActionRequested']('goToDetailedPage');

      expect(open).toHaveBeenCalledExactlyOnceWith(['detailed']);
    });

    it('compares the selected report with the ones that have details', () => {
      const page = start(ResourcePage);
      page.requests[0].answer.next([resource('a', 'x'), withoutDetails, resource('b', 'y')]);
      page['onMainTableSelectedRowChanged'](page['visibleDataDtos'][0]);
      page['onMainTableMultiHeaderActionRequested']('Compare with...');

      expect(page['isTrivyReportsCompareVisible']()).toBe(true);
      expect(page['compareFirstSelectedId']).toBe('a/x');
      expect(page['compareNamespacedImageDtos']).toEqual([
        { uid: 'a/x', firstOption: 'a', secondOption: 'x' },
        { uid: 'b/y', firstOption: 'b', secondOption: 'y' },
      ]);
    });

    it('does not compare without a selected report', () => {
      const page = start(ResourcePage);
      page['onMainTableMultiHeaderActionRequested']('Compare with...');

      expect(page['isTrivyReportsCompareVisible']()).toBe(false);
    });

    it('says there is nothing to compare for a report without details', () => {
      const page = start(ResourcePage);
      page['onMainTableSelectedRowChanged'](withoutDetails);
      page['onMainTableMultiHeaderActionRequested']('Compare with...');

      expect(page['isTrivyReportsCompareVisible']()).toBe(false);
      expect(sink.entries).toMatchObject([{ level: 'info', message: 'Nothing to compare', toast: true }]);
    });

    it('compares a report with only unknown severities too', () => {
      const unknownOnly = { ...withoutDetails, unknownCount: 1 };
      const page = start(ResourcePage);
      page.requests[0].answer.next([unknownOnly]);
      page['onMainTableSelectedRowChanged'](unknownOnly);
      page['onMainTableMultiHeaderActionRequested']('Compare with...');

      expect(page['isTrivyReportsCompareVisible']()).toBe(true);
      expect(page['compareNamespacedImageDtos']?.map((x) => x.uid)).toEqual([unknownOnly.uid]);
    });

    it('compares the reports of the cluster without a namespace', () => {
      const page = start(ClusterPage);
      page.requests[0].answer.next([{ ...counts, uid: '1', resourceName: 'node', details: [] }]);

      expect(page['prepareCompareDataDtos']()).toEqual([{ uid: '1', firstOption: 'N/A', secondOption: 'node' }]);
    });
  });

  describe('a page of images', () => {
    const images = [image('nginx', ['b', 'a']), image('redis', ['c'])];

    it('shows its view of the reports, and does not keep the reports', () => {
      const page = start(ImagePage);
      page.requests[0].answer.next(images);

      expect(page['visibleDataDtos']).toEqual([
        { ...images[0], sort: 'b,a' },
        { ...images[1], sort: 'c' },
      ]);
      expect(page['activeNamespaces']).toEqual(['a', 'b', 'c']);
      expect(page['dataDtos']).toEqual([]);
    });

    it('drops the images of the context before when the new ones cannot be loaded', () => {
      const page = start(ImagePage);
      page.requests[0].answer.next(images);
      selectedContext.set('prod');
      TestBed.tick();
      page.requests[1].answer.error(new Error('down'));

      expect(page['visibleDataDtos']).toEqual([]);
      expect(page['viewDataDtos']).toEqual([]);
    });

    it('offers to compare an image once per namespace', () => {
      const page = start(ImagePage);
      page.requests[0].answer.next(images);

      expect(page['prepareCompareDataDtos']().map((x) => [x.firstOption, x.secondOption])).toEqual([
        ['b', 'nginx'],
        ['a', 'nginx'],
        ['c', 'redis'],
      ]);
    });

    it('selects the image it was opened for', () => {
      history.replaceState({ digest: 'sha256:redis' }, '');
      const page = start(ImagePage);
      page.requests[0].answer.next(images);

      expect(page['singleSelectDataDto']?.uid).toBe('uid-redis');
      expect(page.selectedTrivyReportDto?.uid).toBe('uid-redis');
    });

    it('selects the image when a later answer brings it, unless another was chosen before', () => {
      history.replaceState({ digest: 'sha256:redis' }, '');
      const waiting = start(ImagePage);
      waiting.requests[0].answer.next([images[0]]);
      expect(waiting['singleSelectDataDto']).toBeUndefined();
      waiting.onRefreshRequested();
      waiting.requests[1].answer.next(images);
      expect(waiting['singleSelectDataDto']?.uid).toBe('uid-redis');

      const chosen = start(ImagePage);
      chosen.requests[0].answer.next([images[0]]);
      chosen['onMainTableSelectedRowChanged'](images[0]);
      chosen.onRefreshRequested();
      chosen.requests[1].answer.next(images);
      expect(chosen['singleSelectDataDto']?.uid).toBe('uid-nginx');
    });

    it('keeps the image chosen since then on refresh', () => {
      history.replaceState({ digest: 'sha256:redis' }, '');
      const page = start(ImagePage);
      page.requests[0].answer.next(images);
      page['onMainTableSelectedRowChanged'](images[0]);

      page.onRefreshRequested();
      page.requests[1].answer.next([...images]);

      expect(page['singleSelectDataDto']?.uid).toBe('uid-nginx');
    });

    it('opens the overview of the selected image, only when there is one', () => {
      const page = start(ImagePage);
      page['onMainTableMultiHeaderActionRequested']('Image overview');
      expect(page['isDependencyTreeViewVisible']()).toBe(false);

      page['onMainTableSelectedRowChanged'](images[0]);
      page['onMainTableMultiHeaderActionRequested']('Image overview');
      expect(page['isDependencyTreeViewVisible']()).toBe(true);
    });
  });
});
