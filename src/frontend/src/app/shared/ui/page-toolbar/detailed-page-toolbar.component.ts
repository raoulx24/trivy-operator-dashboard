import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, output } from '@angular/core';

import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';

import { PageToolbarComponent } from './page-toolbar.component';
import { PageToolbarAction } from './page-toolbar.types';

// The toolbar of the detailed pages (one table, no filters): the Export to CSV of the table (it opens the export of the
// table, with its file name and its two exports), the actions of the page (extraActions) and the refresh. Put it in an
// <ng-template appToolbar>; the page gives it its table (a template reference).
@Component({
  selector: 'app-detailed-page-toolbar',
  standalone: true,
  imports: [PageToolbarComponent],
  template: `
    <app-page-toolbar
      [actions]="actions()"
      [severityIdsAvailable]="null"
      (actionRequested)="onActionRequested($event)"
      (refresh)="refresh.emit()"
    />
  `,
  // the mouse down comes before the click that asks for the action: the button it was on is where the export popover opens
  host: { class: 'contents', '(mousedown)': 'lastPressed = $event.target' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DetailedPageToolbarComponent {
  private static readonly exportCsvId = 'exportCsv';

  protected lastPressed: EventTarget | null = null;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  table = input.required<TrivyTableComponent<any>>();
  // the actions of the page, after the Export to CSV
  extraActions = input<PageToolbarAction[]>([]);
  extraActionRequested = output<string>();
  refresh = output<void>();

  protected readonly actions = computed<PageToolbarAction[]>(() => [
    {
      id: DetailedPageToolbarComponent.exportCsvId,
      label: 'Export to CSV',
      icon: 'pi pi-file-excel',
      title: 'Export the rows to a CSV file',
    },
    ...this.extraActions(),
  ]);

  // the Export button (a click with the mouse: where it was pressed; with the keyboard: the focused one); else none (collapsed into the Actions menu: the table's own anchor)
  private exportAnchor(): HTMLElement | null {
    const pressed = this.lastPressed instanceof Element ? this.lastPressed : document.activeElement;
    this.lastPressed = null;
    const button = pressed?.closest<HTMLElement>('app-pill-button');
    return button && this.host.contains(button) ? button : null;
  }

  protected onActionRequested(id: string) {
    if (id === DetailedPageToolbarComponent.exportCsvId) {
      this.table().openCsvExportFromHost(this.exportAnchor());
    } else {
      this.extraActionRequested.emit(id);
    }
  }
}
