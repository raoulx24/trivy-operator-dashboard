import { BreakpointObserver } from '@angular/cdk/layout';
import { TemplateRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BehaviorSubject } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';

import { ToolbarService } from './toolbar.service';
import { ToolbarCollapseLevel, ToolbarSectionId } from './toolbar.types';

const template = (name: string) => ({ name }) as unknown as TemplateRef<unknown>;

// the width of each section at each level: none, wordmark, actions, filters, subject compact, subject icon
const WIDTHS: Record<ToolbarSectionId, number[]> = {
  wordmark: [100, 0, 0, 0, 0, 0],
  subject: [300, 300, 300, 300, 200, 40],
  filters: [200, 200, 200, 80, 80, 80],
  view: [100, 100, 100, 50, 50, 50],
  actions: [150, 150, 50, 50, 50, 50],
};
// what the bar takes at each level: 850, 750, 650, 480, 380, 220

describe('ToolbarService', () => {
  let service: ToolbarService;
  const narrow = new BehaviorSubject({ matches: false });

  beforeEach(() => {
    narrow.next({ matches: false });
    TestBed.configureTestingModule({
      providers: [{ provide: BreakpointObserver, useValue: { observe: () => narrow } }],
    });
    service = TestBed.inject(ToolbarService);
    service.register(template('page'));
  });

  // as the directive does: measures what is on screen until the level stays; the levels it went through
  const fitTo = (room: number, page: Partial<typeof WIDTHS> = WIDTHS): number[] => {
    const levels = [service.collapseLevel() as number];
    for (let i = 0; i < 20; i++) {
      const level = service.collapseLevel();
      const widths = Object.entries(page).map(([id, widths]) => [id, widths[level]] as const);
      service.fit({
        room,
        need: widths.reduce((sum, [, width]) => sum + width, 0),
        // the hidden wordmark is not there to be measured
        sections: Object.fromEntries(widths.filter(([id, width]) => id !== 'wordmark' || width > 0)),
      });
      if (service.collapseLevel() === level) return levels;
      levels.push(service.collapseLevel());
    }
    throw new Error('never settles');
  };

  it.each([
    [850, ToolbarCollapseLevel.None],
    [849, ToolbarCollapseLevel.Wordmark],
    [750, ToolbarCollapseLevel.Wordmark],
    [749, ToolbarCollapseLevel.Actions],
    [650, ToolbarCollapseLevel.Actions],
    [649, ToolbarCollapseLevel.Filters],
    [480, ToolbarCollapseLevel.Filters],
    [479, ToolbarCollapseLevel.SubjectCompact],
    [380, ToolbarCollapseLevel.SubjectCompact],
    [379, ToolbarCollapseLevel.SubjectIcon],
    // nothing more to collapse
    [100, ToolbarCollapseLevel.SubjectIcon],
  ])('in %s px collapses to the level %s', (room, level) => {
    fitTo(room);

    expect(service.collapseLevel()).toBe(level);
    expect(service.isFitted()).toBe(true);
  });

  it('collapses the wordmark, the actions, the filters, then the subject', () => {
    const state = () => [
      service.isWordmarkHidden(),
      service.areActionsCollapsed(),
      service.areFiltersCollapsed(),
      service.subjectMode(),
    ];

    expect(state()).toEqual([false, false, false, 'full']);
    fitTo(749);
    expect(state()).toEqual([true, true, false, 'full']);
    fitTo(479);
    expect(state()).toEqual([true, true, true, 'compact']);
    fitTo(100);
    expect(state()).toEqual([true, true, true, 'icon']);
  });

  it('expands again with 16 px to spare, straight to the widest level that fits', () => {
    fitTo(379);
    fitTo(480 + 15);
    expect(service.collapseLevel()).toBe(ToolbarCollapseLevel.SubjectCompact);
    fitTo(480 + 16);
    expect(service.collapseLevel()).toBe(ToolbarCollapseLevel.Filters);

    expect(fitTo(2000)).toEqual([ToolbarCollapseLevel.Filters, ToolbarCollapseLevel.None]);
  });

  it('does not flip at the edge of a level', () => {
    fitTo(749);

    expect(fitTo(750)).toEqual([ToolbarCollapseLevel.Actions]);
    expect(fitTo(749)).toEqual([ToolbarCollapseLevel.Actions]);
  });

  it('fits a page without some of the sections', () => {
    fitTo(320, { wordmark: WIDTHS.wordmark, subject: WIDTHS.subject });

    expect(service.collapseLevel()).toBe(ToolbarCollapseLevel.Wordmark);
  });

  it('starts over with the toolbar of a new page', () => {
    fitTo(379);
    service.register(template('next'));

    expect([service.collapseLevel(), service.isFitted()]).toEqual([ToolbarCollapseLevel.None, false]);
  });

  it('does not fit a new page by the widths of the one before', () => {
    fitTo(379);
    service.register(template('next'));
    // its filters collapse to 10 px (80 on the page before)
    fitTo(320, { wordmark: WIDTHS.wordmark, subject: WIDTHS.subject, filters: [200, 200, 200, 10, 10, 10] });

    expect(service.collapseLevel()).toBe(ToolbarCollapseLevel.Filters);
  });

  it('is collapsed all the way on a narrow screen, without fitting', () => {
    narrow.next({ matches: true });
    expect([service.collapseLevel(), service.isFitted()]).toEqual([ToolbarCollapseLevel.SubjectIcon, true]);
    service.fit({ room: 2000, need: 10, sections: {} });

    narrow.next({ matches: false });
    expect([service.collapseLevel(), service.isFitted()]).toEqual([ToolbarCollapseLevel.None, false]);
  });

  it('is cleared only by the page that owns it', () => {
    const [old, next] = [template('old'), template('next')];
    service.register(old);
    service.register(next);
    service.unregister(old);
    expect(service.template()).toBe(next);
    service.unregister(next);
    expect(service.template()).toBeNull();
  });

  it('opens the panel only when the page has one, and closes it with the page', () => {
    service.togglePanel();
    expect(service.isPanelOpen()).toBe(false);

    const panel = template('panel');
    service.registerPanel(panel);
    service.togglePanel();
    expect(service.isPanelOpen()).toBe(true);
    service.unregisterPanel(template('other'));
    expect(service.isPanelOpen()).toBe(true);
    service.unregisterPanel(panel);
    expect([service.isPanelOpen(), service.panelTemplate()]).toEqual([false, null]);
  });
});
