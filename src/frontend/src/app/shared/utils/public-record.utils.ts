// helpers shared by the public records of a vulnerability: CVE (app-cve-record) and advisory (app-advisory-record)

// CWE-79 -> its MITRE page; NVD-CWE-Other, NVD-CWE-noinfo have none
export function cweUrl(weakness: string): string | undefined {
  const match = /^CWE-(\d+)$/i.exec(weakness);

  return match ? `https://cwe.mitre.org/data/definitions/${match[1]}.html` : undefined;
}

// some descriptions are hard-wrapped at ~80 chars; single line breaks are joined, blank lines stay paragraph breaks
// (a run of blank lines, or lines with only spaces, is one paragraph break: the text is shown with pre-line)
export function unwrapText(text: string | null | undefined): string {
  return (text ?? '')
    .replace(/\r\n?/g, '\n')
    .replace(/[ \t]+\n/g, '\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim()
    .replace(/([^\n])\n(?!\n)/g, '$1 ');
}

// the ids are uppercase in the dashboard, OSV.dev looks them up case sensitively: GHSA and CGA have a lowercase body
// (same rule as the backend OsvClient)
export function toOsvId(id: string): string {
  const upper = id.trim().toUpperCase();

  for (const prefix of ['GHSA-', 'CGA-']) {
    if (upper.startsWith(prefix)) {
      return prefix + upper.slice(prefix.length).toLowerCase();
    }
  }

  return upper;
}

// the public page of a vulnerability id: CVE.org for a CVE, OSV.dev for the others
export function vulnerabilityPageUrl(id: string): string {
  const upper = id.trim().toUpperCase();

  return upper.startsWith('CVE-')
    ? `https://www.cve.org/CVERecord?id=${encodeURIComponent(upper)}`
    : `https://osv.dev/vulnerability/${encodeURIComponent(toOsvId(upper))}`;
}

// the CVSS version of an OSV severity: from the vector (CVSS:3.1/...), else from the type (CVSS_V2 has no prefix);
// undefined when it is not a CVSS one (e.g. the Ubuntu priority)
export function cvssVersion(type: string, vector: string): string | undefined {
  const prefix = /^CVSS:(\d+(?:\.\d+)?)\//i.exec(vector);

  if (prefix) {
    return prefix[1];
  }

  const fromType = /^CVSS_V(\d)$/i.exec(type);

  return fromType ? `${fromType[1]}.0` : undefined;
}
