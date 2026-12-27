import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { ViewportService } from '@core/layout/viewport.service';
import { PersistenceService } from '@core/persistence/persistence.service';
import { KubernetesContextStateService } from '@core/state/kubernetes-context-state.service';
import { InMemoryPersistenceService } from '../../../../testing/in-memory-persistence.service';
import { GenericSbomComponent } from './generic-sbom.component';
import { GenericSbomReportDetailDto, GenericSbomReportDto } from './generic-sbom.types';

const detail = (bomRef: string, dependsOn: string[] = [], more: Partial<GenericSbomReportDetailDto> = {}) =>
  ({
    bomRef,
    name: `the ${bomRef}`,
    dependsOn,
    licenses: [],
    properties: [],
    ...more,
  }) as unknown as GenericSbomReportDetailDto;

// app -> (web, db); web -> lib; db -> lib, driver; lib -> web (a cycle); other -> db
const SBOM: GenericSbomReportDto = {
  uid: 'nginx',
  rootNodeBomRef: 'app',
  details: [
    detail('app', ['db', 'web', 'db', 'missing']),
    detail('web', ['lib'], { highCount: 1, lowCount: 2, licenses: ['MIT'] }),
    detail('db', ['lib', 'driver'], { lowCount: 1 }),
    detail('lib', ['web']),
    detail('driver'),
    detail('other', ['db', 'lib']),
  ],
};
const image = (uid: string, hasVulnerabilityReport: boolean, namespaceNames: string[]) => ({
  uid,
  imageName: uid,
  imageTag: '1',
  hasVulnerabilityReport,
  namespaceNames,
});
const IMAGES = [image('nginx', true, ['web', 'api']), image('redis', false, ['web']), image('node', true, [])];

