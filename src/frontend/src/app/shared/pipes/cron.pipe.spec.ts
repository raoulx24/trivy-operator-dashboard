import { describe, expect, it } from 'vitest';

import { CronPipe } from './cron.pipe';

describe('CronPipe', () => {
  const pipe = new CronPipe();

  it.each([
    // the time
    ['* * * * *', 'every minute'],
    ['*/15 * * * *', 'every 15 minutes'],
    ['*/1 * * * *', 'every minute'],
    ['0 * * * *', 'every hour'],
    ['5,35 * * * *', 'every hour at minutes 5 and 35'],
    ['0 */6 * * *', 'every 6 hours'],
    ['30 */6 * * *', 'every 6 hours at minute 30'],
    ['*/10 */2 * * *', 'every 10 minutes, every 2 hours'],
    ['* 9 * * *', 'every minute, during hour 9'],
    ['*/5 9-17 * * *', 'every 5 minutes, during hours 9 to 17'],
    ['0 0 * * *', 'every day at 00:00'],
    ['0,30 8,20 * * *', 'every day at 08:00, 08:30, 20:00, 20:30'],
    ['0 8-13 * * *', 'every day at 08:00, 09:00, 10:00, 11:00, 12:00, 13:00'],
    // more than 6 moments are not listed one by one
    ['0 8-14 * * *', 'at minute 0, during hours 8 to 14'],
    ['20/20 3 * * *', 'every day at 03:20, 03:40'],
    // the days
    ['30 8 * * 1-5', 'on Monday to Friday at 08:30'],
    ['30 8 * * MON,wed', 'on Monday and Wednesday at 08:30'],
    ['0 0 1,15 * *', 'on days 1 and 15 of the month at 00:00'],
    ['0 0 */2 * *', 'every 2 days at 00:00'],
    ['*/5 * * * 6', 'every 5 minutes, on Saturday'],
    // a step past the end of the range leaves only its first value
    ['*/90 * * * *', 'every hour'],
    ['*/59 * * * *', 'every 59 minutes'],
    ['0 */24 * * *', 'every day at 00:00'],
    ['0 0 */31 * *', 'on day 1 of the month at 00:00'],
    ['0 0 * * */7', 'on Sunday at 00:00'],
    ['0 0 * * */2', 'every 2 days of the week at 00:00'],
    // a step of 1 is any value
    ['* */1 * * *', 'every minute'],
    ['0 0 */1 */1 */1', 'every day at 00:00'],
    ['0 0 */1 * 1', 'on Monday at 00:00'],
    // both restricted: either of them runs the job
    ['0 0 13 * 5', 'on day 13 of the month or on Friday at 00:00'],
    // the months
    ['0 0 1 jan,JUL *', 'on day 1 of the month at 00:00, in January and July'],
    ['0 0 * */3 *', 'every day at 00:00, every 3 months'],
  ])('describes %s', (cron, text) => {
    expect(pipe.transform(cron)).toBe(text);
  });

  it('reads 7 as Sunday, and all the days of the week as every day', () => {
    expect(pipe.transform('0 0 * * 7')).toBe('on Sunday at 00:00');
    expect(pipe.transform('0 0 * * 0,7')).toBe('on Sunday at 00:00');
    expect(pipe.transform('0 0 * * 5-7')).toBe('on Sunday, Friday and Saturday at 00:00');
    expect(pipe.transform('0 0 * * 1-7')).toBe('every day at 00:00');
    expect(pipe.transform('0 0 ? * ?')).toBe('every day at 00:00');
  });

  it.each([
    ['@hourly', 'every hour'],
    ['@daily', 'every day at 00:00'],
    ['@Midnight', 'every day at 00:00'],
    ['@weekly', 'on Sunday at 00:00'],
    ['@monthly', 'on day 1 of the month at 00:00'],
    ['@yearly', 'on day 1 of the month at 00:00, in January'],
    ['@annually', 'on day 1 of the month at 00:00, in January'],
  ])('describes the macro %s', (cron, text) => {
    expect(pipe.transform(cron)).toBe(text);
  });

  it('does not mind the spaces, and has nothing to say without an expression', () => {
    expect(pipe.transform('  0   0 * *  * ')).toBe('every day at 00:00');
    expect(pipe.transform('')).toBe('');
    expect(pipe.transform(undefined)).toBe('');
  });

  it.each([
    '0 0 * *',
    '0 0 0 * * *',
    '60 * * * *',
    '0 24 * * *',
    '0 0 0 * *',
    '0 0 32 * *',
    '0 0 * 13 *',
    '0 0 * * 8',
    '0 0 * * someday',
    '*/0 * * * *',
    '0-30/0 * * * *',
    '30-10 * * * *',
    '1,,2 * * * *',
    '@reboot',
  ])('does not guess: %s', (cron) => {
    expect(pipe.transform(cron)).toBe('Unknown format');
  });
});
