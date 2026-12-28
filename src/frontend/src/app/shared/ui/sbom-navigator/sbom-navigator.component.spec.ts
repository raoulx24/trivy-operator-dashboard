import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';

import { SbomNavigatorComponent } from './sbom-navigator.component';

const scrollToTop = vi.fn();

@Component({ selector: 'app-neighbours-table-stub', template: '' })
class NeighboursTableStubComponent {
  scrollToTop = scrollToTop;
}

// the class, with a stub for its table
describe('SbomNavigatorComponent', () => {
  it('scrolls the neighbours to the top for another package, not when only their levels change', () => {
    TestBed.overrideComponent(SbomNavigatorComponent, {
      set: { template: '<app-neighbours-table-stub #neighboursTable />', imports: [NeighboursTableStubComponent] },
    });
    const fixture = TestBed.createComponent(SbomNavigatorComponent);
    const set = (name: string, value: unknown) => {
      fixture.componentRef.setInput(name, value);
      fixture.detectChanges();
    };
    fixture.componentRef.setInput('stateKey', 'test');
    fixture.componentRef.setInput('index', { byBomRef: new Map(), order: new Map(), parentsByBomRef: new Map() });
    set('bomRef', 'a');
    scrollToTop.mockClear();

    set('bomRef', 'b');
    expect(scrollToTop).toHaveBeenCalledTimes(1);

    set('levelByBomRef', new Map([['b', 'Base']]));
    expect(scrollToTop).toHaveBeenCalledTimes(1);
  });
});
