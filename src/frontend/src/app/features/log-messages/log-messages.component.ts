import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { StoredLogEntry } from '@core/logging/log.models';
import { MemorySink } from '@core/logging/sinks/memory.sink';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PageToolbarAction } from '@shared/ui/page-toolbar/page-toolbar.types';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import {
  MultiHeaderAction,
  TrivyTableColumn,
  TrivyTableExpandRowData,
} from '@shared/ui/trivy-table/trivy-table.types';
import { ReportSearchUtils } from '@shared/utils/report-search.utils';
import { logMessageColumns } from './log-messages.constants';

const clearLogAction = 'Clear Log';

@Component({
  selector: 'app-log-messages',
  standalone: true,
  imports: [PageToolbarComponent, SearchBoxComponent, ToolbarDirective, TrivyTableComponent],
  templateUrl: './log-messages.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LogMessagesComponent {
  private readonly memorySink = inject(MemorySink);

  // newest first; the entries keep their identity, so expanded rows and their details survive new arrivals
  protected readonly entries = computed(() => [...this.memorySink.entries()].reverse());
  // the search of the page (in the header of the table): the level, the source, the code and the message
  protected readonly search = signal<string>('');
  // the entries the search keeps; the entries are filtered, not copied (they keep their identity)
  protected readonly visibleEntries = computed(() => {
    const term = ReportSearchUtils.normalize(this.search());
    const entries = this.entries();
    return term
      ? entries.filter((x) => ReportSearchUtils.textsMatch([x.level, x.source, x.code, x.message], term))
      : entries;
  });
  protected readonly toolbarActions: PageToolbarAction[] = [
    { id: clearLogAction, label: clearLogAction, icon: 'pi pi-trash', title: 'Removes all the log entries' },
  ];
  protected readonly trivyTableColumns: TrivyTableColumn[] = [...logMessageColumns];
  protected readonly rowExpandResponse = signal<TrivyTableExpandRowData<StoredLogEntry> | undefined>(undefined);


  protected onToolbarAction(action: string) {
    if (action === clearLogAction) {
      this.memorySink.clear();
    }
  }

  protected onRowExpandChange(entry: StoredLogEntry) {
    const mono = 'font-mono text-xs whitespace-pre-wrap';
    const rows: { label: string; value: string; class?: string }[] = [];

    if (entry.suppressed) {
      rows.push({ label: 'Repeated', value: `${entry.suppressed} identical entries dropped before this one` });
    }
    if (entry.error) {
      rows.push({ label: 'Error', value: `${entry.error.name}: ${entry.error.message}` });
      if (entry.error.status !== undefined) {
        rows.push({ label: 'HTTP status', value: String(entry.error.status) });
      }
      if (entry.error.stack) {
        rows.push({ label: 'Stack', value: entry.error.stack, class: mono });
      }
    }
    if (entry.data !== undefined) {
      rows.push({ label: 'Data', value: this.stringify(entry.data), class: mono });
    }
    if (rows.length === 0) {
      rows.push({ label: 'Details', value: 'No additional details.' });
    }

    this.rowExpandResponse.set({
      rowKey: entry,
      colStyles: [
        { width: '110px', 'min-width': '110px', 'vertical-align': 'top' },
        { 'vertical-align': 'top' },
      ],
      details: rows.map((row) => [
        { label: row.label },
        { label: row.value, class: row.class ?? 'whitespace-normal' },
      ]),
    });
  }

  private stringify(data: unknown): string {
    try {
      return JSON.stringify(data, null, 2) ?? String(data);
    } catch {
      return String(data); // e.g. circular references
    }
  }
}
