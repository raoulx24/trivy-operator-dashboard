import { computed, inject, Injectable, signal } from '@angular/core';
import { Subscription } from 'rxjs';

import { ImageUpdateInfoDto } from '@api/models/image-update-info-dto';
import { ImageUpdatesService } from '@api/services/image-updates.service';
import { injectLogger } from '@core/logging/inject-logger';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { ImageUpdateUtils } from '@shared/utils/image-update.utils';

// the image updates (GET api/image-updates: every running image, what its registry says), shared by the Image Updates
// page and the pills of the other pages ("a newer version is available"). The page and the refresh of Home call load();
// the pills call ensureLoaded(), so they get it also where nobody loads it (only possibly stale)
@Injectable({
  providedIn: 'root',
})
export class ImageUpdatesStateService {
  private readonly log = injectLogger('Image updates');
  private readonly api = inject(ImageUpdatesService);
  private readonly settings = inject(MainAppInitService).backendSettingsDto;

  readonly isEnabled = computed(() => !!this.settings().isImageUpdatesEnabled);

  // replaced on every load (never changed in place)
  private readonly _images = signal<ImageUpdateInfoDto[]>([]);
  readonly images = this._images.asReadonly();
  private readonly _isLoading = signal<boolean>(false);
  readonly isLoading = this._isLoading.asReadonly();

  readonly byDigest = computed<ReadonlyMap<string, ImageUpdateInfoDto>>(
    () => new Map(this._images().map((x) => [x.digest, x])),
  );

  private subscription?: Subscription;
  private isLoadRequested = false;

  // the update of an image, when it has a newer version (else undefined)
  updateOf(digest: string | null | undefined): ImageUpdateInfoDto | undefined {
    const dto = digest ? this.byDigest().get(digest) : undefined;
    return dto && ImageUpdateUtils.hasUpdate(dto) ? dto : undefined;
  }

  // loads only the first time - cheap enough to be called by every pill
  ensureLoaded() {
    if (!this.isLoadRequested) {
      this.load();
    }
  }

  load() {
    if (!this.isEnabled()) {
      return;
    }

    this.isLoadRequested = true;
    this._isLoading.set(this._images().length === 0);
    this.subscription?.unsubscribe();
    this.subscription = this.api.getImageUpdates().subscribe({
      next: (images) => {
        this._images.set(images);
        this._isLoading.set(false);
      },
      error: (error: unknown) => {
        this._isLoading.set(false);
        this.log.error('The image updates could not be loaded.', { error });
      },
    });
  }
}
