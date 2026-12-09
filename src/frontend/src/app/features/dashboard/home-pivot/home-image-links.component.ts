import { ChangeDetectionStrategy, Component, computed, effect, inject, input, untracked } from '@angular/core';
import { ButtonModule } from '@openng/optimus-ui/button';

import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';

import { HomeImageHistoryService } from './home-image-history.service';

// the pages an image links to: the vulnerability report, the SBOM, the image updates (only for a digest with a newer
// version available)
export type HomeImageLinkKind = 'report' | 'sbom' | 'updates';

const LINKS: Record<HomeImageLinkKind, { icon: string; title: string }> = {
  report: { icon: 'security', title: 'Open the vulnerability report' },
  sbom: { icon: 'graph_3', title: 'Open the SBOM report' },
  updates: { icon: 'deployed_code_update', title: 'A newer version is available: open the image updates' },
};

// the buttons that open the report pages of an image, in a new tab, with the menu icon of each page: one per digest and
// kind (an image name can have several digests, when the tag was pulled at different times); with several digests the
// tooltip says which one
@Component({
  selector: 'app-home-image-links',
  standalone: true,
  imports: [PopoverDirective, ButtonModule, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex flex-wrap items-center gap-x-0.5 shrink-0' },
  template: `
    @for (digest of digests(); track digest) {
      @for (kind of orderedKinds(); track kind) {
        @if (kind !== 'updates' || hasUpdate(digest)) {
          <p-button
            class="text-sm tod-button-compact tod-icon-button inline-flex"
            [text]="true"
            [rounded]="true"
            [ariaLabel]="title(kind, digest)"
            [todPopover]="title(kind, digest)"
            (onClick)="open(kind, digest)"
            size="small"
            severity="secondary"
          >
            <ng-template #icon>
              <app-icon [name]="links[kind].icon" />
            </ng-template>
          </p-button>
        }
      }
    }
  `,
})
export class HomeImageLinksComponent {
  private readonly imageHistory = inject(HomeImageHistoryService);
  private readonly imageUpdates = inject(ImageUpdatesStateService);

  digests = input.required<string[]>();
  kinds = input.required<HomeImageLinkKind[]>();

  protected readonly links = LINKS;
  // the updates link first: it shows only for some digests, so the other links keep their places from row to row
  protected readonly orderedKinds = computed<HomeImageLinkKind[]>(() => [
    ...this.kinds().filter((kind) => kind === 'updates'),
    ...this.kinds().filter((kind) => kind !== 'updates'),
  ]);

  protected title(kind: HomeImageLinkKind, digest: string): string {
    return this.digests().length > 1 ? `${LINKS[kind].title} (${shortDigest(digest)})` : LINKS[kind].title;
  }

  constructor() {
    // the image updates are loaded once, when an updates link may be shown
    effect(() => {
      if (this.kinds().includes('updates')) untracked(() => this.imageUpdates.ensureLoaded());
    });
  }

  protected hasUpdate(digest: string): boolean {
    return !!this.imageUpdates.updateOf(digest);
  }

  protected open(kind: HomeImageLinkKind, digest: string): void {
    if (kind === 'report') {
      this.imageHistory.openReport(digest);
    } else if (kind === 'sbom') {
      this.imageHistory.openSbom(digest);
    } else {
      this.imageHistory.openImageUpdates(digest);
    }
  }
}

// e.g. sha256:4223122
const shortDigest = (digest: string): string => {
  const [algorithm, hex] = digest.includes(':') ? digest.split(':', 2) : ['', digest];
  return algorithm ? `${algorithm}:${hex.slice(0, 7)}` : hex.slice(0, 7);
};
