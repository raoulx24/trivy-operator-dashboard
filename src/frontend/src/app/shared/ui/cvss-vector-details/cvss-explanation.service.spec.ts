import { describe, expect, it } from 'vitest';

import { CvssExplanationService } from './cvss-explanation.service';

describe('CvssExplanationService', () => {
  const service = new CvssExplanationService();
  const names = (vector: string, version: string) =>
    service.explain(vector, version).metrics.map((x) => `${x.abbreviation}: ${x.name} = ${x.valueName}`);
  const radar = (vector: string, version: string) =>
    Object.fromEntries(service.explain(vector, version).radar.map((x) => [x.abbreviation, x.value]));

  it('explains a vector of version 3', () => {
    expect(names('CVSS:3.1/AV:N/AC:L/PR:N/UI:R/S:C/C:H/I:L/A:N', '3.1')).toEqual([
      'AV: Attack Vector = Network',
      'AC: Attack Complexity = Low',
      'PR: Privileges Required = None',
      'UI: User Interaction = Required',
      'S: Scope = Changed',
      'C: Confidentiality = High',
      'I: Integrity = Low',
      'A: Availability = None',
    ]);
  });

  it('explains a vector of version 2, which has no prefix', () => {
    expect(names('AV:N/AC:M/Au:S/C:P/I:C/A:N', '2.0')).toEqual([
      'AV: Access Vector = Network',
      'AC: Access Complexity = Medium',
      'Au: Authentication = Single',
      'C: Confidentiality = Partial',
      'I: Integrity = Complete',
      'A: Availability = None',
    ]);
  });

  it('explains a vector of version 4, the subsequent systems too', () => {
    expect(names('CVSS:4.0/AT:P/VC:H/SC:N/E:A', '4.0')).toEqual([
      'AT: Attack Requirements = Present',
      'VC: Vulnerable System Confidentiality = High',
      'SC: Subsequent System Confidentiality = None',
      'E: Exploit Maturity = Attacked',
    ]);
  });

  it('describes the value of each metric', () => {
    for (const metric of service.explain('CVSS:3.1/AV:N/AC:L/PR:N/UI:R/S:C/C:H/I:L/A:N', '3.1').metrics) {
      expect(metric.description).toBeTruthy();
    }
  });

  it('lists apart, by group, the metrics left not defined', () => {
    const { metrics, notDefined } = service.explain('CVSS:4.0/AV:N/E:X/CR:X/IR:H/AR:X/MAV:X/S:X', '4.0');

    expect(metrics.map((x) => x.abbreviation)).toEqual(['AV', 'IR']);
    expect(notDefined).toEqual([
      { group: 'Threat', abbreviations: ['E'] },
      { group: 'Security Requirements', abbreviations: ['CR', 'AR'] },
      { group: 'Modified Base Metrics', abbreviations: ['MAV'] },
      { group: 'Supplemental', abbreviations: ['S'] },
    ]);
  });

  it('keeps the metrics and the values it does not know, as they are', () => {
    expect(names('CVSS:3.1/AV:Q/ZZ:1/broken/', '3.1')).toEqual(['AV: Attack Vector = Q', 'ZZ: ZZ = 1']);
  });

  it('draws a base metric further out the worse it is, never at the centre', () => {
    expect(radar('CVSS:3.1/AV:P/AC:L/PR:L/UI:N/S:U/C:N/I:L/A:H', '3.1')).toEqual({
      AV: 0.25,
      AC: 1,
      PR: 2 / 3,
      UI: 1,
      S: 0.5,
      C: 1 / 3,
      I: 2 / 3,
      A: 1,
    });
    expect(radar('AV:L/AC:L/Au:M/C:P', '2.0')).toEqual({ AV: 1 / 3, AC: 1, Au: 1 / 3, C: 2 / 3 });
  });

  it('draws the base metrics of version 4 in their own order, whatever the one of the vector', () => {
    expect(service.explain('CVSS:4.0/SA:N/VC:H/AV:N/E:A', '4.0').radar.map((x) => x.label)).toEqual([
      'Attack Vector',
      'VS Confidentiality',
      'SS Availability',
    ]);
  });

  it('draws no axis for a missing metric or a value it does not know', () => {
    expect(radar('CVSS:3.1/AV:Q/AC:L', '3.1')).toEqual({ AC: 1 });
  });
});
