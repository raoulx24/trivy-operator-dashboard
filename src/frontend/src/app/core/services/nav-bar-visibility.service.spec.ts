import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { NavBarVisibilityService } from './nav-bar-visibility.service';

describe('NavBarVisibilityService', () => {
  const [widget, other] = [{}, {}];
  let service: NavBarVisibilityService;
  let scrollY = 0;

  beforeEach(() => {
    scrollY = 0;
    vi.stubGlobal('scrollY', 0);
    service = TestBed.inject(NavBarVisibilityService);
  });

  afterEach(() => vi.unstubAllGlobals());

  const scrollTo = (y: number) => {
    scrollY = y;
    vi.stubGlobal('scrollY', y);
    service.onScroll(y);
  };
  const scrollBy = (delta: number) => scrollTo(scrollY + delta);

  it('is shown while nobody hides it, whatever the scroll', () => {
    scrollTo(500);

    expect([service.hidden(), service.collapsed()]).toEqual([false, false]);
  });

  it('is hidden until every one that hid it shows it', () => {
    service.hide(widget);
    service.hide(widget);
    service.hide(other);
    expect([service.hidden(), service.collapsed()]).toEqual([true, true]);

    service.show(widget);
    service.show({});
    expect(service.hidden()).toBe(true);
    service.show(other);
    expect([service.hidden(), service.hideRequested()]).toEqual([false, false]);
  });

  it('comes back over the content after 60 px up in all, and leaves on the first one down', () => {
    scrollTo(500);
    service.hide(widget);
    scrollBy(-40);
    expect(service.hidden()).toBe(true);
    scrollBy(-20);
    expect([service.hidden(), service.collapsed()]).toEqual([false, true]);

    scrollBy(1);
    expect(service.hidden()).toBe(true);
    // the way up is counted from the start again
    scrollBy(-59);
    expect(service.hidden()).toBe(true);
  });

  it('comes back at the top of the page, however short the way up, and takes its place there', () => {
    scrollTo(20);
    service.hide(widget);
    scrollTo(0);

    expect([service.hidden(), service.isAtTop(), service.collapsed()]).toEqual([false, true, false]);
  });

  it('stays at the top while the content slides under it, until it is past', () => {
    scrollTo(20);
    service.hide(widget);
    scrollTo(0);
    scrollTo(30);
    expect(service.collapsed()).toBe(false);
    expect(service.leaveTop(30, 48)).toBe(false);

    scrollTo(48);
    expect(service.leaveTop(48, 48)).toBe(true);
    expect([service.hidden(), service.isAtTop()]).toEqual([true, false]);
    expect(service.leaveTop(48, 48)).toBe(false);
  });

  it('comes back while the mouse is at the top edge', () => {
    service.hide(widget);
    service.setHovering(true);
    expect(service.hidden()).toBe(false);
    service.setHovering(false);
    expect(service.hidden()).toBe(true);
  });

  it('does not take a scroll of the app for one of the user', () => {
    scrollTo(500);
    service.hide(widget);
    service.syncScroll(300);
    service.onScroll(300);
    service.onScroll(290);

    expect(service.hidden()).toBe(true);
  });

  it('forgets the temporary ways back when it is hidden again, but not for a second owner', () => {
    scrollTo(500);
    service.hide(widget);
    scrollBy(-60);
    service.hide(other);
    expect(service.hidden()).toBe(false);

    service.show(widget);
    expect(service.hidden()).toBe(false);
    service.show(other);
    service.hide(widget);
    expect(service.hidden()).toBe(true);
  });
});
