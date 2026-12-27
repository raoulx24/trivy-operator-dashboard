import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';

import { ViewportService } from '@core/layout/viewport.service';
import { GenericMasterDetailComponent } from './generic-master-detail.component';

// the class, without its template
describe('GenericMasterDetailComponent', () => {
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
