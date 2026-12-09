import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { ButtonModule } from '@openng/optimus-ui/button';

import { DarkModeService } from '@core/services/dark-mode.service';
import { HeaderPopoverHost } from '../header-popover/header-popover-host';
import { IconComponent } from '../icon/icon.component';
import { THEME_MODES, ThemePopoverComponent } from './theme-popover.component';

// Round icon button showing the current theme mode; opens the theme popover on click.
@Component({
  selector: 'app-theme-switcher',
  imports: [ButtonModule, IconComponent],
  templateUrl: './theme-switcher.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ThemeSwitcherComponent extends HeaderPopoverHost<ThemePopoverComponent> {
  private readonly darkModeService = inject(DarkModeService);

  protected readonly contentComponent = ThemePopoverComponent;

  protected readonly currentIcon = computed(
    () => THEME_MODES.find((m) => m.value === this.darkModeService.themeMode())?.iconName ?? 'routine',
  );

  protected onOpened(content: ThemePopoverComponent) {
    // applied after the popover is gone (so it is not in the view-transition snapshot); reveals from the button center
    content.selected.subscribe((mode) =>
      this.close(() => {
        const rect = this.host.nativeElement.getBoundingClientRect();
        this.darkModeService.setThemeMode(mode, { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 });
      }),
    );
  }
}
