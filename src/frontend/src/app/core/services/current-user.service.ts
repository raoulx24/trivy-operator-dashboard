import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, map, tap } from 'rxjs';

import { CurrentUserDto } from '@api/models/current-user-dto';
import { CurrentUserService } from '@api/services/current-user.service';

// who is signed in, for the UI (the user button in the toolbar). Loaded once at app init.
@Injectable({
  providedIn: 'root',
})
export class CurrentUserStateService {
  private readonly api = inject(CurrentUserService);

  private readonly _user = signal<CurrentUserDto | null>(null);
  // null until loaded
  readonly user = this._user.asReadonly();

  // the user button only exists when authentication is enabled and somebody is signed in
  readonly isSignedIn = computed(() => {
    const user = this._user();
    return !!user && user.isAuthenticationEnabled && user.isAuthenticated;
  });

  load(): Observable<void> {
    return this.api.getCurrentUser().pipe(
      tap((user) => this._user.set(user)),
      map(() => undefined),
    );
  }

  // the backend ends the local and the provider's session, then comes back to the app root. Resolved against
  // document.baseURI, like the API calls, so it works under an ingress path and through the dev proxy.
  logout(): void {
    window.location.assign(new URL('auth/logout', document.baseURI).href);
  }
}
