import { Overlay, OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { ComponentRef, Directive, ElementRef, OnDestroy, Type, WritableSignal, inject } from '@angular/core';

// keep in sync with the closing animation (.tod-header-popover-closing) in styles.scss
const CLOSE_ANIMATION_MS = 120;

// What a popover content component must expose so the host can play its closing animation.
export interface HeaderPopoverContent {
  // set by the host right before it removes the popover
  readonly closing: WritableSignal<boolean>;
}

// Base of the header icon buttons that open a popover (user, theme): owns the overlay (anchored to the button,
// transparent backdrop, Escape / outside click closes), the toggle, and the closing animation.
// A subclass supplies the content component, wires its outputs in onOpened() and calls close() with an action to
// run once the popover is gone.
@Directive()
export abstract class HeaderPopoverHost<TContent extends HeaderPopoverContent> implements OnDestroy {
  private readonly overlay = inject(Overlay);
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  private overlayRef?: OverlayRef;
  private popoverRef?: ComponentRef<TContent>;
  private closeTimer?: number;

  protected abstract readonly contentComponent: Type<TContent>;

  // Called after the popover is attached: subscribe to its outputs here.
  protected abstract onOpened(content: TContent): void;

  protected toggle() {
    if (this.overlayRef?.hasAttached()) {
      this.close();
    } else {
      this.open();
    }
  }

  private open() {
    if (!this.overlayRef) {
      this.overlayRef = this.overlay.create({
        positionStrategy: this.overlay
          .position()
          .flexibleConnectedTo(this.host)
          .withPositions([
            { originX: 'end', originY: 'bottom', overlayX: 'end', overlayY: 'top', offsetY: 4 },
            { originX: 'end', originY: 'top', overlayX: 'end', overlayY: 'bottom', offsetY: -4 },
          ]),
        scrollStrategy: this.overlay.scrollStrategies.reposition(),
        hasBackdrop: true,
        backdropClass: 'cdk-overlay-transparent-backdrop',
      });
      this.overlayRef.backdropClick().subscribe(() => this.close());
      this.overlayRef.keydownEvents().subscribe((event) => {
        if (event.key === 'Escape') this.close();
      });
    }

    this.popoverRef = this.overlayRef.attach(new ComponentPortal(this.contentComponent));
    this.onOpened(this.popoverRef.instance);
  }

  // Plays the closing animation, removes the popover and then runs afterClose, so that whatever it does (apply a
  // theme, end the session) happens with the popover already gone.
  protected close(afterClose?: () => void) {
    if (!this.overlayRef?.hasAttached() || this.closeTimer !== undefined) return;

    this.popoverRef?.instance.closing.set(true);
    this.closeTimer = window.setTimeout(() => {
      this.closeTimer = undefined;
      this.overlayRef?.detach();
      afterClose?.();
    }, CLOSE_ANIMATION_MS);
  }

  ngOnDestroy() {
    window.clearTimeout(this.closeTimer);
    this.overlayRef?.dispose();
  }
}
