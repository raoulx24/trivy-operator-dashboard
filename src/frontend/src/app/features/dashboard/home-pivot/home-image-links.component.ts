import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { ButtonModule } from 'primeng/button';

import { IconComponent } from '@shared/ui/icon/icon.component';

import { HomeImageHistoryService } from './home-image-history.service';

// the report pages an image links to: the vulnerability report, the SBOM
export type HomeImageLinkKind = 'report' | 'sbom';

const LINKS: Record<HomeImageLinkKind, { icon: string; title: string }> = {
  report: { icon: 'security', title: 'Open the vulnerability report' },
  sbom: { icon: 'graph_3', title: 'Open the SBOM report' },
};

// the buttons that open the report pages of an image, in a new tab, with the menu icon of each page: one per digest and
// kind (an image name can have several digests, when the tag was pulled at different times); with several digests the
// tooltip says which one
@Component({
  selector: 'app-home-image-links',
  standalone: true,
  imports: [ButtonModule, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex flex-wrap items-center gap-x-0.5 shrink-0' },
  template: `
    @for (digest of digests(); track digest) {
      @for (kind of kinds(); track kind) {
        <p-button
          class="text-sm tod-button-compact tod-icon-button inline-flex"
          size="small"
          severity="secondary"
          [text]="true"
          [rounded]="true"
          [ariaLabel]="title(kind, digest)"
          [attr.title]="title(kind, digest)"
          (onClick)="open(kind, digest)"
        >
          <ng-template #icon>
            <app-icon [name]="links[kind].icon" />
          </ng-template>
        </p-button>
      }
    }
  `,
})
export class HomeImageLinksComponent {
  private readonly imageHistory = inject(HomeImageHistoryService);

  digests = input.required<string[]>();
  kinds = input.required<HomeImageLinkKind[]>();

  protected readonly links = LINKS;

  protected title(kind: HomeImageLinkKind, digest: string): string {
    return this.digests().length > 1 ? `${LINKS[kind].title} (${shortDigest(digest)})` : LINKS[kind].title;
  }

  protected open(kind: HomeImageLinkKind, digest: string): void {
    if (kind === 'report') {
      this.imageHistory.openReport(digest);
    } else {
      this.imageHistory.openSbom(digest);
    }
  }
}

// e.g. sha256:4223122
const shortDigest = (digest: string): string => {
  const [algorithm, hex] = digest.includes(':') ? digest.split(':', 2) : ['', digest];
  return algorithm ? `${algorithm}:${hex.slice(0, 7)}` : hex.slice(0, 7);
};
