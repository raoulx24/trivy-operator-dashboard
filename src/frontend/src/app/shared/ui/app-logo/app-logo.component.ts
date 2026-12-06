import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * The icon of the app: a cube seen corner-on, with a bar chart on its left face, a table on its top face and the vulnerability
 * shield (the "security" icon) on its right face. When animated and hovered, the shield detaches from the face and comes in
 * front of the cube as a badge (with its shadow on the cube); leaving plays it back.
 *
 * The cube takes the current text color; the accent and the badge's backing come from the theme (--tod-logo-*).
 */
@Component({
  selector: 'app-logo',
  templateUrl: './app-logo.component.html',
  styleUrl: './app-logo.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.tod-logo-animated]': 'animated()',
    '[class.tod-logo-active]': 'active()',
  },
})
export class AppLogoComponent {
  // false: always the plain cube, no hover effect (for places other than the nav bar)
  readonly animated = input<boolean>(true);
  // true: the shield is out as if hovered (the nav bar sets it while its wordmark is hovered)
  readonly active = input<boolean>(false);
}
