import { describe, expect, it } from 'vitest';

import { CompareSearchSpec, ReportSearchSpec, ReportSearchUtils } from './report-search.utils';

interface Detail {
  id: string;
  title?: string | null;
}
interface Report {
  image: string;
  details?: Detail[] | null;
}

const spec: ReportSearchSpec<Report, Detail> = {
  reportTexts: (report) => [report.image],
  details: (report) => report.details,
  detailTexts: (detail) => [detail.id, detail.title],
};

const nginx: Report = { image: 'nginx:1.29', details: [{ id: 'CVE-1', title: 'Overflow' }, { id: 'CVE-2' }] };
const redis: Report = { image: 'redis:8', details: [{ id: 'CVE-3', title: null }] };
const empty: Report = { image: 'empty:1', details: null };
const reports = [nginx, redis, empty];

describe('ReportSearchUtils.filterReports', () => {
  it.each(['', '   ', null, undefined])('keeps the same array without a term (%j)', (term) => {
    expect(ReportSearchUtils.filterReports(reports, spec, term)).toBe(reports);
  });

  it('looks in the report and in its details, in any case and trimmed', () => {
    expect(ReportSearchUtils.filterReports(reports, spec, ' NGINX ')).toEqual([nginx]);
    expect(ReportSearchUtils.filterReports(reports, spec, 'overFLOW')).toEqual([nginx]);
    expect(ReportSearchUtils.filterReports(reports, spec, 'cve-')).toEqual([nginx, redis]);
  });

  it('returns nothing when the term is nowhere', () => {
    expect(ReportSearchUtils.filterReports(reports, spec, 'postgres')).toEqual([]);
  });

  it('looks only in the report when the spec has no details', () => {
    const reportOnly: ReportSearchSpec<Report, Detail> = { reportTexts: spec.reportTexts };

    expect(ReportSearchUtils.filterReports(reports, reportOnly, 'cve-1')).toEqual([]);
  });
});

describe('ReportSearchUtils.detailDimmer', () => {
  it('dims the details without the term when it is in some of them', () => {
    const dimmer = ReportSearchUtils.detailDimmer(spec, nginx, 'cve-2');

    expect(nginx.details!.map((x) => dimmer!(x))).toEqual([true, false]);
  });

  it.each([
    ['there is no term', nginx, ' '],
    ['there is no report', null, 'cve'],
    ['the term is in the report itself', { image: 'cve-2-tool', details: nginx.details }, 'cve-2'],
    ['the term is in none of the details', nginx, 'postgres'],
    ['the report has no details', empty, 'cve'],
  ])('dims nothing when %s', (_, report, term) => {
    expect(ReportSearchUtils.detailDimmer(spec, report, term)).toBeUndefined();
  });

  it('dims nothing when the spec does not look in the details', () => {
    expect(ReportSearchUtils.detailDimmer({ reportTexts: spec.reportTexts }, nginx, 'cve-2')).toBeUndefined();
  });
});

describe('ReportSearchUtils.filterCompared', () => {
  interface Row {
    package: string | null;
  }
  const compareSpec: CompareSearchSpec<Row> = { texts: (row) => [row.package], placeholder: 'Package…' };
  // as TrivyReportCompareService makes them: 'a__b' the values of a side, 'x|y' the two sides, '_' of a value as a space
  const rows: Row[] = [{ package: 'libssl 3|openssl' }, { package: 'curl__wget' }, { package: null }];

  it('keeps the same array without a term or a spec', () => {
    expect(ReportSearchUtils.filterCompared(rows, compareSpec, ' ')).toBe(rows);
    expect(ReportSearchUtils.filterCompared(rows, undefined, 'curl')).toBe(rows);
  });

  it('finds a value of any side', () => {
    expect(ReportSearchUtils.filterCompared(rows, compareSpec, 'openssl')).toEqual([rows[0]]);
    expect(ReportSearchUtils.filterCompared(rows, compareSpec, 'WGET')).toEqual([rows[1]]);
  });

  it('finds a value typed with the underscore it really has', () => {
    expect(ReportSearchUtils.filterCompared(rows, compareSpec, 'libssl_3')).toEqual([rows[0]]);
  });

  it('takes a term made only of separators as no term', () => {
    expect(ReportSearchUtils.filterCompared(rows, compareSpec, '_|')).toBe(rows);
  });
});
