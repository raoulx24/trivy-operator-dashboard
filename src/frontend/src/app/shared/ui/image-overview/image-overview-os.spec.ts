import { describe, expect, it } from 'vitest';

import { ImageOsDto } from '@api/models/image-os-dto';
import { imageOsTag } from './image-overview-os';

const TODAY = Date.parse('2026-06-30T00:00:00Z');
const os = (isTrivyEosl: boolean | null, eolFrom?: string, eoasFrom?: string): ImageOsDto => ({
  family: 'debian',
  name: '12.5',
  isTrivyEosl,
  eol: { eolFrom, eoasFrom } as ImageOsDto['eol'],
});
const PAST = '2026-06-20';
const SOON = '2026-07-10';
const FAR = '2028-06-30';

describe('imageOsTag', () => {
  it.each([
    // Trivy says it is over
    ['both say it is over', os(true, PAST), 'EOSL · expired 2026-06-20 (10 days ago)', 'eol', false],
    ['only Trivy knows', os(true), 'EOSL · no end of life data', 'eol', false],
    ['only Trivy says so', os(true, FAR), 'EOSL · end of life data: supported to 2028-06-30', 'eol', true],
    // Trivy says it is not, or nothing
    ['Trivy denies it', os(false, PAST), 'EOL · expired 2026-06-20 (10 days ago) · Trivy: not EOSL', 'eol', true],
    ['Trivy does not know', os(null, PAST), 'EOL · expired 2026-06-20 (10 days ago) · Trivy: unknown', 'eol', false],
    ['it ends soon', os(false, SOON), 'Risky · ends 2026-07-10 (in 10 days)', 'risky', false],
    ['it has security fixes only', os(false, FAR, PAST), 'EOAS · security fixes only, ends 2028-06-30', 'eoas', false],
    ['it is supported', os(false, `${FAR}T00:00:00Z`), 'Supported to 2028-06-30', 'supported', false],
  ])('when %s', (_, dto, label, state, isDisagreement) => {
    expect(imageOsTag(dto, TODAY)).toMatchObject({
      label,
      color: `var(--tod-eol-state-${state})`,
      isDisagreement,
    });
  });

  it('is none when no source says anything', () => {
    expect(imageOsTag(null, TODAY)).toBeNull();
    expect(imageOsTag(os(null), TODAY)).toBeNull();
    expect(imageOsTag(os(false, 'not a date'), TODAY)).toBeNull();
  });

  it('tells in its tip what each source says', () => {
    expect(imageOsTag(os(true), TODAY)?.tip).toBe('debian 12.5. Trivy: EOSL. End of life data: none.');
    expect(imageOsTag({ ...os(false, SOON), family: null, name: null }, TODAY)?.tip).toBe(
      'Trivy: not EOSL. End of life data: ends 2026-07-10 (in 10 days).',
    );
  });
});
