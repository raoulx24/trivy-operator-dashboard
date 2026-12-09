import { ChangeDetectionStrategy, Component, input, model, output } from '@angular/core';
import { DialogModule } from '@openng/optimus-ui/dialog';
import { TrivyReportComparable, TrivyReportComparableDetail } from '@shared/abstracts/types/trivy-report';
import { CompareSearchSpec } from '@shared/utils/report-search.utils';
import { GenericReportsCompareComponent } from '../generic-reports-compare/generic-reports-compare.component';
import { PairedOptionsDto } from '../paired-options-selector/paired-options-selector.types';
import { TrivyTableColumn } from '../trivy-table/trivy-table.types';

@Component({
  selector: 'app-trivy-reports-compare-dialog',
  standalone: true,
  imports: [
    DialogModule,
    GenericReportsCompareComponent,
  ],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl: './trivy-reports-compare-dialog.component.html',
})
export class TrivyReportsCompareDialogComponent {
  isVisible = model(false);

  readonly comparedTableColumns = input<TrivyTableColumn[]>([]);
  readonly reportsName = input<string>('');
  // the captions of the two selectors (were fixed in the template; the defaults are those)
  readonly namespacePlaceholder = input<string>('Select namespace');
  readonly imagePlaceholder = input<string>('Select image');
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
  // the search of the compare (no spec, no search box); any: the dialog is not generic in the detail type
  readonly compareSearchSpec = input<CompareSearchSpec<any> | undefined>();

  readonly firstDtoRequested = output<string>();
  readonly secondDtoRequested = output<string>();
}
