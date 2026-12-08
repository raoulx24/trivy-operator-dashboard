import { Injectable } from '@angular/core';

import { RadarChartAxis } from '../radar-chart/radar-chart.types';

export interface CvssMetricExplanation {
  abbreviation: string;
  name: string;
  value: string;
  valueName: string;
  description: string;
}

// metrics left on 'Not Defined' (X), grouped - they say nothing, so they are listed apart from the explained ones
export interface CvssNotDefinedGroup {
  group: string;
  abbreviations: string[];
}

// a base metric on the radar; abbreviation is the one of its CvssMetricExplanation
export interface CvssRadarAxis extends RadarChartAxis {
  abbreviation: string;
}

export interface CvssExplanation {
  metrics: CvssMetricExplanation[];
  notDefined: CvssNotDefinedGroup[];
  // the base metrics, in the order of the radar
  radar: CvssRadarAxis[];
}

// a base metric that gets a radar axis; order: its values from the least to the most severe (an attacker's view: the
// easier the attack and the bigger the impact, the further out), spread evenly up to 1 (the lowest is not at 0)
interface CvssRadarDefinition {
  abbreviation: string;
  // the axis label, when shorter than the name of the metric
  label?: string;
  order: readonly string[];
}

interface CvssValueDefinition {
  name: string;
  description: string;
}

interface CvssMetricDefinition {
  name: string;
  // set for the metrics that may be left Not Defined (v4.0 threat, environmental and supplemental ones)
  group?: string;
  values: Readonly<Record<string, CvssValueDefinition>>;
}

type CvssMetricDefinitions = Readonly<Record<string, CvssMetricDefinition>>;

// explains the metrics of a CVSS vector string (e.g. CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H)
// the definitions are the fixed ones of the FIRST specifications (v2 complete guide, v3.0/3.1 and v4.0 specification
// documents), so nothing is fetched; the providers send only the version and the vector string
@Injectable({ providedIn: 'root' })
export class CvssExplanationService {
  // metrics not known are still listed, with their raw abbreviation and value
  explain(vectorString: string, version: string): CvssExplanation {
    const definitions = this.getDefinitions(version);
    const metrics: CvssMetricExplanation[] = [];
    const notDefined = new Map<string, string[]>();

    vectorString
      .split('/')
      .map((part) => part.split(':'))
      .filter(([key, value]) => key && value && key !== 'CVSS')
      .forEach(([key, value]) => {
        const metric = definitions[key];

        if (metric?.group && value === 'X') {
          notDefined.set(metric.group, [...(notDefined.get(metric.group) ?? []), key]);
          return;
        }

        const valueDefinition = metric?.values[value];

        metrics.push({
          abbreviation: key,
          name: metric?.name ?? key,
          value,
          valueName: valueDefinition?.name ?? value,
          description: valueDefinition?.description ?? '',
        });
      });

    return {
      metrics,
      notDefined: [...notDefined].map(([group, abbreviations]) => ({ group, abbreviations })),
      radar: this.radar(metrics, version),
    };
  }

  // metrics missing from the vector, or with a value not known, get no axis
  private radar(metrics: CvssMetricExplanation[], version: string): CvssRadarAxis[] {
    return this.getRadarDefinitions(version).flatMap((definition) => {
      const metric = metrics.find((x) => x.abbreviation === definition.abbreviation);
      const position = metric ? definition.order.indexOf(metric.value) : -1;

      if (!metric || position < 0) {
        return [];
      }

      return [
        {
          abbreviation: metric.abbreviation,
          label: definition.label ?? metric.name,
          // n values take the n upper steps of n: the lowest is one step above the centre, so no value is drawn at 0
          // and a vector with several low values does not collapse into spikes
          value: (position + 1) / definition.order.length,
        },
      ];
    });
  }

  private getRadarDefinitions(version: string): readonly CvssRadarDefinition[] {
    if (version.startsWith('4')) {
      return v4Radar;
    }

    return version.startsWith('3') ? v3Radar : v2Radar;
  }

  private getDefinitions(version: string): CvssMetricDefinitions {
    if (version.startsWith('4')) {
      return v4;
    }

    return version.startsWith('3') ? v3 : v2;
  }
}

