import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  NgZone,
  signal,
} from '@angular/core';

// when the logo comes on screen: the shield comes out (400 ms, see the scss), stays out this long, then goes back
const PRESENT_OUT_MS = 400;
const PRESENT_HOLD_MS = 700;

/**
 * The icon of the app: a cube seen corner-on, with a bar chart on its left face, a table on its top face and the shield of
 * the app (with three bars) on its right face. When animated and hovered, the shield detaches from the face and comes in
 * front of the cube as a badge (with its shadow on the cube and a glow); leaving plays it back.
 *
 * Each time it comes on screen (the nav bar shows it only where the wordmark, which ends in the same shield, is not
 * shown), the shield comes out once on its own, stays out a moment, and goes back: the shield the wordmark had is handed to
 * the cube.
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
    '[class.tod-logo-present]': 'presenting() || shieldOut()',
    '[class.tod-logo-solid]': 'solid()',
  },
})
export class AppLogoComponent {
  // false: always the plain cube, no hover effect (for places other than the nav bar)
  readonly animated = input<boolean>(true);
  // true: opaque (an underlay in the background's color), for a cube laid over other things (in light mode the faces are
  // see-through)
  readonly solid = input<boolean>(false);
  // true: the shield out as if hovered, for as long as it stays true (when animated), e.g. while the things around the cube
  // are hovered (About: the two Version Info cards it sits on)
  readonly shieldOut = input<boolean>(false);

  // the shield out as if hovered, for a moment after the logo comes on screen
  protected readonly presenting = signal(false);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly zone = inject(NgZone);
  private shown = false;
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    // on screen = laid out with a size (hidden by display: none, it has none); the first callback says how it starts
    const observer = new ResizeObserver(([entry]) => {
      const shown = entry.contentRect.width > 0;
      if (shown && !this.shown) {
        this.zone.run(() => this.present());
      }
      this.shown = shown;
    });
    afterNextRender(() => observer.observe(this.host));

    inject(DestroyRef).onDestroy(() => {
      observer.disconnect();
      if (this.timer !== null) clearTimeout(this.timer);
    });
  }

  private present(): void {
    if (!this.animated()) return;

    if (this.timer !== null) clearTimeout(this.timer);
    this.presenting.set(true);
    this.timer = setTimeout(() => {
      this.timer = null;
      this.presenting.set(false);
    }, PRESENT_OUT_MS + PRESENT_HOLD_MS);
  }
}
