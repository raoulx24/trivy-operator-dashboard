import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, signal } from '@angular/core';

import { PopoverDirective } from '../popover/popover.directive';
import { PopoverService } from '../popover/popover.service';
import { RadarChartComponent } from '../radar-chart/radar-chart.component';
import { CvssExplanation } from './cvss-explanation.service';

// the columns of the metric rows (name | value | (?)), sized by the longest name and the longest value over ALL the
// vectors shown together, so the (?) sit at the same x in every one of them; ch is approximate for proportional text,
// hence the +1
export function cvssMetricColumns(explanations: readonly CvssExplanation[]): string {
  const metrics = explanations.flatMap((x) => x.metrics);
  const nameCh = Math.max(0, ...metrics.map((m) => m.name.length + m.abbreviation.length + 3)) + 1;
  const valueCh = Math.max(0, ...metrics.map((m) => m.valueName.length)) + 1;

  return `minmax(0, ${nameCh}ch) minmax(0, ${valueCh}ch) 1rem`;
}

// one CVSS vector, explained: the radar of its base metrics (wide: on the left, narrow: above) and every metric of the
// vector, with the value it has; what a value means is in the popover of its vertex and of its (?)
// the host gives the explanation (CvssExplanationService) and, when it shows several vectors, the metric columns of
// all of them (cvssMetricColumns), so they line up
@Component({
  selector: 'app-cvss-vector-details',
  standalone: true,
  imports: [PopoverDirective, RadarChartComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './cvss-vector-details.component.html',
})
export class CvssVectorDetailsComponent {
  readonly explanation = input.required<CvssExplanation>();
  // undefined: sized by this vector alone
  readonly metricColumns = input<string | undefined>();

  private readonly popover = inject(PopoverService);

  protected readonly hasRadar = computed(() => this.explanation().radar.length >= 3);
  protected readonly columns = computed(() => this.metricColumns() ?? cvssMetricColumns([this.explanation()]));

  // the radar vertex under the mouse
  protected readonly hoveredIndex = signal<number | undefined>(undefined);

  constructor() {
    // a popover of the content must not stay behind
    inject(DestroyRef).onDestroy(() => {
      this.popover.dismissPinned();
      this.popover.hide();
    });
  }

  // the table row of the hovered vertex
  protected isHoveredMetric(abbreviation: string): boolean {
    const index = this.hoveredIndex();

    return index !== undefined && this.explanation().radar[index]?.abbreviation === abbreviation;
  }
}
