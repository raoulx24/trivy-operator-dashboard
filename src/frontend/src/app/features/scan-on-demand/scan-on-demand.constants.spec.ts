import { describe, expect, it } from 'vitest';

import { OnDemandScanDto } from '@api/models/on-demand-scan-dto';
import {
  missingReportTypes,
  previousDigests,
  scanDuration,
  scanMessage,
  scanReports,
  scanReportTags,
  shortDigest,
  shortImageName,
  toScanRow,
} from './scan-on-demand.constants';

const VR = 'VulnerabilityReport';
const SBOM = 'SbomReport';
const scan = (more: Partial<OnDemandScanDto> = {}): OnDemandScanDto => ({
  id: '1',
  image: 'docker.io/library/nginx:latest',
  imageDigest: 'sha256:0123456789',
  state: 'Completed',
  createdAt: '2026-06-30T10:00:00Z',
  startedAt: '2026-06-30T10:01:00Z',
  finishedAt: '2026-06-30T10:02:05Z',
  requestedReportTypes: [VR, SBOM],
  producedReportTypes: [VR, SBOM],
  ...more,
});

describe('scan on demand', () => {
  it('times a scan from its start to its end, or to now while it runs', () => {
    const now = Date.parse('2026-06-30T10:11:09Z');

    expect(scanDuration(scan(), now)).toBe('1:05');
    expect(scanDuration(scan({ state: 'Running', finishedAt: null }), now)).toBe('10:09');
    expect(scanDuration(scan({ state: 'Pending', startedAt: null, finishedAt: null }), now)).toBe('–');
    // cancelled before it started: from its creation
    expect(scanDuration(scan({ state: 'Cancelled', startedAt: null }), now)).toBe('2:05');
    // the clocks of the server and the browser differ
    expect(scanDuration(scan({ state: 'Running', finishedAt: null }), Date.parse('2026-06-30T10:00:59Z'))).toBe('0:00');
  });

  it('misses reports only once completed', () => {
    const produced = { producedReportTypes: [VR] };

    expect(missingReportTypes(scan(produced))).toEqual([SBOM]);
    expect(missingReportTypes(scan({ ...produced, state: 'Running' }))).toEqual([]);
    expect(missingReportTypes(scan())).toEqual([]);
    expect(scanReports(scan(produced))).toBe('VR -SBOM');
    expect(scanReports(scan({ ...produced, state: 'Running' }))).toBe('VR SBOM');
  });

  it('tags the reports requested, the ones produced stand out', () => {
    const tags = (dto: OnDemandScanDto) => scanReportTags(dto).map((x) => [x.label, x.isPrimary, x.tooltip]);

    expect(tags(scan({ producedReportTypes: [VR], requestedReportTypes: [VR, SBOM, 'New'] }))).toEqual([
      ['VR', true, 'Vulnerabilities'],
      ['SBOM', false, 'SBOM'],
      ['New', false, 'New'],
    ]);
    expect(tags(scan({ state: 'Running' })).map((x) => x[1])).toEqual([false, false]);
  });

  describe('the previous digest', () => {
    const at = (id: string, hour: string, digest: string | null, more: Partial<OnDemandScanDto> = {}) =>
      scan({ id, createdAt: `2026-06-30T${hour}:00:00Z`, imageDigest: digest, ...more });

    it('is that of the scan before of the same image, where it changed', () => {
      // the page has them newest first
      const scans = [at('4', '13', 'c'), at('3', '12', 'b'), at('2', '11', 'a'), at('1', '10', 'a')];

      expect([...previousDigests(scans)]).toEqual([
        ['3', 'a'],
        ['4', 'b'],
      ]);
      expect(scans.map((x) => x.id)).toEqual(['4', '3', '2', '1']);
    });

    it('skips other images, and the scans that did not complete or have no digest', () => {
      const scans = [
        at('1', '10', 'a'),
        at('2', '11', 'b', { image: 'redis:7' }),
        at('3', '12', 'c', { state: 'Failed' }),
        at('4', '13', null),
        at('5', '14', 'a'),
      ];

      expect(previousDigests(scans).size).toBe(0);
    });
  });

  it('says why a scan failed, or what changed and what is missing', () => {
    const missing = 'SBOM requested but not produced (not ready in time, or the report failed)';
    const incomplete = scan({ producedReportTypes: [VR] });

    expect(scanMessage(scan())).toBeUndefined();
    expect(scanMessage(incomplete)).toBe(missing);
    expect(scanMessage(incomplete, 'sha256:abcdefabcdef')).toBe(`was sha256:abcdefa...; ${missing}`);
    expect(scanMessage(scan({ failureMessage: 'no such image' }), 'sha256:abc')).toBe('no such image');
  });

  it.each([
    // [inspect, rescan, cancel, delete] disabled
    ['Pending', [true, true, false, true]],
    ['Running', [true, true, false, true]],
    ['Completed', [false, false, true, false]],
    ['Failed', [true, false, true, false]],
    ['TimedOut', [true, false, true, false]],
    ['Cancelled', [true, false, true, false]],
  ])('disables the buttons that make no sense for a scan %s', (state, disabled) => {
    const buttons = (canChange: boolean) => {
      const row = toScanRow(scan({ state }), undefined, canChange);
      return [row.isInspectDisabled, row.isRescanDisabled, row.isCancelDisabled, row.isDeleteDisabled];
    };

    expect(buttons(true)).toEqual(disabled);
    // who may not change anything can still inspect
    expect(buttons(false)).toEqual([disabled[0], true, true, true]);
  });

  it('makes a row of a scan', () => {
    const row = toScanRow(scan(), 'sha256:old');

    expect(row).toMatchObject({
      imageAndDigest: 'docker.io/library/nginx:latest|sha256:0123456789',
      duration: '1:05',
      failureMessage: 'was sha256:old...',
      messageTags: [{ label: 'digest changed', tooltip: 'The previous scan of this image resolved sha256:old' }],
    });
    expect(toScanRow(scan({ imageDigest: null }))).toMatchObject({
      imageAndDigest: 'docker.io/library/nginx:latest|',
      messageTags: [],
      isInspectDisabled: true,
    });
  });

  it('shortens the names', () => {
    expect(shortImageName('docker.io/library/nginx:latest')).toBe('nginx:latest');
    expect(shortDigest('sha256:0123456789')).toBe('sha256:0123456');
    expect(shortDigest('0123456789')).toBe('0123456');
  });
});
