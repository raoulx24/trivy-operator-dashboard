import { describe, expect, it } from 'vitest';

import { VersionUtils } from './version.utils';

describe('VersionUtils', () => {
  it.each([
    ['1.9', 10900],
    ['1.9.3', 10903],
    ['v2.0.0', 20000],
    ['', 0],
  ])('reads "%s" as %i', (version, expected) => {
    expect(VersionUtils.parseVersion(version)).toBe(expected);
  });

  it('orders the parts as numbers, not as text', () => {
    expect(VersionUtils.parseVersion('1.10')).toBeGreaterThan(VersionUtils.parseVersion('1.9'));
  });

  // by design: the betas are not public
  it('reads a pre-release as its final version', () => {
    expect(VersionUtils.parseVersion('2.0.0-beta.1-391')).toBe(VersionUtils.parseVersion('2.0.0'));
  });
});
