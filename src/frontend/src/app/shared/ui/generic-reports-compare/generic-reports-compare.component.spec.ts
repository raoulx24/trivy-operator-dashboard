import { ComponentFixture, TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { PersistenceService } from '@core/persistence/persistence.service';
import { InMemoryPersistenceService } from '../../../../testing/in-memory-persistence.service';
import { TrivyTableColumn } from '../trivy-table/trivy-table.types';
import { GenericReportsCompareComponent } from './generic-reports-compare.component';

interface Detail {
  id: string;
  matchKey: string;
  severityId: number;
}
interface Report {
  uid: string;
  details: Detail[];
}
const report = (uid: string, ...details: [string, number][]): Report => ({
  uid,
  details: details.map(([matchKey, severityId]) => ({ id: matchKey, matchKey, severityId })),
});
const REPORTS = [
  report('a', ['same', 0], ['changed', 1], ['gone', 2]),
  report('b', ['same', 0], ['changed', 3], ['new', 4]),
  report('c'),
];
const columns = (renderType: string) => [{ field: 'severityId', renderType }] as TrivyTableColumn[];

// the class, without its template
describe('GenericReportsCompareComponent', () => {
  let fixture: ComponentFixture<GenericReportsCompareComponent<Report, Detail>>;
  let compare: GenericReportsCompareComponent<Report, Detail>;
  let persistence: PersistenceService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [{ provide: PersistenceService, useClass: InMemoryPersistenceService }],
    });
    TestBed.overrideComponent(GenericReportsCompareComponent, { set: { template: '', imports: [] } });
    persistence = TestBed.inject(PersistenceService);
  });

  const open = (inputs: Record<string, unknown> = {}) => {
    fixture = TestBed.createComponent<GenericReportsCompareComponent<Report, Detail>>(GenericReportsCompareComponent);
    compare = fixture.componentInstance;
    set({
      dataDtos: REPORTS,
      comparedTableColumns: columns('severityStackedBadge'),
      namespacedImageDtos: REPORTS.map((x) => ({ uid: x.uid, firstOption: 'ns', secondOption: x.uid })),
      firstSelectedTrivyReportId: 'a',
      secondSelectedTrivyReportId: 'b',
      ...inputs,
    });
  };
  const set = (inputs: Record<string, unknown>) => {
    Object.entries(inputs).forEach(([name, value]) => fixture.componentRef.setInput(name, value));
    fixture.detectChanges();
  };
  const rows = () =>
    compare['trivyReportDetailsCompared']().map((x) => [x.matchKey, (x as unknown as Detail).severityId]);
  const sides = () => [compare.firstSelectedTrivyReportId(), compare.secondSelectedTrivyReportId()];

  it('compares the severities: 8 where there is none, 9 where they are the same', () => {
    open();

    expect(rows()).toEqual([
      ['same', '0|9'],
      ['changed', '1|3'],
      ['gone', '2|8'],
      ['new', '8|4'],
    ]);
  });

  it('leaves the other compared columns as they are', () => {
    open({ comparedTableColumns: columns('compareStacked') });

    expect(rows()[2]).toEqual(['gone', '2|N/A']);
  });

  it('shows only the modified rows by default, and keeps the choice', () => {
    open({ compareStateKey: 'Test Page' });
    expect(rows().map((x) => x[0])).toEqual(['changed', 'gone', 'new']);

    compare['showOnlyModified'].set(false);
    fixture.detectChanges();
    expect(rows()).toHaveLength(4);
    expect(persistence.getBoolean('testPage.showOnlyModified')).toBe(false);
    open({ compareStateKey: 'Test Page' });
    expect(rows()).toHaveLength(4);
  });

  it('searches the rows', () => {
    open({ searchSpec: { texts: (x: Detail) => [x.matchKey], placeholder: '' } });
    compare['appliedSearch'].set('NE');

    expect(rows().map((x) => x[0])).toEqual(['gone', 'new']);
  });

  it('swaps the sides, when both are selected', () => {
    open();
    compare.swapFirstAndSecond();
    fixture.detectChanges();
    expect(sides()).toEqual(['b', 'a']);
    expect(rows()[1]).toEqual(['changed', '3|1']);

    set({ secondSelectedTrivyReportId: undefined });
    compare.swapFirstAndSecond();
    expect(sides()).toEqual(['b', undefined]);
  });

  it('walks along the list, up to its ends', () => {
    open();
    expect([compare['canWalkLeft'](), compare['canWalkRight']()]).toEqual([false, true]);
    compare.walk('right');
    expect(sides()).toEqual(['b', 'c']);
    expect([compare['canWalkLeft'](), compare['canWalkRight']()]).toEqual([true, false]);
    compare.walk('left');
    expect(sides()).toEqual(['a', 'b']);
  });

  it('does not walk with one side only', () => {
    open({ secondSelectedTrivyReportId: undefined });
    compare.walk('right');

    expect([compare['canWalkLeft'](), compare['canWalkRight'](), ...sides()]).toEqual([false, false, 'a', undefined]);
  });

  it('asks its host for the reports it does not have, when they come from outside', () => {
    const asked: string[] = [];
    open({
      firstSelectedTrivyReportId: undefined,
      secondSelectedTrivyReportId: undefined,
      isDependantOnExternalData: true,
    });
    compare.firstDtoRequested.subscribe((x) => asked.push(`first ${x}`));
    compare.secondDtoRequested.subscribe((x) => asked.push(`second ${x}`));
    set({ firstSelectedTrivyReportId: 'a', firstSelectedDto: REPORTS[0], secondSelectedTrivyReportId: 'b' });
    expect(asked).toEqual(['second b']);

    set({ secondSelectedDto: REPORTS[1] });
    expect(asked).toEqual(['second b']);
    expect(rows()).toHaveLength(4);
  });

  it('asks nothing when it has the reports', () => {
    const asked: string[] = [];
    open();
    compare.firstDtoRequested.subscribe((x) => asked.push(x));
    set({ firstSelectedTrivyReportId: 'c' });

    expect(asked).toEqual([]);
  });
});
