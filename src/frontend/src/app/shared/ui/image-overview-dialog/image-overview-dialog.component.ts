import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { DialogModule } from '@openng/optimus-ui/dialog';

import { ImageOverviewComponent } from '../image-overview/image-overview.component';

// the image overview of a digest, in a dialog (opened from the report pages)
@Component({
  selector: 'app-image-overview-dialog',
  standalone: true,
  imports: [DialogModule, ImageOverviewComponent],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl: './image-overview-dialog.component.html',
})
export class ImageOverviewDialogComponent {
  readonly isVisible = model(false);

  readonly digest = input<string | undefined>();
  readonly imageNameAndTag = input<string>('N/A');

  readonly title = computed(() => `Image overview for ${this.imageNameAndTag()}`);
}
