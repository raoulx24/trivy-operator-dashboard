import { DOCUMENT, inject, Injectable } from '@angular/core';

import { injectLogger } from '../logging/inject-logger';

// the one place for "the session is gone" (a 401 from the backend, HTTP or SignalR): the browser goes to the backend's
// sign-in endpoint, which sends it through the identity provider and back to the current page. While the provider's
// session is alive, nothing has to be typed.
// The sign-in URL is resolved against document.baseURI, like the API calls, so it works under an ingress path and
// through the dev proxy. Once per page; a second redirect within the loop guard window (sessionStorage, so per tab)
// shows a sticky error instead - e.g. a misconfiguration where every call is a 401 even after signing in.
// The frontend knows nothing else about authentication.
@Injectable({
  providedIn: 'root',
})
export class SessionRedirectService {
  private static readonly lastRedirectKey = 'tod.session-redirect-at';
  private static readonly loopGuardMs = 30_000;

  private readonly log = injectLogger('Session');
  private readonly document = inject(DOCUMENT);
  private isHandled = false;

  redirectToLogin(): void {
    // several calls fail together: one redirect (or one error)
    if (this.isHandled) {
      return;
    }
    this.isHandled = true;

    const now = Date.now();
    const lastRedirectAt = Number(this.readLastRedirectAt() ?? 0);
    if (now - lastRedirectAt < SessionRedirectService.loopGuardMs) {
      this.log.error('Signing in again did not work. Reload the page, or contact your administrator.', {
        toast: true,
      });
      return;
    }

    this.writeLastRedirectAt(String(now));
    this.document.location.assign(this.buildLoginUrl());
  }

  // <base>auth/login?returnUrl=~/<the current page, relative to the base>
  private buildLoginUrl(): string {
    const base = new URL(this.document.baseURI);
    const current = this.document.location.href;
    const relativePage = current.startsWith(base.href) ? current.substring(base.href.length) : '';

    const loginUrl = new URL('auth/login', base);
    loginUrl.searchParams.set('returnUrl', `~/${relativePage}`);

    return loginUrl.href;
  }

  // sessionStorage may be unavailable (privacy modes): then there is no loop guard across reloads, only per page
  private readLastRedirectAt(): string | null {
    try {
      return sessionStorage.getItem(SessionRedirectService.lastRedirectKey);
    } catch {
      return null;
    }
  }

  private writeLastRedirectAt(value: string): void {
    try {
      sessionStorage.setItem(SessionRedirectService.lastRedirectKey, value);
    } catch {
      // see readLastRedirectAt
    }
  }
}
