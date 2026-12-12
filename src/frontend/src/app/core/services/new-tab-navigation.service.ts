import { Location } from '@angular/common';
import { inject, Injectable } from '@angular/core';
import { Router, UrlCreationOptions } from '@angular/router';

// opens an app page in a new tab (the current page stays as it is)
// the url goes through the location strategy: '/x' with path urls (plus the base path, under an ingress path), '#/x'
// with hash urls (the demo build, served from a plain static host)
@Injectable({
  providedIn: 'root',
})
export class NewTabNavigationService {
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  open(commands: readonly unknown[], extras?: UrlCreationOptions): void {
    const url = this.router.serializeUrl(this.router.createUrlTree([...commands], extras));
    window.open(this.location.prepareExternalUrl(url), '_blank');
  }
}
