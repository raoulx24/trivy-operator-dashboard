import { BreakpointObserver } from '@angular/cdk/layout';
import { inject, Injectable } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

/** The shape of the viewport, for the layouts that change with it (not with the size of their own box). */
@Injectable({ providedIn: 'root' })
export class ViewportService {
  private readonly breakpoints = inject(BreakpointObserver);

  /** true below md (767.98px) or in portrait (taller than wide): the master-detail splits (master-detail pages, SBOM)
   *  stack top / bottom instead of side by side, so both sides get the full width */
  readonly isStacked = toSignal(
    this.breakpoints.observe('(max-width: 767.98px), (orientation: portrait)').pipe(map((state) => state.matches)),
    { initialValue: false },
  );
}
