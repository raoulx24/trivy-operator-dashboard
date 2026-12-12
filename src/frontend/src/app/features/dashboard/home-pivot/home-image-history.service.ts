import { Injectable, inject } from '@angular/core';

import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';

// the pages of an image, in a new tab (the same way the image dependency tree and the Base OS widget open them)
@Injectable({ providedIn: 'root' })
export class HomeImageHistoryService {
  private readonly newTab = inject(NewTabNavigationService);

  // the vulnerability reports history of the image
  open(digest: string): void {
    this.openPage('vulnerability-reports-history', digest);
  }

  // the vulnerability report of the image
  openReport(digest: string): void {
    this.openPage('vulnerability-reports', digest);
  }

  // the exposed secrets report of the image
  openExposedSecrets(digest: string): void {
    this.openPage('exposed-secret-reports', digest);
  }

  // the SBOM report of the image
  openSbom(digest: string): void {
    this.openPage('sbom-reports', digest);
  }

  // the image updates of the image (the page filters on the digest)
  openImageUpdates(digest: string): void {
    this.openPage('image-updates', digest);
  }

  private openPage(page: string, digest: string): void {
    this.newTab.open(['/open-trivy-rep'], { queryParams: { page, digest } });
  }
}
