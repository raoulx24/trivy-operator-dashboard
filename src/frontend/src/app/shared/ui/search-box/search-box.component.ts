import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, linkedSignal, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { IconFieldModule } from '@openng/optimus-ui/iconfield';
import { InputIconModule } from '@openng/optimus-ui/inputicon';
import { InputTextModule } from '@openng/optimus-ui/inputtext';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';

// A search box (a pill with a search icon): the typed text is applied (value) after a short pause, or at once on Enter;
// Esc with a text clears it and stops there (a dialog around it stays open), Esc on an empty box goes on (closes it).
// The caption (a <label for="inputId">) and the width (a class on app-search-box) are the host's.
@Component({
  selector: 'app-search-box',
  standalone: true,
  imports: [PopoverDirective, FormsModule, IconFieldModule, InputIconModule, InputTextModule],
  templateUrl: './search-box.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // title="..." on <app-search-box> is the input below; without this it stays a native attribute too (a second tooltip)
  host: { '[attr.title]': 'null' },
})
export class SearchBoxComponent {
  // the applied search, trimmed; set from outside, the box shows it
  value = model<string>('');
  placeholder = input<string>('Search…');
  // the tooltip of the box: what the search looks in
  title = input<string>('');
  // the pause after the typing before the text is applied
  debounceMs = input<number>(250);
  disabled = input<boolean>(false);
  // the id of the input, for a <label for> of the host (unique on the page)
  inputId = input<string | undefined>(undefined);

  // the text in the box; follows the value when it is set from outside
  protected readonly text = linkedSignal(() => this.value());
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  protected onInput(text: string) {
    this.text.set(text);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.value.set(text.trim()), this.debounceMs());
  }

  protected onEnter() {
    clearTimeout(this.timer);
    this.value.set(this.text().trim());
  }

  // the × of the box
  protected clear() {
    clearTimeout(this.timer);
    this.text.set('');
    this.value.set('');
  }

  protected onEscape(event: Event) {
    if (!this.text() && !this.value()) return;

    event.stopPropagation();
    clearTimeout(this.timer);
    this.text.set('');
    this.value.set('');
  }
}
