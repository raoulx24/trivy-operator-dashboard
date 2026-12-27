import { describe, expect, it } from 'vitest';

import { CompareArgs, TrivyReportCompareService } from './trivy-report-compare.service';

interface Detail {
  matchKey: string;
  count?: number;
  title?: string;
  version?: string | null;
  target?: string;
}
interface Report {
  uid: string;
  details: Detail[];
}

const service = new TrivyReportCompareService();

const compare = (first: Detail[] | null, second: Detail[] | null, groupedFields: (keyof Detail)[] = ['version']) => {
  const dataDtos: Report[] = [];
  if (first) dataDtos.push({ uid: 'first', details: first });
  if (second) dataDtos.push({ uid: 'second', details: second });

  return service.compareReports<Report, Detail>({
    isDependantOnExternalData: false,
    dataDtos,
    firstSelectedTrivyReportId: first ? 'first' : undefined,
    secondSelectedTrivyReportId: second ? 'second' : undefined,
    groupedFields,
  });
};

describe('TrivyReportCompareService', () => {
  describe('which side a detail is on', () => {
    it('marks a detail of the first report only', () => {
      const [row] = compare([{ matchKey: 'a', version: '1.0' }], []);

      expect(row).toMatchObject({ first: true, second: false, firstCount: 1, secondCount: 0, modified: true });
      expect(row.version).toBe('1.0|N/A');
    });

    it('marks a detail of the second report only', () => {
      const [row] = compare([], [{ matchKey: 'a', version: '1.0' }]);

      expect(row).toMatchObject({ first: false, second: true, firstCount: 0, secondCount: 1, modified: true });
      expect(row.version).toBe('N/A|1.0');
    });

    it('does not mark as modified a detail that is the same in both', () => {
      const [row] = compare([{ matchKey: 'a', version: '1.0' }], [{ matchKey: 'a', version: '1.0' }]);

      expect(row).toMatchObject({ first: true, second: true, firstCount: 1, secondCount: 1, modified: false });
      expect(row.version).toBe('1.0');
    });

    it('matches the details by their key: one row per key, the ones of the first report first', () => {
      const rows = compare([{ matchKey: 'a' }, { matchKey: 'b' }], [{ matchKey: 'c' }, { matchKey: 'b' }]);

      expect(rows.map((x) => x.matchKey)).toEqual(['a', 'b', 'c']);
    });
  });

  describe('grouped fields', () => {
    it('shows both values when they differ, and marks the row as modified', () => {
      const [row] = compare([{ matchKey: 'a', version: '1.0' }], [{ matchKey: 'a', version: '2.0' }]);

      expect(row).toMatchObject({ version: '1.0|2.0', modified: true });
    });

    it('joins the distinct values of a side, sorted', () => {
      const [row] = compare(
        [
          { matchKey: 'a', version: '2.0' },
          { matchKey: 'a', version: '1.0' },
          { matchKey: 'a', version: '2.0' },
        ],
        [{ matchKey: 'a', version: '1.0' }],
      );

      expect(row.version).toBe('1.0__2.0|1.0');
      expect(row).toMatchObject({ firstCount: 3, secondCount: 1 });
    });

    it.each([null, undefined, ''])('shows a missing value (%j) as N/A', (version) => {
      const [row] = compare([{ matchKey: 'a', version }], [{ matchKey: 'a', version: '1.0' }]);

      expect(row.version).toBe('N/A|1.0');
    });

    it('is not modified when the value is missing in both', () => {
      const [row] = compare([{ matchKey: 'a', version: null }], [{ matchKey: 'a', version: '' }]);

      expect(row).toMatchObject({ version: 'N/A', modified: false });
    });

    // '|' and '__' are the separators of the grouped values
    it('replaces the separators inside a value with spaces', () => {
      const [row] = compare([{ matchKey: 'a', version: 'x|y_z' }], [{ matchKey: 'a', version: 'x|y_z' }]);

      expect(row.version).toBe('x y z');
    });

    it('compares each grouped field on its own', () => {
      const [row] = compare(
        [{ matchKey: 'a', version: '1.0', target: 'bin' }],
        [{ matchKey: 'a', version: '1.0', target: 'lib' }],
        ['version', 'target'],
      );

      expect(row).toMatchObject({ version: '1.0', target: 'bin|lib', modified: true });
    });

    it('keeps the other fields as they are in the first report, and does not compare them', () => {
      const [row] = compare([{ matchKey: 'a', title: 'one' }], [{ matchKey: 'a', title: 'two' }]);

      expect(row).toMatchObject({ title: 'one', modified: false });
    });

    // a package of an SBOM in several versions: which one became which is not known, so none are paired
    it('shows all the versions of each side in one row, also the ones in both', () => {
      const of = (...versions: string[]) => versions.map((version) => ({ matchKey: 'foo', version }));
      const rows = compare(of('1.0', '2.0'), of('3.0', '2.0'));

      expect(rows).toHaveLength(1);
      expect(rows[0]).toMatchObject({ version: '1.0__2.0|2.0__3.0', firstCount: 2, secondCount: 2, modified: true });
    });

    it('is not modified when both sides have the same several values', () => {
      const details: Detail[] = [
        { matchKey: 'a', version: '1.0' },
        { matchKey: 'a', version: '2.0' },
      ];
      const [row] = compare(details, details);

      expect(row).toMatchObject({ version: '1.0__2.0', firstCount: 2, secondCount: 2, modified: false });
    });
  });

  describe('counts', () => {
    it('adds the count of the details, 1 for the ones without it', () => {
      const [row] = compare([{ matchKey: 'a', count: 3 }, { matchKey: 'a' }], [{ matchKey: 'a', count: 5 }]);

      expect(row).toMatchObject({ firstCount: 4, secondCount: 5 });
    });

    it('marks the row as modified when only the counts differ', () => {
      const [row] = compare([{ matchKey: 'a', count: 2 }], [{ matchKey: 'a', count: 3 }]);

      expect(row.modified).toBe(true);
    });
  });

  describe('what is compared', () => {
    it('compares with nothing when only one report is selected', () => {
      expect(compare([{ matchKey: 'a' }], null)).toHaveLength(1);
      expect(compare(null, [{ matchKey: 'a' }])).toHaveLength(1);
    });

    it('returns no rows without a selected report, or without the reports', () => {
      const args: CompareArgs<Report, Detail> = { isDependantOnExternalData: false, groupedFields: [] };

      expect(
        service.compareReports<Report, Detail>({ ...args, dataDtos: [{ uid: 'x', details: [{ matchKey: 'a' }] }] }),
      ).toEqual([]);
      expect(service.compareReports<Report, Detail>({ ...args, firstSelectedTrivyReportId: 'x' })).toEqual([]);
    });

    it('takes the given reports, not the ones of the list, when they come from outside', () => {
      const rows = service.compareReports<Report, Detail>({
        isDependantOnExternalData: true,
        dataDtos: [{ uid: 'x', details: [{ matchKey: 'of the list' }] }],
        firstSelectedTrivyReportId: 'x',
        firstSelectedDto: { uid: 'x', details: [{ matchKey: 'given' }] },
        groupedFields: [],
      });

      expect(rows.map((x) => x.matchKey)).toEqual(['given']);
    });

    it('does not change the reports, and leaves no working fields in the rows', () => {
      const first: Detail[] = [{ matchKey: 'a', version: '1.0' }];
      const [row] = compare(first, [{ matchKey: 'a', version: '2.0' }]);

      expect(first).toEqual([{ matchKey: 'a', version: '1.0' }]);
      expect(row).not.toHaveProperty('__first');
      expect(row).not.toHaveProperty('__second');
    });
  });
});
