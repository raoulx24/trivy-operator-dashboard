import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ImageUpdatesService } from '@api/services/image-updates.service';
import { ButtonModule } from '@openng/optimus-ui/button';
import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { SpanTimelineComponent } from '@shared/ui/span-timeline/span-timeline.component';
import { SpanTimelineRow, SpanTimelineTick } from '@shared/ui/span-timeline/span-timeline.types';
import { TagBuildsTableComponent } from '@shared/ui/tag-builds-table/tag-builds-table.component';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import {
  ageInDays,
  DAY_MS,
  shortDigest,
  TAG_BUILDS_LEGEND,
  tagBuildAgeText,
  tagBuildMarkers,
  tagBuildSegments,
  tagBuildTipLines,
} from '@shared/utils/tag-builds.utils';

// the image of a row of the image updates page: its tag and the digest it runs
export interface ImageTagHistorySubject {
  registry: string;
  repository: string;
  tag: string;
  digest: string;
}

// the history of the tag of the selected image (GET api/image-updates/tag-builds): what the tag pointed to over the
// digest lifetimes range, as one runway row (the same drawing as the Rebuilds widget), and its builds (the build of the
// selected image marked); the states of the tag as pills (floating, ahead, mixed, rescan pending)
@Component({
  selector: 'app-image-tag-history',
  standalone: true,
  imports: [
    ButtonModule,
    ChartTipDirective,
    PopoverDirective,
    SpanTimelineComponent,
    TagBuildsTableComponent,
    TrivyBoxComponent,
  ],
  templateUrl: './image-tag-history.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block min-h-0' },
})
export class ImageTagHistoryComponent {
  private readonly api = inject(ImageUpdatesService);

  subject = input.required<ImageTagHistorySubject>();
  // the close button: the page clears its selection
  readonly closed = output<void>();

  // reloaded only when the tag changes (another digest of the same tag keeps the answer)
  private readonly tagKey = computed(
    () => {
      const x = this.subject();
      return { registry: x.registry, repository: x.repository, tag: x.tag };
    },
    { equal: (a, b) => a.registry === b.registry && a.repository === b.repository && a.tag === b.tag },
  );

  private readonly data = rxResource({
    params: this.tagKey,
    stream: ({ params }) => this.api.getImageTagBuilds(params),
  });

  protected readonly dto = computed(() => this.data.value());
  protected readonly isLoading = computed(() => this.data.isLoading() && !this.data.value());
  protected readonly errorText = computed(() => {
    const error = this.data.error();
    return error ? ((error as Error)?.message ?? 'request failed') : null;
  });

  protected readonly label = computed(() => `${this.subject().repository}:${this.subject().tag}`);
  protected readonly rebuilds = computed(() => {
    const d = this.dto();
    return d ? d.builds.filter((b) => b.isDrift && b.firstSeenAt.substring(0, 10) >= d.from).length : 0;
  });

  private readonly nowMs = Date.now();

  protected readonly runwayMax = computed(() => {
    const from = this.dto()?.from;
    return from ? Math.max(1, Math.ceil((this.nowMs - Date.parse(from)) / DAY_MS)) : 1;
  });

  protected readonly runwayTicks = computed<SpanTimelineTick[]>(() => [
    { value: 7 },
    { value: 30 },
    { value: this.runwayMax(), label: 'range start' },
  ]);

  protected readonly runwayRows = computed<SpanTimelineRow[]>(() => {
    const builds = this.dto()?.builds ?? [];
    if (builds.length === 0) {
      return [];
    }
    return [
      {
        id: 'tag',
        label: this.subject().tag,
        start: Math.max(0, ...builds.map((b) => ageInDays(b.firstSeenAt, this.nowMs))),
        end: 0,
        valueLabel: `${this.rebuilds()}`,
        details: [
          `${this.rebuilds()} ${this.rebuilds() === 1 ? 'rebuild' : 'rebuilds'} since ${this.dto()?.from}`,
          ...tagBuildTipLines(builds),
        ],
        segments: tagBuildSegments(builds, this.nowMs),
        markers: tagBuildMarkers(builds, this.nowMs),
      },
    ];
  });

  protected readonly legend = TAG_BUILDS_LEGEND;
  protected readonly runwayAgeText = tagBuildAgeText;
  protected readonly shortDigest = shortDigest;
}
