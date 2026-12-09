import { ChangeDetectionStrategy, Component, inject } from '@angular/core';

import { ButtonModule } from '@openng/optimus-ui/button';

import { CurrentUserStateService } from '@core/services/current-user.service';
import { HeaderPopoverHost } from '../header-popover/header-popover-host';
import { IconComponent } from '../icon/icon.component';
import { UserPopoverComponent } from './user-popover.component';

// Round icon button for the signed-in user; opens the user popover (name, roles, log out) on click.
@Component({
  selector: 'app-user-switcher',
  imports: [ButtonModule, IconComponent],
  templateUrl: './user-switcher.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserSwitcherComponent extends HeaderPopoverHost<UserPopoverComponent> {
  private readonly currentUserState = inject(CurrentUserStateService);

  protected readonly contentComponent = UserPopoverComponent;

  protected onOpened(content: UserPopoverComponent) {
    content.loggedOut.subscribe(() => this.close(() => this.currentUserState.logout()));
  }
}
