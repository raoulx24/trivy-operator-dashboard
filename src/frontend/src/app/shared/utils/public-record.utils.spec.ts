import { describe, expect, it } from 'vitest';

import { cvssVersion, cweUrl, toOsvId, unwrapText, vulnerabilityPageUrl } from './public-record.utils';

describe('public record utils', () => {
  it('links a CWE to MITRE, and not what is no CWE number', () => {
    expect(cweUrl('CWE-79')).toBe('https://cwe.mitre.org/data/definitions/79.html');
    expect(cweUrl('cwe-1321')).toBe('https://cwe.mitre.org/data/definitions/1321.html');
    expect(cweUrl('NVD-CWE-noinfo')).toBeUndefined();
    expect(cweUrl('CWE-')).toBeUndefined();
  });

  it.each([
    [' ghsa-JFH8-c2jp-5V3Q ', 'GHSA-jfh8-c2jp-5v3q'],
    ['CGA-2HXF-ABCD-1234', 'CGA-2hxf-abcd-1234'],
    ['rhsa-2024:1234', 'RHSA-2024:1234'],
  ])('writes the id %s as OSV.dev has it', (id, osvId) => {
    expect(toOsvId(id)).toBe(osvId);
  });

  it('links a CVE to CVE.org, and the others to OSV.dev', () => {
    expect(vulnerabilityPageUrl(' cve-2021-44228')).toBe('https://www.cve.org/CVERecord?id=CVE-2021-44228');
    expect(vulnerabilityPageUrl('GHSA-JFH8-C2JP-5V3Q')).toBe('https://osv.dev/vulnerability/GHSA-jfh8-c2jp-5v3q');
    expect(vulnerabilityPageUrl('RHSA-2024:1234')).toBe('https://osv.dev/vulnerability/RHSA-2024%3A1234');
  });

  it.each([
    ['joins the lines of a paragraph', 'one\ntwo\nthree', 'one two three'],
    ['keeps the paragraphs', 'one\ntwo\n\nthree', 'one two\n\nthree'],
    ['makes one break of many blank lines', 'one\n \n\t\n\ntwo', 'one\n\ntwo'],
    ['reads the line ends of Windows and old Macs', 'one\r\ntwo\r\n\r\nthree\rfour', 'one two\n\nthree four'],
    ['drops the spaces around', '\n  one  \ntwo \n', 'one two'],
  ])('unwrapping a text %s', (_, text, expected) => {
    expect(unwrapText(text)).toBe(expected);
  });

  it('unwraps no text to an empty one', () => {
    expect(unwrapText(null)).toBe('');
    expect(unwrapText(undefined)).toBe('');
  });

  it.each([
    ['CVSS_V3', 'CVSS:3.1/AV:N', '3.1'],
    ['CVSS_V4', 'CVSS:4.0/AV:N', '4.0'],
    // the vector says more than the type
    ['CVSS_V3', 'cvss:3.0/AV:N', '3.0'],
    ['CVSS_V2', 'AV:N/AC:L/Au:N/C:P/I:P/A:P', '2.0'],
    ['Ubuntu', 'medium', undefined],
  ])('the CVSS version of %s %s is %s', (type, vector, version) => {
    expect(cvssVersion(type, vector)).toBe(version);
  });
});
