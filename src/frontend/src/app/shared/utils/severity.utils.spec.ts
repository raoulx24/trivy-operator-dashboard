import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { SettingsService, SeverityColorByNameOption } from '@core/services/settings.service';
import { SeverityCssStyleByIdPipe } from '../pipes/severity-css-style-by-id.pipe';
import { SeverityDifCssStyleByIdPipe } from '../pipes/severity-dif-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '../pipes/severity-name-by-id.pipe';
import { SeverityNamesMaxDisplayPipe } from '../pipes/severity-names-max-display.pipe';
import { VulnerabilityCountPipe } from '../pipes/vulnerability-count.pipe';
import { SeverityUtils } from './severity.utils';

describe('SeverityUtils', () => {
  it('lists the severity ids of Trivy, and the one of the app when asked', () => {
    expect(SeverityUtils.getSeverityIds()).toEqual([0, 1, 2, 3, 4, 5]);
    expect(SeverityUtils.getSeverityIds(false)).toEqual([0, 1, 2, 3, 4, 5, 8]);
  });

  it('names several severities from the worst, or counts them when there are too many', () => {
    const pipe = new SeverityNamesMaxDisplayPipe();

    expect(pipe.transform([1, 0])).toBe('Critical, High');
    expect(pipe.transform([1, 0, 2])).toBe('3 selected');
    expect(pipe.transform([1, 0, 2], 3)).toBe('Critical, High, Medium');
    expect(pipe.transform([])).toBe('');
    expect(SeverityUtils.getNames(null as unknown as number[])).toBe('');
    expect(SeverityUtils.getNames([1])).toBe('1 selected');
  });

  it('leaves the severities it names in their order', () => {
    const ids = [2, 0, 1];
    SeverityUtils.getNames(ids, 3);

    expect(ids).toEqual([2, 0, 1]);
  });
});

describe('SeverityNameByIdPipe', () => {
  it.each([
    [0, 'Critical', 'Crit'],
    ['1', 'High', 'High'],
    [4, 'Unknown', 'Unk'],
    [8, 'N/A', 'Na'],
    ['abc', 'N/A', 'Na'],
    [99, '', ''],
  ])('names %s', (id, name, shortName) => {
    expect(new SeverityNameByIdPipe().transform(id)).toBe(name);
    expect(new SeverityNameByIdPipe().transform(id, true)).toBe(shortName);
  });
});

describe('VulnerabilityCountPipe', () => {
  it.each([
    ['nonNegatives', ['--', '--', '0', '3']],
    ['hideZeroes', ['--', '-1', '--', '3']],
    ['all', ['--', '-1', '0', '3']],
  ] as const)('shows none, -1, 0 and 3 with %s', (mode, texts) => {
    expect([null, -1, 0, 3].map((x) => new VulnerabilityCountPipe().transform(x, mode))).toEqual(texts);
  });

  it('hides only the negatives by default', () => {
    expect([undefined, -1, 0].map((x) => new VulnerabilityCountPipe().transform(x))).toEqual(['--', '--', '0']);
  });
});

describe('the severity colors', () => {
  const root = document.documentElement.style;
  const option = signal<SeverityColorByNameOption>('all');
  let pipe: SeverityCssStyleByIdPipe;

  beforeEach(() => {
    root.setProperty('--p-red-500', 'red500');
    root.setProperty('--p-red-400', 'red400');
    root.setProperty('--p-red-300', 'red300');
    root.setProperty('--p-blue-500', 'blue500');
    TestBed.configureTestingModule({
      providers: [{ provide: SettingsService, useValue: { severityCssStyleByIdOption: option } }],
    });
    pipe = TestBed.runInInjectionContext(() => new SeverityCssStyleByIdPipe());
  });

  afterEach(() => root.removeProperty('--p-red-500'));

  it('are the ones of the theme', () => {
    expect(SeverityUtils.getCssColor(0)).toBe('red500');
    expect(SeverityUtils.getCssColorHover(0)).toBe('red400');
    expect(SeverityUtils.getCssColorLight(0)).toBe('red300');
    expect(SeverityUtils.getCssColorByName('CRITICAL')).toBe('red500');
    // unknown, for a name it does not know
    expect(SeverityUtils.getCssColorByName('?')).toBe('blue500');
  });

  const color = { background: 'red500', opacity: '1' };
  const gray = { background: 'gray', opacity: '0.2' };
  const hidden = { background: 'transparent', opacity: '0' };

  it.each([
    ['all', [color, color, color, color]],
    ['grayNulls', [gray, gray, color, color]],
    ['grayBelowOne', [gray, gray, gray, color]],
    ['hideNonPositive', [hidden, hidden, hidden, color]],
  ] as const)('with %s, for none, -1, 0 and 3', (value, styles) => {
    expect([null, -1, 0, 3].map((x) => pipe.transform('0', x, value))).toEqual(styles);
  });

  it('follow the option of the settings', () => {
    option.set('hideNonPositive');
    expect(pipe.transform(0, 0)).toEqual(hidden);
    option.set('all');
    expect(pipe.transform(0, 0)).toEqual(color);
  });

  it('of a difference are gray without one, faded below 1', () => {
    const dif = new SeverityDifCssStyleByIdPipe();
    const border = '2px solid var(--p-text-color)';

    expect(dif.transform('0', 2)).toEqual({ ...color, border });
    expect(dif.transform(0, -2)).toEqual({ background: 'red500', opacity: '0.4', border });
    expect(dif.transform(0, 0)).toEqual({ background: 'gray', opacity: '0.4', border: '' });
    expect(dif.transform(0, 2, false)).toEqual({ ...color, border: '' });
  });
});
