import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TagBuildDto } from '@api/models/tag-build-dto';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { hoursText, registryLeadHours, shortDigest } from '@shared/utils/tag-builds.utils';

// the builds of a tag, newest first: the digest (running, rescan pending, the image of the caller), when it was first
// seen and by whom, how long after the registry the cluster showed it, and its first and last report; it fills the
// height it is given and scrolls (sticky header). Shared by the Rebuilds widget and the image updates page
@Component({
  selector: 'app-tag-builds-table',
  standalone: true,
  imports: [PopoverDirective],
  templateUrl: './tag-builds-table.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block relative min-h-0' },
})
export class TagBuildsTableComponent {
  // oldest first (as the api gives them)
  builds = input.required<TagBuildDto[]>();
  // the digest the caller is about (e.g. the selected row of a table): its build is marked; null = none
  currentDigest = input<string | null>(null);

  protected readonly rows = computed(() =>
    [...this.builds()].reverse().map((build) => ({
      build,
      lead: hoursText(registryLeadHours(build)),
      isCurrent:
        !!this.currentDigest() &&
        (build.digest === this.currentDigest() || build.clusterDigests.includes(this.currentDigest()!)),
      title:
        build.digest +
        (build.clusterDigests.length > 0 && build.clusterDigests[0] !== build.digest
          ? '\nin the reports: ' + build.clusterDigests.join(', ')
          : ''),
    })),
  );

  protected readonly shortDigest = shortDigest;
}
