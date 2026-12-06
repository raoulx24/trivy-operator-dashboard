import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, take } from 'rxjs';

// the two states: the prompt (> dashboard, monospace, with a cursor, on the second line) or the final one (Dashboard, and the
// mark next to the name: the logo's shield with its three bars)
type WordmarkPhase = 'prompt' | 'final';

const WORD = 'dashboard';
const FIRST_CHAR_DELAY_MS = 300; // on load: the empty prompt shows a moment before the typing starts
const ROLLBACK_MS = 150; // on hover: the fast rollback to the empty prompt, before the typing starts
const CHAR_MS = 55; // 9 characters in ~500 ms
const BLINKS_MS = 800; // two blinks of the cursor (the blink cycle is 400 ms, see the scss)
const ERASE_CHAR_MS = 35; // on leaving: backspace, a bit faster than the typing (9 characters in ~300 ms)
const ERASE_PAUSE_MS = 120; // the empty prompt shows a moment before "Dashboard" comes

// app-wide: the intro plays once per app load, and only when the app loads on the home page. It stays pending while an
// instance plays it (the nav bar may swap its wordmark for another instance right after load, which then starts it over).
let introPending = true;

/**
 * The name of the app in the nav bar: "Trivy Operator" (small) and, under it, "Dashboard"; next to them, as tall as both, the
 * mark: the logo's shield with its three bars.
 *
 * - On load, on the home page only: an empty prompt, "dashboard" typed char by char, the cursor blinks twice, then the prompt
 *   turns into "Dashboard", the mark's bars come up and bounce like a spectrum analyzer in the accent, and then the shield
 *   comes out of the dark around them while they turn to the nav bar's color (cut out of it, as on the logo).
 * - Hovered (any page): a fast rollback to the empty prompt, then the typing again, and the cursor keeps blinking while
 *   hovered (the mark vanishes at once). Leaving: what is typed is erased as with backspace, then the empty prompt turns into
 *   "Dashboard" and the mark comes as at the end of the intro.
 *
 * The two states are stacked in the same place, so the width never changes while it animates (the nav bar's toolbar fit
 * measures it). With reduced motion: no intro, no typing, no blinking, no bouncing; hover only swaps the two states.
 */
@Component({
  selector: 'app-wordmark',
  templateUrl: './app-wordmark.component.html',
  styleUrl: './app-wordmark.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.tod-wordmark-final]': "phase() === 'final'",
    '[class.tod-wordmark-blinking]': 'blinking()',
    '[class.tod-wordmark-fast]': 'fast()',
    '[class.tod-wordmark-still]': 'still()',
    '[class.tod-wordmark-one-line]': 'oneLine()',
    '(mouseenter)': 'onMouseEnter()',
    '(mouseleave)': 'onMouseLeave()',
  },
})
export class AppWordmarkComponent implements OnInit {
  // true: "Trivy Operator" before "Dashboard" on the same line (the About page), instead of above it (the nav bar)
  readonly oneLine = input<boolean>(false);
  // true while hovered (the nav bar brings the logo's shield out with it); false again on leave, or if it is removed while
  // hovered (the nav bar swaps its wordmark when a page toolbar comes or goes)
  readonly hoveredChange = output<boolean>();
  private hovered = false;

  protected readonly phase = signal<WordmarkPhase>('final');
  // how many characters of "dashboard" are typed; the rest is laid out but hidden, so the width stays
  protected readonly typedCount = signal(WORD.length);
  protected readonly blinking = signal(false);
  // the rollback on hover: the fade between the two states is shorter
  protected readonly fast = signal(false);
  // no transitions, no animations: for showing the final state at once (a page other than home, found out after the start)
  protected readonly still = signal(false);

  protected readonly typedText = computed(() => WORD.slice(0, this.typedCount()));
  protected readonly untypedText = computed(() => WORD.slice(this.typedCount()));

  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  private timers: ReturnType<typeof setTimeout>[] = [];

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.clearTimers();
      if (this.hovered) {
        this.hoveredChange.emit(false);
      }
    });
  }

  ngOnInit(): void {
    if (!introPending || this.reducedMotion) {
      introPending = false;
      return;
    }
    if (this.router.navigated) {
      this.decideIntro(this.router.url);
      return;
    }
    // the first navigation is not done yet: start on the empty prompt (it may be the home page), and decide when it is
    this.phase.set('prompt');
    this.typedCount.set(0);
    this.router.events
      .pipe(
        filter((e): e is NavigationEnd => e instanceof NavigationEnd),
        take(1),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((e) => this.decideIntro(e.urlAfterRedirects));
  }

  protected onMouseEnter(): void {
    // a hover ends the intro: what follows is the hover's
    introPending = false;
    this.setHovered(true);
    this.playPrompt(true);
  }

  protected onMouseLeave(): void {
    this.setHovered(false);
    this.erasePrompt();
  }

  private setHovered(hovered: boolean): void {
    this.hovered = hovered;
    this.hoveredChange.emit(hovered);
  }

  private decideIntro(url: string): void {
    if (!introPending) {
      return;
    }
    const path = url.split(/[?#]/)[0];
    if (path !== '/') {
      introPending = false;
      this.showFinal(true);
      return;
    }
    this.playPrompt(false, () => {
      introPending = false;
      this.showFinal();
    });
  }

  // the prompt: empty, then "dashboard" typed, then the cursor blinking; `done` (the intro) runs after two blinks, otherwise
  // (the hover) it keeps blinking until the mouse leaves
  private playPrompt(fromHover: boolean, done?: () => void): void {
    this.clearTimers();
    this.still.set(false);
    this.fast.set(fromHover);
    this.blinking.set(false);
    this.phase.set('prompt');
    if (this.reducedMotion) {
      this.typedCount.set(WORD.length);
      return;
    }
    this.typedCount.set(0);
    const typingStart = fromHover ? ROLLBACK_MS : FIRST_CHAR_DELAY_MS;
    for (let i = 1; i <= WORD.length; i++) {
      this.later(typingStart + i * CHAR_MS, () => this.typedCount.set(i));
    }
    const typedAt = typingStart + WORD.length * CHAR_MS;
    this.later(typedAt, () => {
      this.fast.set(false);
      this.blinking.set(true);
    });
    if (done) {
      this.later(typedAt + BLINKS_MS, done);
    }
  }

  // leaving: what is typed is erased char by char, as with backspace (the cursor stays lit), and once the prompt is empty,
  // "Dashboard" and the mark come
  private erasePrompt(): void {
    this.clearTimers();
    const typed = this.typedCount();
    if (this.reducedMotion || this.phase() !== 'prompt' || typed === 0) {
      this.showFinal();
      return;
    }
    this.blinking.set(false);
    for (let i = 1; i <= typed; i++) {
      this.later(i * ERASE_CHAR_MS, () => this.typedCount.set(typed - i));
    }
    this.later(typed * ERASE_CHAR_MS + ERASE_PAUSE_MS, () => this.showFinal());
  }

  private showFinal(instantly = false): void {
    this.clearTimers();
    this.fast.set(false);
    this.blinking.set(false);
    this.still.set(instantly);
    // what is typed stays as it is (the prompt fades out as it was: emptied by the erase, or typed by the intro); the next
    // prompt sets it again
    this.phase.set('final');
  }

  private later(ms: number, fn: () => void): void {
    this.timers.push(setTimeout(fn, ms));
  }

  private clearTimers(): void {
    this.timers.forEach((t) => clearTimeout(t));
    this.timers = [];
  }
}
