import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';

import { ApiConfiguration } from '@api/api-configuration';
import { SessionRedirectService } from '../services/session-redirect.service';

// a 401 from the backend: the session is gone (expired, signed out, the backend restarted) -> sign in again.
// Only for backend calls (a 401 from another host means nothing here); 403 (signed in, not allowed) is left to the
// page. The error is rethrown untouched.
export const sessionExpiredInterceptor: HttpInterceptorFn = (req, next) => {
  const rootUrl = inject(ApiConfiguration).rootUrl;
  if (!req.url.startsWith(rootUrl)) {
    return next(req);
  }

  const sessionRedirect = inject(SessionRedirectService);

  return next(req).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        sessionRedirect.redirectToLogin();
      }
      return throwError(() => error);
    }),
  );
};
