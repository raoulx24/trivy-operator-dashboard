import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  input,
  OnDestroy,
  signal,
} from '@angular/core';
import { ScrollerComponent } from '@shared/ui/scroller/scroller.component';

// how much of the first row not seen shows under the seen ones
const peekFraction = 0.4;

// a list of rows (the projected elements, one per row) of which the first visibleRows are seen and the others scrolled
// to, in an app-scroller (vertical: no scrollbar, up / down buttons): the box is as tall as those rows, measured (the
// rows can have any height, also one that changes with the width), or as all the rows when they are fewer. The rows
// take the whole width (the tod-row-scroller global class)
@Component({
  selector: 'app-row-scroller',
  standalone: true,
  imports: [ScrollerComponent],
  template: `
    <div class="relative" [style.height.px]="height()">
      <app-scroller class="block absolute inset-0" direction="vertical">
        <ng-content />
      </app-scroller>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block min-w-0 tod-row-scroller' },
})
export class RowScrollerComponent implements AfterViewInit, OnDestroy {
  readonly visibleRows = input<number>(3);

  protected readonly height = signal(0);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private resizeObserver?: ResizeObserver;
  private mutationObserver?: MutationObserver;

  ngAfterViewInit() {
    // the element of app-scroller the rows are projected in
    const container = this.host.nativeElement.querySelector<HTMLElement>('.tod-scrollbar-hide');
    if (!container) {
      return;
    }

    this.resizeObserver = new ResizeObserver(() => this.measure(container));
    const observeRows = () => {
      this.resizeObserver?.disconnect();
      this.resizeObserver?.observe(container);
      Array.from(container.children).forEach((x) => this.resizeObserver?.observe(x));
      this.measure(container);
    };
    this.mutationObserver = new MutationObserver(observeRows);
    this.mutationObserver.observe(container, { childList: true });
    observeRows();
  }

  ngOnDestroy() {
    this.resizeObserver?.disconnect();
    this.mutationObserver?.disconnect();
  }

  // from the top of the first row to the bottom of the last one seen (the gaps between them included); with more rows,
  // also the top part of the next one, so that the list is seen to go on
  private measure(container: HTMLElement) {
    const rows = Array.from(container.children).filter((x): x is HTMLElement => x instanceof HTMLElement);
    if (rows.length === 0) {
      this.height.set(0);
      return;
    }
    const first = rows[0];
    const visible = Math.min(rows.length, Math.max(1, this.visibleRows()));
    const next = rows[visible];
    const bottom = next
      ? next.offsetTop + next.offsetHeight * peekFraction
      : rows[visible - 1].offsetTop + rows[visible - 1].offsetHeight;
    this.height.set(Math.ceil(bottom - first.offsetTop));
  }
}