// the class, without its template
describe('GenericSbomComponent', () => {
  const selectedContext = signal<string | null>('dev');
  let fixture: ComponentFixture<GenericSbomComponent>;
  let sbom: GenericSbomComponent;
  let persistence: PersistenceService;

  beforeEach(() => {
    selectedContext.set('dev');
    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: KubernetesContextStateService, useValue: { selectedContext } },
        { provide: ViewportService, useValue: { isStacked: signal(false) } },
      ],
    });
    TestBed.overrideComponent(GenericSbomComponent, { set: { template: '', imports: [] } });
    persistence = TestBed.inject(PersistenceService);
  });

  const set = (inputs: Record<string, unknown>) => {
    Object.entries(inputs).forEach(([name, value]) => fixture.componentRef.setInput(name, value));
    fixture.detectChanges();
  };
  const open = (inputs: Record<string, unknown> = {}) => {
    fixture = TestBed.createComponent(GenericSbomComponent);
    sbom = fixture.componentInstance;
    set({ stateKey: 'test', dataDtos: IMAGES, selectedImageId: 'nginx', fullSbomDataDto: SBOM, ...inputs });
  };
  const levels = () => sbom.dependsOnBoms.map((x) => `${x.bomRef} ${x.level}`);

  describe('the packages around one', () => {
    it('are, for the root, all it depends on: each once, the closest first, in the order of the report', () => {
      open();

      expect(levels()).toEqual(['app Base', 'web Child', 'db Child', 'lib Descendant', 'driver Descendant']);
      expect(sbom.selectedSbomDetailBomRef).toBe('app');
    });

    it('are also the ones that depend on it, directly', () => {
      open();
      sbom.onDiveRequested('db');

      expect(levels()).toEqual([
        'db Base',
        'app Ancestor',
        'other Ancestor',
        'lib Child',
        'driver Child',
        'web Descendant',
      ]);
      // in the graph an ancestor leads only here
      expect(sbom.nodeDataDtos.find((x) => x.id === 'other')?.dependsOn).toEqual(['db']);
      expect(sbom.navigation.navItems.map((x) => x.label)).toEqual(['the db']);
    });

    it('end at a cycle: a package that is both above and below is shown above', () => {
      open();
      sbom.onDiveRequested('lib');

      expect(levels()).toEqual(['lib Base', 'web Ancestor', 'db Ancestor', 'other Ancestor']);
    });

    it('stay when the package is not in the report, or is already the one shown', () => {
      open();
      const before = sbom.dependsOnBoms;
      sbom.onDiveRequested('missing');
      sbom.onDiveRequested('app');

      expect(sbom.dependsOnBoms).toBe(before);
    });

    it('leave the list while hidden in the graph, and come back', () => {
      open();
      sbom.onDeletedNodeIds(['lib', 'web']);
      expect(levels()).toEqual(['app Base', 'db Child', 'driver Descendant']);
      sbom.onUndeletedNodeIds(['web']);
      expect(levels().at(-1)).toBe('web Child');
      expect(sbom.deletedDependsOnBom.map((x) => x.bomRef)).toEqual(['lib']);
    });
  });

  it('keeps in the list the packages the search finds, by name or license', () => {
    open();
    const found = (text: string) => {
      sbom.search.set(text);
      fixture.detectChanges();
      return sbom['visibleDependsOnBoms'].map((x) => x.bomRef);
    };

    expect(found('LIB')).toEqual(['lib']);
    expect(found('mit')).toEqual(['web']);
    expect(found(' ')).toHaveLength(5);
  });

  describe('the severities', () => {
    // as drawn: the ones of the nodes, then the ones set over them (as the graph does)
    const badges = () =>
      ['web', 'db', 'lib'].map((id) => {
        const set = sbom['graphNodeSeverities']();
        return set?.has(id) ? set.get(id) : sbom.nodeDataDtos.find((x) => x.id === id)?.severity;
      });

    it('are all shown without a toolbar', () => {
      persistence.setObject('genericSbom.severities.test', [0]);
      open();

      expect([badges(), sbom['hiddenSeverityFields']()]).toEqual([[1, 3, null], []]);
    });

    it('of the saved filter are the only ones shown at start', () => {
      persistence.setObject('genericSbom.severities.test', [3]);
      open({ toolbarActions: [] });

      expect(badges()).toEqual([3, 3, null]);
    });

    it('of the filter are the only ones shown, and are kept', () => {
      persistence.setObject('genericSbom.severities.test', [3, 1, 9, 'x']);
      open({ toolbarActions: [] });
      expect([sbom.severityIds(), badges()]).toEqual([
        [1, 3],
        [1, 3, null],
      ]);

      sbom.severityIds.set([3]);
      fixture.detectChanges();
      expect(badges()).toEqual([3, 3, null]);
      expect(sbom['hiddenSeverityFields']()).toEqual(['criticalCount', 'highCount', 'mediumCount', 'unknownCount']);
      expect(persistence.getObject('genericSbom.severities.test')).toEqual([3]);
    });

    it('are the ones of the next image, after the filter was changed on this one', () => {
      open({ toolbarActions: [] });
      sbom.severityIds.set([1, 3]);
      fixture.detectChanges();
      const details = SBOM.details?.map((x) => (x.bomRef === 'web' ? { ...x, highCount: 0 } : x));
      set({ selectedImageId: 'node', fullSbomDataDto: { ...SBOM, uid: 'node', details } });

      expect(badges()).toEqual([3, 3, null]);
    });

    it('follow the filter also on a package hidden meanwhile', () => {
      open({ toolbarActions: [] });
      sbom.onDeletedNodeIds(['web']);
      sbom.severityIds.set([3]);
      fixture.detectChanges();
      sbom.onUndeletedNodeIds(['web']);
      fixture.detectChanges();

      expect(badges()).toEqual([3, 3, null]);
    });
  });

  describe('the images offered', () => {
    const offered = () => sbom.selectorImageDtos?.map((x) => `${x.firstOption}/${x.uid}`);

    it('are the active ones, once per namespace, and the selected one', () => {
      open();
      expect(offered()).toEqual(['web/nginx', 'api/nginx', 'N/A/node']);
      set({ selectedImageId: 'redis' });
      expect(offered()).toEqual(['web/nginx', 'api/nginx', 'web/redis', 'N/A/node']);
    });

    it('are all of them when asked, and the choice is kept', () => {
      open();
      sbom.setActiveOnly(false);
      sbom.setActiveOnly(null);
      fixture.detectChanges();
      expect(offered()).toHaveLength(4);

      open();
      expect(sbom.isActiveOnly()).toBe(false);
    });

    it('are counted, in the namespace picked', () => {
      open();
      const labels = () => sbom.imagesFilterOptions().map((x) => x.label);
      expect(labels()).toEqual(['Active (2)', 'All (3)']);
      sbom.selectedNamespace.set('web');
      expect(labels()).toEqual(['Active (1)', 'All (2)']);
    });
  });

  it('forgets the packages when another image is chosen, or the context changes', () => {
    const asked: string[] = [];
    open();
    sbom.fullSbomDataDtoRequestedChange.subscribe(() => asked.push('sbom'));
    sbom.refreshRequestedChange.subscribe(() => asked.push('images'));
    set({ selectedImageId: 'redis' });
    expect([sbom.dependsOnBoms, sbom.selectedSbomDetailDto, asked]).toEqual([[], undefined, ['sbom']]);

    sbom.selectedSbomDetailDto = detail('left');
    selectedContext.set('prod');
    fixture.detectChanges();
    // the page asks for the images of the new context (DataPageBase), so nothing is asked for here
    expect([sbom.selectedSbomDetailDto, sbom.selectorImageDtos, asked]).toEqual([undefined, undefined, ['sbom']]);

    sbom.onRefreshRequested();
    expect(asked).toEqual(['sbom', 'images']);
  });

  it('keeps the packages of a report given as is when the context changes', () => {
    // as the result of a scan on demand: no image selector, and nobody loads the report again
    open({ isImageSelectorVisible: false });
    const packages = sbom.dependsOnBoms;
    expect(packages.length).toBeGreaterThan(0);

    selectedContext.set('prod');
    fixture.detectChanges();
    expect(sbom.dependsOnBoms).toEqual(packages);
  });

  it('keeps the view and the grouping of the graph', () => {
    open();
    sbom.setViewMode('navigator');
    sbom.setViewMode(null);
    sbom.setGraphGroupBy('layer');
    open();

    expect([sbom.viewMode(), sbom.graphGroupBy()]).toEqual(['navigator', 'layer']);
  });

  it('selects only a package that is in the list', () => {
    open();
    sbom.onSelectRequested('web');
    sbom.onSelectRequested('other');

    expect(sbom.selectedSbomDetailBomRef).toBe('web');
  });

  it('lets the list scroll to the package it opens with, not to one the user selects', () => {
    open();
    const opened = sbom.selectedSbomDetail;
    // the graph reports the selection it was given
    sbom.onNodeIdChange('app');
    expect(sbom.selectedSbomDetail).toBe(opened);
    expect(opened.source).toBe('programmatic');

    const sources = [() => sbom.onNodeIdChange('web'), () => sbom.onSelectRequested('db')].map((select) => {
      select();
      return [sbom.selectedSbomDetailBomRef, sbom.selectedSbomDetail.source];
    });
    expect(sources).toEqual([
      ['web', 'user'],
      ['db', 'user'],
    ]);

    // a click in the list: the graph unselects the node before, then selects the new one
    sbom.onNodeIdChange(undefined);
    sbom.onNodeIdChange('lib');
    expect(sbom.selectedSbomDetail.source).toBe('user');
  });
});
