import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import { SkeletonModule } from '@openng/optimus-ui/skeleton';

// a public record (app-cve-record, app-advisory-record) while it is asked, and before (the placeholder of its @defer): the
// layout of the real one, so little moves when it comes. The min height is for the section above it, which has to be able
// to scroll to the top
@Component({
  selector: 'app-public-record-skeleton',
  standalone: true,
  imports: [SkeletonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block min-h-[70vh] text-sm', 'aria-busy': 'true' },
  template: `
    <div class="flex flex-col gap-6">
      <!-- published, modified, fetched -->
      <p-skeleton height="0.75rem" width="22rem" />

      <div class="grid grid-cols-1 gap-6 xl:grid-cols-2">
        <section class="tod-left-accent-border min-w-0 xl:order-2">
          <div class="flex flex-col xl:pl-4">
            <h3 class="tod-text-muted-color text-sm mb-1">Description</h3>
            <div class="flex flex-col gap-2">
              @for (width of descriptionLines; track $index) {
                <p-skeleton [width]="width" height="0.875rem" />
              }
            </div>
          </div>
        </section>

        <div class="flex min-w-0 flex-col gap-6">
          <section class="tod-left-accent-border">
            <h3 class="tod-text-muted-color text-sm mb-1">{{ severityTitle() }}</h3>
            <div class="flex flex-col gap-3">
              <div class="flex items-center gap-3">
                <p-skeleton height="1rem" width="2.5rem" />
                <p-skeleton borderRadius="9999px" height="1.5rem" width="6rem" />
                <p-skeleton class="flex-1" height="0.875rem" />
              </div>
              <!-- the radar and the metrics of a score, which starts expanded -->
              <div class="flex items-center gap-6">
                <p-skeleton shape="circle" size="10rem" />
                <div class="flex flex-1 flex-col gap-2">
                  @for (line of metricLines; track line) {
                    <p-skeleton height="0.875rem" width="70%" />
                  }
                </div>
              </div>
            </div>
          </section>

          <section class="tod-left-accent-border">
            <h3 class="tod-text-muted-color text-sm mb-1">Weaknesses</h3>
            <p-skeleton borderRadius="9999px" height="1.5rem" width="5rem" />
          </section>

          <section class="tod-left-accent-border">
            <h3 class="tod-text-muted-color text-sm mb-1">References</h3>
            <div class="flex flex-col gap-3">
              @for (line of referenceLines; track line) {
                <p-skeleton height="1.5rem" />
              }
            </div>
          </section>
        </div>
      </div>
    </div>
  `,
})
export class PublicRecordSkeletonComponent {
  // the title of the scores, as in the record: CVSS (CVE) or Severity (advisory)
  readonly severityTitle = input.required<string>();

  protected readonly descriptionLines = ['100%', '95%', '100%', '90%', '97%', '60%'];
  protected readonly metricLines = [0, 1, 2, 3, 4, 5];
  protected readonly referenceLines = [0, 1, 2, 3];
}
