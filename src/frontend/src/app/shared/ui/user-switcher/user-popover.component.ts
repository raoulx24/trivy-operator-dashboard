import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';

import { CurrentUserStateService } from '@core/services/current-user.service';
import { IconComponent } from '../icon/icon.component';

// Content of the user popover: who is signed in (name, roles) and a log out button.
@Component({
  selector: 'app-user-popover',
  imports: [IconComponent],
  templateUrl: './user-popover.component.html',
  styleUrl: './user-popover.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserPopoverComponent {
  protected readonly user = inject(CurrentUserStateService).user;

  readonly loggedOut = output<void>();

  // set by the host right before it removes the popover, to play the closing animation
  readonly closing = signal(false);

  // The host closes the popover first, then ends the session.
  protected logout() {
    this.loggedOut.emit();
  }
}