const def = (name: string, description: string): CvssValueDefinition => ({ name, description });

const impactOrder = ['N', 'L', 'H'] as const;

// the radar axes: the base metrics of each version, clockwise from the top
const v4Radar: readonly CvssRadarDefinition[] = [
  { abbreviation: 'AV', order: ['P', 'L', 'A', 'N'] },
  { abbreviation: 'AC', order: ['H', 'L'] },
  { abbreviation: 'AT', order: ['P', 'N'] },
  { abbreviation: 'PR', order: ['H', 'L', 'N'] },
  { abbreviation: 'UI', order: ['A', 'P', 'N'] },
  { abbreviation: 'VC', label: 'VS Confidentiality', order: impactOrder },
  { abbreviation: 'VI', label: 'VS Integrity', order: impactOrder },
  { abbreviation: 'VA', label: 'VS Availability', order: impactOrder },
  { abbreviation: 'SC', label: 'SS Confidentiality', order: impactOrder },
  { abbreviation: 'SI', label: 'SS Integrity', order: impactOrder },
  { abbreviation: 'SA', label: 'SS Availability', order: impactOrder },
];

const v3Radar: readonly CvssRadarDefinition[] = [
  { abbreviation: 'AV', order: ['P', 'L', 'A', 'N'] },
  { abbreviation: 'AC', order: ['H', 'L'] },
  { abbreviation: 'PR', order: ['H', 'L', 'N'] },
  { abbreviation: 'UI', order: ['R', 'N'] },
  { abbreviation: 'S', order: ['U', 'C'] },
  { abbreviation: 'C', order: impactOrder },
  { abbreviation: 'I', order: impactOrder },
  { abbreviation: 'A', order: impactOrder },
];

const v2Radar: readonly CvssRadarDefinition[] = [
  { abbreviation: 'AV', order: ['L', 'A', 'N'] },
  { abbreviation: 'AC', order: ['H', 'M', 'L'] },
  { abbreviation: 'Au', order: ['M', 'S', 'N'] },
  { abbreviation: 'C', order: ['N', 'P', 'C'] },
  { abbreviation: 'I', order: ['N', 'P', 'C'] },
  { abbreviation: 'A', order: ['N', 'P', 'C'] },
];

// v3.0 / v3.1
const v3: CvssMetricDefinitions = {
  AV: {
    name: 'Attack Vector',
    values: {
      N: def(
        'Network',
        'The component is bound to the network stack and the attack can be launched remotely, even across routers.',
      ),
      A: def(
        'Adjacent',
        'The attack is limited to the same shared physical or logical network (e.g. Bluetooth, local subnet); it cannot cross a router.',
      ),
      L: def(
        'Local',
        'The component is not bound to the network; the attacker needs local access, or a user must be tricked into opening a file.',
      ),
      P: def('Physical', 'The attacker needs to physically touch or manipulate the vulnerable component.'),
    },
  },
  AC: {
    name: 'Attack Complexity',
    values: {
      L: def('Low', 'No special access conditions or circumstances; the attack can be repeated reliably.'),
      H: def(
        'High',
        "Success depends on conditions beyond the attacker's control, e.g. winning a race condition or preparing the target environment.",
      ),
    },
  },
  PR: {
    name: 'Privileges Required',
    values: {
      N: def('None', 'The attacker is unauthorized before the attack and needs no access to settings or files.'),
      L: def('Low', "Basic user privileges, typically affecting only the user's own settings and files."),
      H: def('High', "Significant (e.g. administrative) privileges, giving control over the component's resources."),
    },
  },
  UI: {
    name: 'User Interaction',
    values: {
      N: def('None', 'Exploitable without any action from a user.'),
      R: def(
        'Required',
        'A user other than the attacker must take some action first, such as opening a file or installing software.',
      ),
    },
  },
  S: {
    name: 'Scope',
    values: {
      U: def('Unchanged', "The impact stays within the vulnerable component's own security scope."),
      C: def(
        'Changed',
        "The vulnerability can impact resources beyond the component's security scope, e.g. escaping a sandbox or a VM.",
      ),
    },
  },
  C: {
    name: 'Confidentiality',
    values: {
      N: def('None', 'No loss of confidentiality.'),
      L: def(
        'Low',
        'Some restricted information is exposed, but the attacker has no control over what; the loss is limited.',
      ),
      H: def(
        'High',
        'Total loss of confidentiality: all resources are exposed, or the disclosed information is critical (e.g. passwords, keys).',
      ),
    },
  },
  I: {
    name: 'Integrity',
    values: {
      N: def('None', 'No loss of integrity.'),
      L: def('Low', 'Some data can be modified, but the attacker has limited control and the impact is not serious.'),
      H: def('High', 'Total loss of integrity, or the attacker can modify any data with a serious consequence.'),
    },
  },
  A: {
    name: 'Availability',
    values: {
      N: def('None', 'No impact on availability.'),
      L: def('Low', 'Reduced performance or interruptions in resource availability, but the component stays usable.'),
      H: def(
        'High',
        'Total loss of availability: the attacker can fully deny access to the resource, persistently or while the attack lasts.',
      ),
    },
  },
};

