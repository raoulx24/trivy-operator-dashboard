import { TestBed } from '@angular/core/testing';
import { expect, it } from 'vitest';

import { HomeService } from '@api/services/home.service';
import { PersistenceService } from '@core/persistence/persistence.service';
import { InMemoryPersistenceService } from '../../../../testing/in-memory-persistence.service';
import { HomeWhereIsLicenseComponent } from './home-where-is-license.component';

// the class, without its template
it('the "where is" license lets its table scroll to a package a select chose, not to one clicked in the table', () => {
  TestBed.configureTestingModule({
    providers: [
      { provide: HomeService, useValue: {} },
      { provide: PersistenceService, useClass: InMemoryPersistenceService },
    ],
  });
  TestBed.overrideComponent(HomeWhereIsLicenseComponent, { set: { template: '', imports: [] } });
  const widget = TestBed.createComponent(HomeWhereIsLicenseComponent).componentInstance;
  const source = () => widget['packageSelection']().source;
  const click = (index: number) =>
    widget['onPackageSelection']({
      source: 'user',
      selectedDtos: [{ index, name: '', version: '', type: '', images: 1 }],
    });

  widget.selectedFirst.set(1);
  expect(source()).toBe('programmatic');

  click(2);
  expect([widget.selectedFirst(), source()]).toEqual([2, 'user']);
  // the rows are made again (their images follow the namespace): still the click
  widget.selectedNamespace.set(0);
  expect(source()).toBe('user');

  widget.selectedFirst.set(1);
  widget.selectedFirst.set(2);
  expect(source()).toBe('programmatic');
});
