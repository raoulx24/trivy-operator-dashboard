import { Pipe, PipeTransform } from '@angular/core';

// A parsed cron field: any value ('*'), a step over the whole range ('*/n') or an explicit sorted list of values
// (from lists, ranges, ranges with a step, names).
type CronField = { kind: 'any' } | { kind: 'step'; step: number } | { kind: 'values'; values: number[] };

const DAYS_OF_WEEK = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const MONTHS_OF_YEAR = [
  'January',
  'February',
  'March',
  'April',
  'May',
  'June',
  'July',
  'August',
  'September',
  'October',
  'November',
  'December',
];
const DAY_ALIASES = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];
const MONTH_ALIASES = ['jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'];

const MACROS: Record<string, string> = {
  '@yearly': '0 0 1 1 *',
  '@annually': '0 0 1 1 *',
  '@monthly': '0 0 1 * *',
  '@weekly': '0 0 * * 0',
  '@daily': '0 0 * * *',
  '@midnight': '0 0 * * *',
  '@hourly': '0 * * * *',
};

const UNKNOWN = 'Unknown format';
const MAX_CLOCK_TIMES = 6;

// Describes a standard 5 fields cron expression (minute hour day-of-month month day-of-week) in plain English,
// e.g. '0 0 * * *' -> 'every day at 00:00', '*/15 * * * *' -> 'every 15 minutes',
// '30 8 * * 1-5' -> 'on Monday to Friday at 08:30'.
@Pipe({
  name: 'cron',
  standalone: true,
})
export class CronPipe implements PipeTransform {
  transform(data: string | undefined): string {
    if (!data) {
      return '';
    }
    return this.describe(data.trim());
  }

  private describe(cron: string): string {
    const expression = MACROS[cron.toLowerCase()] ?? cron;
    const parts = expression.split(/\s+/);
    if (parts.length !== 5) {
      return UNKNOWN;
    }

    const minute = this.parseField(parts[0], 0, 59);
    const hour = this.parseField(parts[1], 0, 23);
    const dayOfMonth = this.parseField(parts[2], 1, 31);
    const month = this.parseField(parts[3], 1, 12, MONTH_ALIASES, 1);
    const dayOfWeek = this.parseField(parts[4], 0, 7, DAY_ALIASES, 0);
    if (!minute || !hour || !dayOfMonth || !month || !dayOfWeek) {
      return UNKNOWN;
    }

    const time = this.describeTime(minute, hour);
    const day = this.describeDay(dayOfMonth, this.normalizeDayOfWeek(dayOfWeek));
    const months = this.describeMonth(month);

    let result: string;
    if (time.isClock) {
      result = `${day} ${time.text}`;
    } else {
      result = day === 'every day' ? time.text : `${time.text}, ${day}`;
    }
    return months ? `${result}, ${months}` : result;
  }

  private describeTime(minute: CronField, hour: CronField): { text: string; isClock: boolean } {
    if (hour.kind === 'any') {
      if (minute.kind === 'any') {
        return { text: 'every minute', isClock: false };
      }
      if (minute.kind === 'step') {
        return { text: this.everyN(minute.step, 'minute'), isClock: false };
      }
      if (this.isOnlyZero(minute)) {
        return { text: 'every hour', isClock: false };
      }
      return { text: `every hour at ${this.minutesText(minute.values)}`, isClock: false };
    }

    if (hour.kind === 'step') {
      const hours = this.everyN(hour.step, 'hour');
      if (minute.kind === 'any') {
        return { text: `every minute, ${hours}`, isClock: false };
      }
      if (minute.kind === 'step') {
        return { text: `${this.everyN(minute.step, 'minute')}, ${hours}`, isClock: false };
      }
      if (this.isOnlyZero(minute)) {
        return { text: hours, isClock: false };
      }
      return { text: `${hours} at ${this.minutesText(minute.values)}`, isClock: false };
    }

    const hoursText = `during ${hour.values.length === 1 ? 'hour' : 'hours'} ${this.runs(hour.values, String)}`;
    if (minute.kind === 'values') {
      if (hour.values.length * minute.values.length <= MAX_CLOCK_TIMES) {
        const times = hour.values.flatMap((h) => minute.values.map((m) => `${this.pad(h)}:${this.pad(m)}`));
        return { text: `at ${times.join(', ')}`, isClock: true };
      }
      return { text: `at ${this.minutesText(minute.values)}, ${hoursText}`, isClock: false };
    }
    if (minute.kind === 'step') {
      return { text: `${this.everyN(minute.step, 'minute')}, ${hoursText}`, isClock: false };
    }
    return { text: `every minute, ${hoursText}`, isClock: false };
  }

