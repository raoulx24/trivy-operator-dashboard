import { Overlay, OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { ChangeDetectionStrategy, Component, ComponentRef, ElementRef, OnDestroy, inject } from '@angular/core';

import { ButtonModule } from 'primeng/button';

import { CurrentUserStateService } from '@core/services/current-user.service';
import { IconComponent } from '../icon/icon.component';
import { UserPopoverComponent } from './user-popover.component';

// keep in sync with the closing animation in user-popover.component.css
const CLOSE_ANIMATION_MS = 120;

// Round icon button for the signed-in user; opens the user popover (name, roles, log out) on click.
@Component({
  selector: 'app-user-switcher',
  imports: [ButtonModule, IconComponent],
  templateUrl: './user-switcher.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserSwitcherComponent implements OnDestroy {
  private readonly overlay = inject(Overlay);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly currentUserState = inject(CurrentUserStateService);

  private overlayRef?: OverlayRef;
  private popoverRef?: ComponentRef<UserPopoverComponent>;
  private closeTimer?: number;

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

    this.popoverRef = this.overlayRef.attach(new ComponentPortal(UserPopoverComponent));
    this.popoverRef.instance.loggedOut.subscribe(() => this.close(true));
  }

  // Plays the closing animation, removes the popover and then (if asked) ends the session.
  private close(logout = false) {
    if (!this.overlayRef?.hasAttached() || this.closeTimer !== undefined) return;

    this.popoverRef?.instance.closing.set(true);
    this.closeTimer = window.setTimeout(() => {
      this.closeTimer = undefined;
      this.overlayRef?.detach();
      if (logout) this.currentUserState.logout();
    }, CLOSE_ANIMATION_MS);
  }

  ngOnDestroy() {
    window.clearTimeout(this.closeTimer);
    this.overlayRef?.dispose();
  }
}
