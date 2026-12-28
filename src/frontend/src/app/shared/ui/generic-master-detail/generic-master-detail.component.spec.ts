import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { ViewportService } from '@core/layout/viewport.service';
import { GenericMasterDetailComponent } from './generic-master-detail.component';

const scrollToTop = vi.fn();

@Component({ selector: 'app-details-table-stub', template: '' })
class DetailsTableStubComponent {
  scrollToTop = scrollToTop;
}

// the class, without its template
describe('GenericMasterDetailComponent', () => {
  beforeEach(() => scrollToTop.mockClear());

  it('scrolls the details to the top for another row, not for the same row after a reload', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: ViewportService, useValue: { isStacked: signal(false) } }],
    });
    TestBed.overrideComponent(GenericMasterDetailComponent, {
      set: { template: '<app-details-table-stub #detailsTable />', imports: [DetailsTableStubComponent] },
    });
    const fixture = TestBed.createComponent(GenericMasterDetailComponent);
    const rows = ['a', 'b'].map((uid) => ({ uid, details: [] }));
    fixture.componentRef.setInput('mainTableColumns', []);
    fixture.componentRef.setInput('detailsTableColumns', []);
    fixture.componentRef.setInput('dataDtos', rows);
    fixture.detectChanges();
    const select = (row: (typeof rows)[number]) =>
      fixture.componentInstance.onMainTableSelectionChange({ source: 'user', selectedDtos: [row] });

    select(rows[0]);
    expect(scrollToTop).toHaveBeenCalledTimes(1);
    select(rows[1]);
    expect(scrollToTop).toHaveBeenCalledTimes(2);

    fixture.componentRef.setInput(
      'dataDtos',
      rows.map((x) => ({ ...x })),
    );
    fixture.detectChanges();
    expect(scrollToTop).toHaveBeenCalledTimes(2);

    // the selected row is gone
    fixture.componentRef.setInput('dataDtos', [rows[0]]);
    fixture.detectChanges();
    expect(scrollToTop).toHaveBeenCalledTimes(3);
  });

  it('selects the row of the table, also when the page gives the dto it was copied from, and after a reload', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: ViewportService, useValue: { isStacked: signal(false) } }],
    });
    TestBed.overrideComponent(GenericMasterDetailComponent, { set: { template: '', imports: [] } });
    const fixture = TestBed.createComponent(GenericMasterDetailComponent);
    const set = (inputs: Record<string, unknown>) => {
      Object.entries(inputs).forEach(([name, value]) => fixture.componentRef.setInput(name, value));
      fixture.detectChanges();
    };
    const dtos = ['a', 'b'].map((uid) => ({ uid, details: [] }));
    const rows = dtos.map((x) => ({ ...x }));
    set({ mainTableColumns: [], detailsTableColumns: [], dataDtos: rows, singleSelectDataDto: dtos[1] });

    expect(fixture.componentInstance.selectedDataEvent.source).toBe('programmatic');
    expect(fixture.componentInstance.selectedDataEvent.selectedDtos[0]).toBe(rows[1]);

    const reloaded = dtos.map((x) => ({ ...x }));
    set({ dataDtos: reloaded });
    expect(fixture.componentInstance.selectedDataEvent.selectedDtos[0]).toBe(reloaded[1]);
  });
});