  // In cron, when both day-of-month and day-of-week are restricted, either one matching runs the job.
  private describeDay(dayOfMonth: CronField, dayOfWeek: CronField): string {
    const domAny = dayOfMonth.kind === 'any';
    const dowAny = dayOfWeek.kind === 'any';
    if (domAny && dowAny) {
      return 'every day';
    }

    const dom = domAny ? '' : this.describeDayOfMonth(dayOfMonth);
    const dow = dowAny ? '' : this.describeDayOfWeek(dayOfWeek);
    return dom && dow ? `${dom} or ${dow}` : dom || dow;
  }

  private describeDayOfMonth(field: CronField): string {
    if (field.kind === 'step') {
      return this.everyN(field.step, 'day');
    }
    if (field.kind === 'values') {
      return `on ${field.values.length === 1 ? 'day' : 'days'} ${this.runs(field.values, String)} of the month`;
    }
    return '';
  }

  private describeDayOfWeek(field: CronField): string {
    if (field.kind === 'step') {
      return `every ${field.step} days of the week`;
    }
    if (field.kind === 'values') {
      return `on ${this.runs(field.values, (d) => DAYS_OF_WEEK[d])}`;
    }
    return '';
  }

  private describeMonth(field: CronField): string {
    if (field.kind === 'step') {
      return this.everyN(field.step, 'month');
    }
    if (field.kind === 'values') {
      return `in ${this.runs(field.values, (m) => MONTHS_OF_YEAR[m - 1])}`;
    }
    return '';
  }

  private everyN(step: number, unit: string): string {
    return step === 1 ? `every ${unit}` : `every ${step} ${unit}s`;
  }

  private minutesText(values: number[]): string {
    return `${values.length === 1 ? 'minute' : 'minutes'} ${this.runs(values, String)}`;
  }

  private isOnlyZero(field: CronField): boolean {
    return field.kind === 'values' && field.values.length === 1 && field.values[0] === 0;
  }

  private pad(value: number): string {
    return value.toString().padStart(2, '0');
  }

  // Day of week: 7 is Sunday too; a full set of values is the same as '*'.
  private normalizeDayOfWeek(field: CronField): CronField {
    if (field.kind === 'step' && field.step >= 7) {
      return { kind: 'values', values: [0] };
    }
    if (field.kind !== 'values') {
      return field;
    }
    const values = [...new Set(field.values.map((v) => v % 7))].sort((a, b) => a - b);
    return values.length === 7 ? { kind: 'any' } : { kind: 'values', values };
  }

  // Groups consecutive values: 1,2,3,4,5 -> 'Monday to Friday'; 1,15 -> 'Monday and 15'. Runs shorter than 3 are listed.
  private runs(values: number[], name: (value: number) => string): string {
    const items: string[] = [];
    let i = 0;
    while (i < values.length) {
      let j = i;
      while (j + 1 < values.length && values[j + 1] === values[j] + 1) {
        j++;
      }
      if (j - i >= 2) {
        items.push(`${name(values[i])} to ${name(values[j])}`);
      } else {
        for (let k = i; k <= j; k++) {
          items.push(name(values[k]));
        }
      }
      i = j + 1;
    }
    if (items.length === 1) {
      return items[0];
    }
    return `${items.slice(0, -1).join(', ')} and ${items[items.length - 1]}`;
  }

  // Returns null when the field is not understood.
  private parseField(text: string, min: number, max: number, aliases?: string[], aliasOffset = 0): CronField | null {
    if (text === '*' || text === '?') {
      return { kind: 'any' };
    }
    const full = /^\*\/(\d+)$/.exec(text);
    if (full) {
      const step = parseInt(full[1], 10);
      if (step < 1) {
        return null;
      }
      if (step === 1) {
        return { kind: 'any' };
      }
      // a step past the end of the range: only its first value is left ('*/90' minutes is minute 0)
      return min + step > max ? { kind: 'values', values: [min] } : { kind: 'step', step };
    }

    const values = new Set<number>();
    for (const part of text.split(',')) {
      const match = /^([^/-]+)(?:-([^/-]+))?(?:\/(\d+))?$/.exec(part);
      if (!match) {
        return null;
      }
      const start = this.parseValue(match[1], aliases, aliasOffset);
      const end = match[2] !== undefined ? this.parseValue(match[2], aliases, aliasOffset) : null;
      const step = match[3] !== undefined ? parseInt(match[3], 10) : 1;
      if (start === null || (match[2] !== undefined && end === null) || step < 1) {
        return null;
      }
      // 'a/n' means from a to the end of the range.
      const last = end ?? (match[3] !== undefined ? max : start);
      if (start < min || last > max || start > last) {
        return null;
      }
      for (let v = start; v <= last; v += step) {
        values.add(v);
      }
    }
    return { kind: 'values', values: [...values].sort((a, b) => a - b) };
  }

  private parseValue(text: string, aliases: string[] | undefined, aliasOffset: number): number | null {
    if (/^\d+$/.test(text)) {
      return parseInt(text, 10);
    }
    const index = aliases ? aliases.indexOf(text.toLowerCase()) : -1;
    return index >= 0 ? index + aliasOffset : null;
  }
}
