import { DialogModule } from 'primeng/dialog';
import { GenericReportsCompareComponent } from '../generic-reports-compare/generic-reports-compare.component';
import { TrivyTableColumn } from '../trivy-table/trivy-table.types';
import { Component, input, model, output } from '@angular/core';
import { TrivyReportComparable, TrivyReportComparableDetail } from '@shared/abstracts/types/trivy-report';
import { PairedOptionsDto } from '../paired-options-selector/paired-options-selector.types';

@Component({
  selector: 'app-trivy-reports-compare-dialog',
  standalone: true,
  imports: [
    DialogModule,
    GenericReportsCompareComponent,
  ],
  templateUrl: './trivy-reports-compare-dialog.component.html',
})
export class TrivyReportsCompareDialogComponent {
  isVisible = model(false);

  readonly comparedTableColumns = input<TrivyTableColumn[]>([]);
  readonly reportsName = input<string>('');
  readonly namespacePlaceholder = input<string>('');
  readonly imagePlaceholder = input<string>('');
  readonly dataDtos = input<TrivyReportComparable<TrivyReportComparableDetail>[]>([]);
  readonly firstSelectedTrivyReportId = input<string | undefined>();
  readonly secondSelectedTrivyReportId = input<string | undefined>();
  readonly namespacedImageDtos = input<PairedOptionsDto[] | undefined>();
  readonly firstSelectorLonger = input<boolean>(false);
  readonly walkingIsEnabled = input<boolean>(false);

  // fetch on demand: the selectors list minimal dtos, the host fetches the selected ones (see GenericReportsCompare)
  readonly isDependantOnExternalData = input<boolean>(false);
  readonly firstSelectedDto = input<TrivyReportComparable<TrivyReportComparableDetail> | undefined>();
  readonly secondSelectedDto = input<TrivyReportComparable<TrivyReportComparableDetail> | undefined>();
  readonly fixedFirstLabel = input<string | undefined>();

  readonly firstDtoRequested = output<string>();
  readonly secondDtoRequested = output<string>();
}
