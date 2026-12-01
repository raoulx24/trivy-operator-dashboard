// The search of a report page (the search box of the page toolbar): free text, case-insensitive, looked for in some fields
// of a report (its row) and of its details. A report is shown when the text is in one of them; its details are all shown,
// the ones without the text dimmed when the text was found in the details (when it was found in the report row itself,
// nothing is dimmed).
export interface ReportSearchSpec<TReport, TDetail> {
  // the texts of the row searched (e.g. the image, the workloads)
  reportTexts: (report: TReport) => (string | null | undefined)[];
  // the details of a report, and the texts of a detail searched (e.g. the CVE id, the package)
  details?: (report: TReport) => TDetail[] | null | undefined;
  detailTexts?: (detail: TDetail) => (string | null | undefined)[];
}

// The search of a compare (the search box of its bar): free text, case-insensitive, looked for in some of the columns the
// compare shows (not in all: e.g. not the versions, the dates or the long texts); a compared row is shown when the text is
// in one of them.
export interface CompareSearchSpec<TDetail> {
  // the texts of a compared row searched (e.g. the package, the CVE id, the title)
  texts: (row: TDetail) => (string | null | undefined)[];
  // the placeholder of the box, e.g. "Package, CVE or title…"
  placeholder: string;
  // the tooltip of the box, e.g. "Looks in the packages, the CVE ids and the titles"
  title?: string;
}

export class ReportSearchUtils {
  // the term as compared (lower case, trimmed); empty = no search
  static normalize(term: string | null | undefined): string {
    return (term ?? '').trim().toLowerCase();
  }

  static textsMatch(texts: (string | null | undefined)[], normalizedTerm: string): boolean {
    return texts.some((text) => !!text && text.toLowerCase().includes(normalizedTerm));
  }

  // the rows of a compare with the term in one of the texts of the spec; all of them without a term (or a spec).
  // The grouped columns of a compare hold their values joined ('a__b', the two sides 'a|b'), the '|' and '_' of the values
  // themselves made spaces (TrivyReportCompareService), so the term and the texts are compared with '|' and '_' as spaces
  static filterCompared<TRow>(
    rows: TRow[],
    spec: CompareSearchSpec<TRow> | null | undefined,
    term: string | null | undefined,
  ): TRow[] {
    const normalizedTerm = ReportSearchUtils.normalizeCompared(term);
    if (!normalizedTerm || !spec) return rows;

    return rows.filter((row) =>
      spec.texts(row).some((text) => !!text && ReportSearchUtils.normalizeCompared(text).includes(normalizedTerm)),
    );
  }

  private static normalizeCompared(text: string | null | undefined): string {
    return (text ?? '').toLowerCase().replace(/[|_]+/g, ' ').trim();
  }

  static detailMatches<TReport, TDetail>(
    spec: ReportSearchSpec<TReport, TDetail>,
    detail: TDetail,
    normalizedTerm: string,
  ): boolean {
    return !!spec.detailTexts && ReportSearchUtils.textsMatch(spec.detailTexts(detail), normalizedTerm);
  }

  static reportMatches<TReport, TDetail>(
    spec: ReportSearchSpec<TReport, TDetail>,
    report: TReport,
    normalizedTerm: string,
  ): boolean {
    if (!normalizedTerm) return true;
    if (ReportSearchUtils.textsMatch(spec.reportTexts(report), normalizedTerm)) return true;

    return (spec.details?.(report) ?? []).some((detail) =>
      ReportSearchUtils.detailMatches(spec, detail, normalizedTerm),
    );
  }

  static filterReports<TReport, TDetail>(
    reports: TReport[],
    spec: ReportSearchSpec<TReport, TDetail>,
    term: string | null | undefined,
  ): TReport[] {
    const normalizedTerm = ReportSearchUtils.normalize(term);
    if (!normalizedTerm) return reports;

    return reports.filter((report) => ReportSearchUtils.reportMatches(spec, report, normalizedTerm));
  }

  // the dimmer of the details table of a report: undefined (nothing dimmed) without a search, or when the text is in the
  // report row itself or in none of its details
  static detailDimmer<TReport, TDetail>(
    spec: ReportSearchSpec<TReport, TDetail>,
    report: TReport | null | undefined,
    term: string | null | undefined,
  ): ((detail: TDetail) => boolean) | undefined {
    const normalizedTerm = ReportSearchUtils.normalize(term);
    if (!normalizedTerm || !report || !spec.detailTexts) return undefined;
    if (ReportSearchUtils.textsMatch(spec.reportTexts(report), normalizedTerm)) return undefined;

    const details = spec.details?.(report) ?? [];
    if (!details.some((detail) => ReportSearchUtils.detailMatches(spec, detail, normalizedTerm))) return undefined;

    return (detail: TDetail) => !ReportSearchUtils.detailMatches(spec, detail, normalizedTerm);
  }
}
