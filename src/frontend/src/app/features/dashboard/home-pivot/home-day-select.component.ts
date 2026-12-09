import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectModule } from '@openng/optimus-ui/select';

import { eolRelative, parseEolDay } from '@shared/ui/eol-runway/eol-runway.state';

import { HomePivotOptionComponent } from './home-pivot-option.component';
import { PivotOption } from './home-pivot.types';

// the options of a day select: the days given (UTC "yyyy-MM-dd", only the days that have something), the newest first, each
// with how long ago it was ("today", "3 days ago")
export function dayOptionsOf(days: Iterable<string>, today: string): PivotOption[] {
  const todayMs = parseEolDay(today);

  return [...new Set(days)]
    .sort()
    .reverse()
    .map((day) => {
      const ms = parseEolDay(day);

      return {
        value: day,
        label: day,
        note: ms === undefined || todayMs === undefined ? '' : eolRelative(ms, todayMs),
        isKnownExploited: false,
      };
    });
}

// the "Filter by date" select of the home widgets (history drift, new vulnerabilities, new fixes, known exploited): the
// options are the days to offer (see dayOptionsOf), the model the selected day (null: none)
@Component({
  selector: 'app-home-day-select',
  standalone: true,
  imports: [FormsModule, SelectModule, HomePivotOptionComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },
  template: `
    <p-select
      class="tod-home-filter-select w-56"
      [filter]="true"
      [showClear]="true"
      [options]="options()"
      [ngModel]="day()"
      (onChange)="day.set($event.value ?? null)"
      size="small"
      placeholder="Filter by date"
      optionLabel="label"
      optionValue="value"
      appendTo="body"
      panelStyleClass="tod-home-filter-panel"
    >
      <ng-template #item let-option><app-home-pivot-option [option]="option" /></ng-template>
      <ng-template #selectedItem let-option><app-home-pivot-option [option]="option" /></ng-template>
    </p-select>
  `,
})
export class HomeDaySelectComponent {
  options = input.required<PivotOption[]>();
  day = model<string | null>(null);
}
