// for a page or widget that reacts to Esc on the document: whether the key was for something else, as a dialog, a popup
// or a menu is open (it closes that one only), or another handler took it
export function isEscapeTaken(event: Event): boolean {
  return (
    event.defaultPrevented ||
    document.querySelector('.p-dialog-mask, .p-overlay, .p-select-overlay, .p-menu-overlay, [role="dialog"]') !== null
  );
}
