import { ImageOsDto } from '@api/models/image-os-dto';
import { EOL_STATE_COLORS, eolRelative, eolStateOf, parseEolDay } from '@shared/ui/eol-runway/eol-runway.state';
import { EolRunwayState } from '@shared/ui/eol-runway/eol-runway.types';
import { ImageOverviewTag } from './image-overview.types';

// the OS tag of the image box: Trivy's end of service life flag and the end of life data (endoflife.date) side by side.
// They may disagree (a bug may be in Trivy, in endoflife.date or in the app): the disagreement is shown, the user judges.
// - Trivy EOSL: "EOSL" with the end of life date; when the end of life data says otherwise, its state, marked
// - Trivy not EOSL / unknown: the state of the end of life data (EOL, Risky, EOAS, Supported to ...); an EOL that Trivy
//   does not flag is marked (unknown is not a disagreement: Trivy did not say)
// null: nothing to show (neither source says anything)
export function imageOsTag(os: ImageOsDto | null | undefined, today: number): ImageOverviewTag | null {
  if (!os) return null;

  const eolFrom = os.eol?.eolFrom ?? null;
  const eolMs = parseEolDay(eolFrom);
  const state: EolRunwayState | null =
    eolMs === undefined ? null : eolStateOf(eolMs, parseEolDay(os.eol?.eoasFrom), today);
  const dates = state && eolFrom && eolMs !== undefined ? eolDates(state, eolFrom, eolMs, today) : null;
  const trivy = os.isTrivyEosl === true ? 'EOSL' : os.isTrivyEosl === false ? 'not EOSL' : 'unknown';
  const tip = `${osName(os)}Trivy: ${trivy}. End of life data: ${dates ?? 'none'}.`;

  if (os.isTrivyEosl === true) {
    if (!state || !dates) {
      return { label: 'EOSL · no end of life data', color: EOL_STATE_COLORS.eol, isDisagreement: false, tip };
    }

    return state === 'eol'
      ? { label: `EOSL · ${dates}`, color: EOL_STATE_COLORS.eol, isDisagreement: false, tip }
      : { label: `EOSL · end of life data: ${dates}`, color: EOL_STATE_COLORS.eol, isDisagreement: true, tip };
  }

  if (!state || !dates) return null;

  switch (state) {
    case 'eol':
      return {
        label: `EOL · ${dates} · Trivy: ${trivy}`,
        color: EOL_STATE_COLORS.eol,
        isDisagreement: os.isTrivyEosl === false,
        tip,
      };
    case 'risky':
      return { label: `Risky · ${dates}`, color: EOL_STATE_COLORS.risky, isDisagreement: false, tip };
    case 'eoas':
      return { label: `EOAS · ${dates}`, color: EOL_STATE_COLORS.eoas, isDisagreement: false, tip };
    case 'supported':
      return {
        label: dates.charAt(0).toUpperCase() + dates.slice(1),
        color: EOL_STATE_COLORS.supported,
        isDisagreement: false,
        tip,
      };
  }
}

// the end of life of the state, in words: "expired 2026-06-30 (5 months ago)", "ends 2026-12-20 (in 15 days)", ...
function eolDates(state: EolRunwayState, eolFrom: string, eolMs: number, today: number): string {
  const day = eolFrom.slice(0, 10);
  const relative = eolRelative(eolMs, today);

  switch (state) {
    case 'eol':
      return `expired ${day} (${relative})`;
    case 'risky':
      return `ends ${day} (${relative})`;
    case 'eoas':
      return `security fixes only, ends ${day}`;
    case 'supported':
      return `supported to ${day}`;
  }
}

function osName(os: ImageOsDto): string {
  const name = [os.family, os.name].filter(Boolean).join(' ');
  return name ? `${name}. ` : '';
}
