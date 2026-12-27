import { describe, expect, it } from 'vitest';

import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { ImageUpdateUtils } from '@shared/utils/image-update.utils';
import { imageUpdateColumns, isFloating, SCAN_NEWER_FIELD, toImageUpdateRow } from './image-updates.constants';

// the numbers of the backend enums
const EXCLUDED = 2;
const PENDING = 0;
const CURRENT = 1;
const MOVED = 2;
const ERROR = 4;
const NOT_COMPARABLE = 3;
const INCOMPLETE = 5;

// an image checked: its tag did not move and there is nothing newer
const image = (more: Partial<ImageUpdateInfoDto> = {}): ImageUpdateInfoDto => ({
  registry: 'docker.io',
  repository: 'library/nginx',
  tag: '1.2.3',
  digest: 'sha256:a',
  namespaceNames: ['web', 'api'],
  workloads: 2,
  status: 1,
  // of the images that are not excluded too: the enum has no "none"
  exclusionReason: 0,
  tagState: CURRENT,
  newerTagState: 1,
  awaitingRescan: false,
  ...more,
});
const row = (more: Partial<ImageUpdateInfoDto> = {}, isScanOnDemandEnabled = true) =>
  toImageUpdateRow(image(more), isScanOnDemandEnabled);

describe('image updates', () => {
  it.each([
    [PENDING, 'Pending'],
    [CURRENT, 'Unchanged'],
    [MOVED, 'Rebuilt upstream'],
    [3, 'Pending'],
    [ERROR, 'Error'],
  ])('a tag in the state %s is "%s"', (tagState, check) => {
    expect(row({ tagState }).check).toBe(check);
  });

  it('a moved tag already pulled is only pending a rescan', () => {
    expect(row({ tagState: MOVED, awaitingRescan: true }).check).toBe('Rescan pending');
    expect(row({ tagState: CURRENT, awaitingRescan: true }).check).toBe('Unchanged');
  });

  it.each([
    [0, 'Registry denied', 'deny list'],
    [1, 'Registry not allowed', 'allow list'],
    [2, 'Floating tag', 'not a version'],
    [3, 'Digest only', 'digest only'],
    [4, 'Pre-release', 'pre-release'],
  ])('an image excluded for the reason %s says so: %s', (exclusionReason, check, message) => {
    const excluded = row({ status: EXCLUDED, exclusionReason, tagState: MOVED });

    expect(excluded.check).toBe(check);
    expect(excluded.errorMessage).toContain(message);
  });

  it('keeps the error of the backend as the message', () => {
    expect(row({ errorMessage: 'timeout' }).errorMessage).toBe('timeout');
    expect(row().errorMessage).toBeUndefined();
  });

  it('a tag that is no version is floating, unless the image is excluded', () => {
    expect(isFloating(image({ newerTagState: NOT_COMPARABLE }))).toBe(true);
    expect(isFloating(image())).toBe(false);
    expect(isFloating(image({ newerTagState: NOT_COMPARABLE, status: EXCLUDED }))).toBe(false);
    expect(row({ newerTagState: NOT_COMPARABLE }).checkTags.map((x) => x.label)).toEqual(['Floating']);
    expect(row().checkTags).toEqual([]);
  });

  describe('the newer tags', () => {
    const tags = (more: Partial<ImageUpdateInfoDto>) =>
      row(more).newerTags.map((x) => `${x.label}${x.isPrimary ? '*' : ''}`);

    it('are the patch, which stands out, the minor and the major', () => {
      expect(tags({ newerMajor: '2.0.0', newerMinor: '1.3.0', newerPatch: '1.2.4' })).toEqual([
        '1.2.4*',
        '1.3.0',
        '2.0.0',
      ]);
      expect(tags({})).toEqual([]);
    });

    it('come with what is wrong with them', () => {
      expect(tags({ newerTagState: INCOMPLETE, newerMinor: '1.3.0' })).toEqual(['1.3.0', 'incomplete']);
      expect(tags({ newerTagState: PENDING })).toEqual(['pending']);
      expect(tags({ newerTagState: PENDING, status: EXCLUDED })).toEqual([]);
      expect(row({ newerTagState: ERROR, errorMessage: 'timeout' }).newerTags).toMatchObject([
        { label: 'error', tooltip: 'timeout' },
      ]);
    });
  });

  it('scans the closest newer tag, when there is one and scan on demand is on', () => {
    const all = { newerMajor: '2.0.0', newerMinor: '1.3.0', newerPatch: '1.2.4' };

    expect(row(all)).toMatchObject({ scanNewerTag: '1.2.4', isScanNewerDisabled: false });
    expect(row({ ...all, newerPatch: null }).scanNewerTag).toBe('1.3.0');
    expect(row({ newerMajor: '2.0.0' }).scanNewerTag).toBe('2.0.0');
    expect(row()).toMatchObject({ scanNewerTag: undefined, isScanNewerDisabled: true });
    expect(row(all, false).isScanNewerDisabled).toBe(true);
    const hasColumn = (isOn: boolean) => imageUpdateColumns(isOn).some((x) => x.field === SCAN_NEWER_FIELD);
    expect([hasColumn(true), hasColumn(false)]).toEqual([true, false]);
  });

  it('writes the reference of the image, with or without a tag', () => {
    expect(row()).toMatchObject({
      image: 'docker.io/library/nginx:1.2.3',
      imageAndDigest: 'docker.io/library/nginx:1.2.3|sha256:a',
      namespaceNamesText: 'web, api',
      isHistoryUnavailable: false,
    });
    expect(row({ tag: null })).toMatchObject({ image: 'docker.io/library/nginx', isHistoryUnavailable: true });
  });
});

describe('ImageUpdateUtils', () => {
  it.each([
    [{}, false, ''],
    [{ newerPatch: '1.2.4', newerMajor: '2.0.0' }, true, 'Newer patch 1.2.4, major 2.0.0'],
    [{ newerMinor: '1.3.0' }, true, 'Newer minor 1.3.0'],
    [{ tagState: MOVED }, true, 'The tag was rebuilt upstream'],
    [{ tagState: MOVED, newerMinor: '1.3.0' }, true, 'Newer minor 1.3.0'],
    [{ tagState: ERROR }, false, ''],
  ])('of %o: has an update %s, "%s"', (more, hasUpdate, text) => {
    expect(ImageUpdateUtils.hasUpdate(image(more))).toBe(hasUpdate);
    expect(ImageUpdateUtils.describe(image(more))).toBe(text);
  });
});
