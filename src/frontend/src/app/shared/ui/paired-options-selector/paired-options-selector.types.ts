export interface PairedOptionsDto {
  uid: string;
  firstOption: string;
  secondOption: string;
  // shown next to secondOption in the list only (not in the selected value); also searched by the filter
  secondOptionDetail?: string;
  group?: string;
  icon?: string;
}