// v2.0
const v2: CvssMetricDefinitions = {
  AV: {
    name: 'Access Vector',
    values: {
      L: def('Local', 'Requires physical access or a local (shell) account on the target.'),
      A: def(
        'Adjacent Network',
        'Requires access to the same broadcast or collision domain (local subnet, Bluetooth, 802.11).',
      ),
      N: def('Network', 'Exploitable remotely over the network, including the Internet.'),
    },
  },
  AC: {
    name: 'Access Complexity',
    values: {
      H: def(
        'High',
        'Specialized access conditions exist, e.g. a rare configuration or social engineering of a highly informed victim.',
      ),
      M: def(
        'Medium',
        'Some access conditions apply, e.g. a non-default configuration or a somewhat specialized set of systems.',
      ),
      L: def('Low', 'No specialized access conditions; exploitable at will against default configurations.'),
    },
  },
  Au: {
    name: 'Authentication',
    values: {
      M: def('Multiple', 'The attacker must authenticate two or more times, even with the same credentials.'),
      S: def('Single', 'One authentication is needed, e.g. a user account.'),
      N: def('None', 'No authentication is needed.'),
    },
  },
  C: {
    name: 'Confidentiality',
    values: {
      N: def('None', 'No impact on confidentiality.'),
      P: def(
        'Partial',
        'Considerable information is disclosed, but the attacker has no control over what; the scope of the loss is limited.',
      ),
      C: def('Complete', 'Total information disclosure: all system data is exposed.'),
    },
  },
  I: {
    name: 'Integrity',
    values: {
      N: def('None', 'No impact on integrity.'),
      P: def('Partial', 'Some information can be modified, but the attacker has limited control over what.'),
      C: def('Complete', 'Total loss of integrity: the attacker can modify any information on the target.'),
    },
  },
  A: {
    name: 'Availability',
    values: {
      N: def('None', 'No impact on availability.'),
      P: def('Partial', 'Reduced performance or interruptions in resource availability.'),
      C: def('Complete', 'Total shutdown of the affected resource: the attacker can render it completely unavailable.'),
    },
  },
};

const groupThreat = 'Threat';
const groupRequirements = 'Security Requirements';
const groupModified = 'Modified Base Metrics';
const groupSupplemental = 'Supplemental';

const v4Impact = (name: string, system: string): CvssMetricDefinition => ({
  name,
  values: {
    H: def('High', `Total loss for ${system}, or a loss that is otherwise serious and direct.`),
    L: def('Low', `Some loss for ${system}, but with limited scope or control and no direct serious consequence.`),
    N: def('None', `No loss for ${system}.`),
  },
});

// Subsequent System: impact that stays within the vulnerable system is recorded under the Vulnerable System metrics
const v4SubsequentImpact = (name: string, property: string): CvssMetricDefinition => ({
  name,
  values: {
    H: def(
      'High',
      `Total loss of ${property} of systems reached afterwards, or a loss that is otherwise serious and direct.`,
    ),
    L: def('Low', `Some loss of ${property} of systems reached afterwards, with limited scope or control.`),
    N: def('None', `No loss of ${property} outside the vulnerable system.`),
  },
});

