import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import { Ripple } from '@openng/optimus-ui/ripple';

import { PopoverDirective } from '@shared/ui/popover/popover.directive';

// the pill button (.tod-pill-button, the look of the CVSS / EPSS tag): outlined in the color of the text around it, small,
// raised at rest. One look for the small actions and toggles of the home page.
// - label, and optionally a dot (dotColor: any css color) and an icon (leadingIcon) before it and an icon (a pi class, e.g.
//   'pi-arrow-down') after it
// - toggle: a button that is on or off (active, aria-pressed); without it a plain action
// - activeColor (and activeTextColor): the fill while it is on, e.g. a severity color (the dot stays, with a ring, so it
//   still shows on a fill of its own color)
// - the click and the Enter and Space keys stop here, so they do not (de)select the row or list item the pill is in
@Component({
  selector: 'app-pill-button',
  standalone: true,
  imports: [NgTemplateOutlet, Ripple, PopoverDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // title="..." on <app-pill-button> is the input below; without the null it stays a native attribute too (a second tooltip)
  host: { class: 'inline-flex', '[attr.title]': 'null' },
  template: `
    <ng-template #content>
      @if (leadingIcon()) {
        <i class="pi" [class]="leadingIcon()" aria-hidden="true"></i>
      }
      @if (dotColor()) {
        <span
          class="tod-state-dot"
          [class.tod-pill-button-dot-on-fill]="!!filledColor()"
          [style.background]="dotColor()"
        ></span>
      }
      <span>{{ label() }}</span>
      @if (icon()) {
        <i class="pi" [class]="icon()" aria-hidden="true"></i>
      }
    </ng-template>
    <!-- with a ripple (e.g. the actions of a page toolbar) or without (the pills of the home page) -->
    @if (ripple()) {
      <button
        class="tod-pill-button"
        [class.tod-pill-button-active]="active()"
        [class.tod-pill-button-disabled]="disabled()"
        [disabled]="disabled()"
        [attr.aria-pressed]="toggle() ? active() : null"
        [todPopover]="title() || null"
        [style.background]="filledColor()"
        [style.border-color]="filledColor()"
        [style.color]="filledColor() ? activeTextColor() : null"
        (click)="onClick($event)"
        (keydown.enter)="$event.stopPropagation()"
        (keydown.space)="$event.stopPropagation()"
        pRipple
        type="button"
      >
        <ng-container *ngTemplateOutlet="content" />
      </button>
    } @else {
      <button
        class="tod-pill-button"
        [class.tod-pill-button-active]="active()"
        [class.tod-pill-button-disabled]="disabled()"
        [disabled]="disabled()"
        [attr.aria-pressed]="toggle() ? active() : null"
        [todPopover]="title() || null"
        [style.background]="filledColor()"
        [style.border-color]="filledColor()"
        [style.color]="filledColor() ? activeTextColor() : null"
        (click)="onClick($event)"
        (keydown.enter)="$event.stopPropagation()"
        (keydown.space)="$event.stopPropagation()"
        type="button"
      >
        <ng-container *ngTemplateOutlet="content" />
      </button>
    }
  `,
})
export class PillButtonComponent {
  readonly label = input.required<string>();
  // a pi class: 'pi-arrow-down'
  readonly icon = input<string | undefined>(undefined);
  // a pi class before the label (e.g. the icon of an action: 'pi-copy'); icon is the one after it (e.g. a chevron)
  readonly leadingIcon = input<string | undefined>(undefined);
  // any css color
  readonly dotColor = input<string | undefined>(undefined);
  readonly title = input<string>('');
  // a button that is on or off
  readonly toggle = input<boolean>(false);
  readonly active = input<boolean>(false);
  readonly disabled = input<boolean>(false);
  // the ripple of a click (Optimus), e.g. on the actions of a page toolbar
  readonly ripple = input<boolean>(false);
  // the color of the pill while it is active (any css color, e.g. the severity), and the text on it; without it the active
  // pill has the tint of the theme
  readonly activeColor = input<string | undefined>(undefined);
  readonly activeTextColor = input<string | undefined>(undefined);

  // the click (e.g. for a popover or a menu to open under the pill)
  readonly pressed = output<MouseEvent>();

  // the fill, while the pill is on and has a color of its own
  protected readonly filledColor = computed(() => (this.active() ? this.activeColor() || null : null));

  protected onClick(event: MouseEvent): void {
    event.stopPropagation();
    this.pressed.emit(event);
  }
}
