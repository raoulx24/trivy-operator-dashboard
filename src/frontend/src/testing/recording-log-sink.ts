import { Injectable } from '@angular/core';

import { LogSink } from '@core/logging/log-sink';
import { LogEntry } from '@core/logging/log.models';

// keeps what the app logs, for the specs: { provide: LOG_SINKS, useClass: RecordingLogSink, multi: true }.
// The LogService drops the repeats of a warning or an error within 5 s: they are not here either
@Injectable()
export class RecordingLogSink implements LogSink {
  readonly entries: LogEntry[] = [];

  write(entry: LogEntry): void {
    this.entries.push(entry);
  }
}