// the modified subsequent system metrics call the lowest value Negligible, not None
const v4ModifiedSubsequentValues = (property: string): Readonly<Record<string, CvssValueDefinition>> => ({
  N: def('Negligible', `No or negligible loss of ${property} outside the vulnerable system.`),
  L: def('Low', `Some loss of ${property} of systems reached afterwards, with limited scope or control.`),
  H: def(
    'High',
    `Total loss of ${property} of systems reached afterwards, or a loss that is otherwise serious and direct.`,
  ),
});

const v4Safety = def('Safety', 'Exploitation may cause human injury (Marginal or worse under IEC 61508).');

const v4Requirement = (name: string, property: string): CvssMetricDefinition => ({
  name,
  group: groupRequirements,
  values: {
    X: def('Not Defined', 'Not enough information; treated as High (the worst case).'),
    H: def('High', `Loss of ${property} would likely have a catastrophic adverse effect on the organization.`),
    M: def('Medium', `Loss of ${property} would likely have a serious adverse effect on the organization.`),
    L: def('Low', `Loss of ${property} would likely have only a limited adverse effect on the organization.`),
  },
});

// a modified metric overrides the base metric it names: the same values, plus Not Defined (the base value is used)
const v4Modified = (name: string, values: Readonly<Record<string, CvssValueDefinition>>): CvssMetricDefinition => ({
  name: `Modified ${name}`,
  group: groupModified,
  values: { X: def('Not Defined', 'The value of the corresponding base metric is used.'), ...values },
});

const v4Base = {
  AV: {
    name: 'Attack Vector',
    values: {
      N: def('Network', 'Exploitable at the protocol level, potentially across the Internet, even across routers.'),
      A: def(
        'Adjacent',
        'The attack is limited to a logically adjacent topology, such as a shared local network or a limited administrative domain.',
      ),
      L: def(
        'Local',
        'The component is not bound to the network stack; the attacker needs local access or must rely on another user to act.',
      ),
      P: def('Physical', 'The attacker needs to physically touch or manipulate the vulnerable system.'),
    },
  },
  AC: {
    name: 'Attack Complexity',
    values: {
      L: def(
        'Low',
        'No measurable evasion of security-enhancing conditions or target-specific circumvention is needed; the attack can be repeated reliably.',
      ),
      H: def(
        'High',
        'The attacker must evade or circumvent security-enhancing conditions (e.g. ASLR, DEP) or obtain target-specific secrets.',
      ),
    },
  },
  AT: {
    name: 'Attack Requirements',
    values: {
      N: def(
        'None',
        'The attack does not depend on special deployment or execution conditions of the vulnerable system.',
      ),
      P: def(
        'Present',
        'Success depends on specific conditions, e.g. winning a race condition or being an on-path attacker.',
      ),
    },
  },
  PR: {
    name: 'Privileges Required',
    values: {
      N: def('None', 'The attacker is unauthenticated before the attack.'),
      L: def('Low', "Basic privileges, limited to the attacker's own or non-sensitive resources."),
      H: def('High', 'Significant (e.g. administrative) control over the vulnerable system.'),
    },
  },
  UI: {
    name: 'User Interaction',
    values: {
      N: def('None', 'Exploitable without any interaction from a human user other than the attacker.'),
      P: def('Passive', 'Limited, involuntary user interaction, e.g. viewing a page with malicious content.'),
      A: def(
        'Active',
        'The user must take deliberate actions or bypass protections, e.g. accepting a warning or importing a crafted file.',
      ),
    },
  },
} satisfies CvssMetricDefinitions;

const vc = v4Impact('Vulnerable System Confidentiality', 'the confidentiality of the vulnerable system');
const vi = v4Impact('Vulnerable System Integrity', 'the integrity of the vulnerable system');
const va = v4Impact('Vulnerable System Availability', 'the availability of the vulnerable system');

