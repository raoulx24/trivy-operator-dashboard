import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';

import { TagModule } from '@openng/optimus-ui/tag';

import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { ImageUpdateUtils } from '@shared/utils/image-update.utils';

// trivy table 'imageNameTag' render type (isImageUpdateTagVisible): "Update" when the image of the row (its digest) has a
// newer version; the tooltip says which. Reads the shared image updates (loaded once, only when the feature is enabled)
@Component({
  selector: 'app-image-update-tag',
  standalone: true,
  imports: [TagModule, PopoverDirective],
  template: `
    @if (description(); as text) {
      <p-tag
        class="ml-3 tod-tag-small"
        [rounded]="true"
        [todPopover]="text"
        icon="pi pi-arrow-up"
        severity="info"
        value="Update"
      />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageUpdateTagComponent {
  readonly digest = input<string | null | undefined>();

  private readonly imageUpdates = inject(ImageUpdatesStateService);

  // '' when there is no newer version
  protected readonly description = computed(() => {
    const dto = this.imageUpdates.updateOf(this.digest());
    return dto ? ImageUpdateUtils.describe(dto) : '';
  });

  constructor() {
    this.imageUpdates.ensureLoaded();
  }
}
