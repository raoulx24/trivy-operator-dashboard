import { afterNextRender, EnvironmentInjector, inject, Injectable } from '@angular/core';

// Runs a change of the page (a signal update) as a view transition: the browser animates the elements that have a
// view-transition-name from where they were to where they are. The class given is on <html> while the transition runs,
// so the styles name the elements, and give the duration and the easing, only then (a named element would be left out
// of the circular reveal of the light/dark switch, which uses the same root pseudo-elements).
// Without support, or with reduced motion, the change is simply made.
@Injectable({
  providedIn: 'root',
})
export class ViewTransitionService {
  private readonly injector = inject(EnvironmentInjector);

  // the latest transition per class: a skipped (replaced) one must not remove the class of the one that replaced it
  private readonly latest = new Map<string, symbol>();

  // resolves when the animation is over (at once without one); the change itself is made in any case
  run(change: () => void, className: string): Promise<void> {
    const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (reducedMotion || !document.startViewTransition) {
      change();
      return Promise.resolve();
    }

    const root = document.documentElement;
    const token = Symbol(className);
    this.latest.set(className, token);
    root.classList.add(className);

    // the new state is captured when the promise resolves, so it resolves after the render of the change (calling
    // ApplicationRef.tick here instead throws NG0101, as the callback can run while a tick is in progress)
    const transition = document.startViewTransition(
      () =>
        new Promise<void>((resolve) => {
          afterNextRender(() => resolve(), { injector: this.injector });
          change();
        }),
    );

    // `ready` and `updateCallbackDone` reject too when the transition is skipped or aborted (e.g. the viewport size
    // changed while it was starting); left unhandled they reach the global error handler as an "Unexpected error"
    transition.ready.catch(() => undefined);
    transition.updateCallbackDone.catch(() => undefined);

    return transition.finished
      .catch(() => undefined) // skipped (e.g. tab hidden, or replaced by another): the change is made, only the animation is lost
      .then(() => {
        if (this.latest.get(className) === token) {
          root.classList.remove(className);
        }
      });
  }
}