// v4.0: base, threat, environmental and supplemental metrics
const v4: CvssMetricDefinitions = {
  ...v4Base,
  VC: vc,
  VI: vi,
  VA: va,
  SC: v4SubsequentImpact('Subsequent System Confidentiality', 'confidentiality'),
  SI: v4SubsequentImpact('Subsequent System Integrity', 'integrity'),
  SA: v4SubsequentImpact('Subsequent System Availability', 'availability'),
  E: {
    name: 'Exploit Maturity',
    group: groupThreat,
    values: {
      X: def('Not Defined', 'No reliable threat intelligence; scored as Attacked (the worst case).'),
      A: def(
        'Attacked',
        'Attacks have been reported, or simplified exploitation tools are publicly or privately available.',
      ),
      P: def('Proof-of-Concept', 'Public proof-of-concept code exists, with no known attacks or exploitation tools.'),
      U: def('Unreported', 'No public proof-of-concept, reported attacks or exploitation tools are known.'),
    },
  },
  CR: v4Requirement('Confidentiality Requirement', 'confidentiality'),
  IR: v4Requirement('Integrity Requirement', 'integrity'),
  AR: v4Requirement('Availability Requirement', 'availability'),
  MAV: v4Modified('Attack Vector', v4Base.AV.values),
  MAC: v4Modified('Attack Complexity', v4Base.AC.values),
  MAT: v4Modified('Attack Requirements', v4Base.AT.values),
  MPR: v4Modified('Privileges Required', v4Base.PR.values),
  MUI: v4Modified('User Interaction', v4Base.UI.values),
  MVC: v4Modified('Vulnerable System Confidentiality', vc.values),
  MVI: v4Modified('Vulnerable System Integrity', vi.values),
  MVA: v4Modified('Vulnerable System Availability', va.values),
  MSC: v4Modified('Subsequent System Confidentiality', v4ModifiedSubsequentValues('confidentiality')),
  MSI: v4Modified('Subsequent System Integrity', {
    ...v4ModifiedSubsequentValues('integrity'),
    S: v4Safety,
  }),
  MSA: v4Modified('Subsequent System Availability', {
    ...v4ModifiedSubsequentValues('availability'),
    S: v4Safety,
  }),
  S: {
    name: 'Safety',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      P: def(
        'Present',
        'The consequences are Marginal, Critical or Catastrophic (IEC 61508): human injury is possible.',
      ),
      N: def('Negligible', 'The consequences are Negligible (IEC 61508).'),
    },
  },
  AU: {
    name: 'Automatable',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      N: def(
        'No',
        'Attackers cannot reliably automate all of reconnaissance, weaponization, delivery and exploitation.',
      ),
      Y: def(
        'Yes',
        'Attackers can reliably automate reconnaissance, weaponization, delivery and exploitation across targets.',
      ),
    },
  },
  R: {
    name: 'Recovery',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      A: def('Automatic', 'The system recovers its services automatically after an attack.'),
      U: def('User', 'A user must intervene manually to recover the services.'),
      I: def('Irrecoverable', 'The services cannot be recovered by the user after an attack.'),
    },
  },
  V: {
    name: 'Value Density',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      D: def('Diffuse', 'The attacker gains few resources per exploitation, e.g. from a single email client.'),
      C: def('Concentrated', 'The attacker gains many resources per exploitation, e.g. from a central email server.'),
    },
  },
  RE: {
    name: 'Vulnerability Response Effort',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      L: def(
        'Low',
        'Trivial effort for the quickest available response, e.g. a configuration workaround or a firewall filter.',
      ),
      M: def('Moderate', 'Some effort with minimal service impact, e.g. a simple remote update.'),
      H: def('High', 'Significant or difficult effort, possibly with extended service impact or physical replacement.'),
    },
  },
  U: {
    name: 'Provider Urgency',
    group: groupSupplemental,
    values: {
      X: def('Not Defined', 'Not evaluated.'),
      Red: def('Red', 'The provider rates this with the highest urgency.'),
      Amber: def('Amber', 'The provider rates this with moderate urgency.'),
      Green: def('Green', 'The provider rates this with reduced urgency.'),
      Clear: def('Clear', 'The provider rates this with no urgency (informational).'),
    },
  },
};
