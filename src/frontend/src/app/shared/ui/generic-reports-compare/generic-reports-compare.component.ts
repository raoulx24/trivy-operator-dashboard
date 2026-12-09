import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';

import { FormsModule } from '@angular/forms';
import { PersistenceService } from '@core/persistence/persistence.service';
import { ToggleSwitchModule } from '@openng/optimus-ui/toggleswitch';
import { TrivyReportComparable, TrivyReportComparableDetail } from '@shared/abstracts/types/trivy-report';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { CompareSearchSpec, ReportSearchUtils } from '@shared/utils/report-search.utils';
import { StringUtils } from '@shared/utils/string.utils';
import { PairedOptionsSelectorComponent } from '../paired-options-selector/paired-options-selector.component';
import { PairedOptionsDto } from '../paired-options-selector/paired-options-selector.types';
import { PillButtonComponent } from '../pill-button/pill-button.component';
import { SearchBoxComponent } from '../search-box/search-box.component';
import { TrivyTableComponent } from '../trivy-table/trivy-table.component';
import { TrivyTableColumn } from '../trivy-table/trivy-table.types';
import { ComparableWorkingItem, TrivyReportCompareService } from './trivy-report-compare.service';

type TrivyReportDetailComparedDto = TrivyReportComparableDetail & {
  first?: boolean;
  second?: boolean;
  modified?: boolean;
};

@Component({
  selector: 'app-generic-reports-compare',
  imports: [
    PopoverDirective,
    PairedOptionsSelectorComponent,
    PillButtonComponent,
    TrivyTableComponent,
    ToggleSwitchModule,
    FormsModule,
    SearchBoxComponent,
  ],
  templateUrl: './generic-reports-compare.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './generic-reports-compare.component.scss',
})
export class GenericReportsCompareComponent<
  TTrivyReportComparableDto extends TrivyReportComparable<TTrivyReportDetailComparableDto>,
  TTrivyReportDetailComparableDto extends TrivyReportComparableDetail,
> {
  dataDtos = input.required<TTrivyReportComparableDto[] | undefined>();
  comparedTableColumns = input.required<TrivyTableColumn[]>();
  namespacedImageDtos = input.required<PairedOptionsDto[] | undefined>();
  walkingIsEnabled = input<boolean>(false);

  firstSelectedTrivyReportId = model<string | undefined>();
  secondSelectedTrivyReportId = model<string | undefined>();

  // set: the bar has a search box, looking in the texts of the spec (some of the columns shown); not persisted
  searchSpec = input<CompareSearchSpec<TTrivyReportDetailComparableDto> | undefined>(undefined);

  protected showOnlyModified = signal<boolean>(false);

  // the search applied (by the search box: after a pause in the typing, or at once on Enter)
  protected appliedSearch = signal<string>('');

  // all the compared rows; the switch of the modified rows and the search are applied by trivyReportDetailsCompared
  protected fullTrivyReportDetailsCompared = signal<TrivyReportDetailComparedDto[]>([]);

  compareIsCollapseAllVisible = input<boolean | undefined>(false);
  compareStateKey = input<string | undefined>(undefined);
  compareExtraClasses = input<string | undefined>(undefined);

  namespacePlaceholder = input<string>('Select namespace');
  imagePlaceholder = input<string>('Select image');

  // Indicates that dataDtos are just minimal for selection, but not for comparison
  isDependantOnExternalData = input<boolean>(false);
  firstSelectedDto = input<TTrivyReportComparableDto | undefined>();
  secondSelectedDto = input<TTrivyReportComparableDto | undefined>();

  firstSelectorLonger = input<boolean>(false);

  // set: the first side is fixed (e.g. a report from outside the list, like a scan on demand result) and shown as this
  // label instead of a selector; give it with firstSelectedDto and firstSelectedTrivyReportId = its uid
  fixedFirstLabel = input<string | undefined>(undefined);

  firstDtoRequested = output<string>();
  secondDtoRequested = output<string>();

  protected isWalkingEnabledInternal = computed(() => {
    return this.walkingIsEnabled() && !this.isDependantOnExternalData();
  });

  protected canWalkLeft = computed(() => this.canWalk('left'));
  protected canWalkRight = computed(() => this.canWalk('right'));

  protected trivyReportDetailsCompared = computed(() => {
    const rows = this.showOnlyModified()
      ? this.fullTrivyReportDetailsCompared().filter((x) => x.modified)
      : this.fullTrivyReportDetailsCompared();

    // the compared rows are the details of the dto type with the compare fields added
    const spec = this.searchSpec() as CompareSearchSpec<TrivyReportDetailComparedDto> | undefined;
    return ReportSearchUtils.filterCompared(rows, spec, this.appliedSearch());
  });

  // now reactive, no mirrors
  private _groupedFields: (keyof TTrivyReportDetailComparableDto)[] = [];

  private trivyReportCompareService = inject(TrivyReportCompareService);
  private readonly persistence = inject(PersistenceService);

  constructor() {
    // grouped fields react to column changes
    effect(() => {
      this._groupedFields = this.comparedTableColumns()
        .filter((col) => col.renderType.toLowerCase().includes('stacked'))
        .map((col) => col.field as keyof TTrivyReportDetailComparableDto);
    });

    // single effect orchestrating everything
    effect(() => {
      const isDep = this.isDependantOnExternalData();
      const data = this.dataDtos();
      const firstId = this.firstSelectedTrivyReportId();
      const secondId = this.secondSelectedTrivyReportId();
      const firstDto = this.firstSelectedDto();
      const secondDto = this.secondSelectedDto();

      if (isDep) {
        if (firstId && firstId !== firstDto?.uid) {
          this.firstDtoRequested.emit(firstId);
        }
        if (secondId && secondId !== secondDto?.uid) {
          this.secondDtoRequested.emit(secondId);
        }
      }

      let compared = this.trivyReportCompareService.compareReports({
        isDependantOnExternalData: isDep,
        dataDtos: data,
        firstSelectedTrivyReportId: firstId,
        secondSelectedTrivyReportId: secondId,
        firstSelectedDto: firstDto,
        secondSelectedDto: secondDto,
        groupedFields: this._groupedFields,
      });

      compared = this.postProcessComparedData(compared);

      this.fullTrivyReportDetailsCompared.set(compared);
    });

    effect(() => {
      const compareStateKey = this.compareStateKey();
      if (!compareStateKey) return;

      const showOnlyModified = this.showOnlyModified();
      const keyName = StringUtils.toCamelCase(`${compareStateKey}.Show Only Modified`);
      this.persistence.setBoolean(keyName, showOnlyModified);
    });
  }

  ngOnInit() {
    if (this.compareStateKey()) {
      const keyName = StringUtils.toCamelCase(`${this.compareStateKey()}.Show Only Modified`);
      this.showOnlyModified.set(this.persistence.getBoolean(keyName) ?? true);
    }
  }

  // -------------------------
  // walk methods
  // -------------------------

  walk(direction: 'left' | 'right') {
    const list = this.namespacedImageDtos();
    if (!list) return;

    const firstId = this.firstSelectedTrivyReportId();
    const secondId = this.secondSelectedTrivyReportId();
    if (!firstId || !secondId) return;

    const firstIndex = list.findIndex((x) => x.uid === firstId);
    const secondIndex = list.findIndex((x) => x.uid === secondId);

    // Template guarantees adjacency, so we don't validate it here.

    let newFirstIndex: number;
    let newSecondIndex: number;

    if (direction === 'left') {
      newFirstIndex = firstIndex - 1;
      newSecondIndex = firstIndex;
    } else {
      newFirstIndex = secondIndex;
      newSecondIndex = secondIndex + 1;
    }

    this.firstSelectedTrivyReportId.set(list[newFirstIndex].uid);
    this.secondSelectedTrivyReportId.set(list[newSecondIndex].uid);
  }

  private canWalk(direction: 'left' | 'right'): boolean {
    const list = this.namespacedImageDtos();
    if (!list) return false;

    const firstId = this.firstSelectedTrivyReportId();
    const secondId = this.secondSelectedTrivyReportId();
    if (!firstId || !secondId) return false;

    const firstIndex = list.findIndex((x) => x.uid === firstId);
    const secondIndex = list.findIndex((x) => x.uid === secondId);

    if (direction === 'left') {
      return firstIndex > 0;
    }

    return secondIndex < list.length - 1;
  }

  swapFirstAndSecond() {
    const first = this.firstSelectedTrivyReportId();
    const second = this.secondSelectedTrivyReportId();
    if (!first || !second) return;

    this.firstSelectedTrivyReportId.set(second);
    this.secondSelectedTrivyReportId.set(first);
  }

  private postProcessComparedData<TDetail extends TrivyReportComparableDetail>(
    compared: ComparableWorkingItem<TDetail>[],
  ): ComparableWorkingItem<TDetail>[] {
    const severityFields = this.comparedTableColumns()
      .filter((col) => col.renderType === 'severityStackedBadge')
      .map((col) => col.field as string);

    if (severityFields.length === 0) return compared;

    return compared.map((row) => {
      const clone = { ...row };
      const rowAny = clone as Record<string, any>;

      for (const field of severityFields) {
        const raw = rowAny[field];
        if (typeof raw !== 'string') continue;

        const parts = raw.split('|');

        if (parts.length === 1) {
          rowAny[field] = `${parts[0]}|9`;
        }
        if (parts.length === 2 && parts[0] === 'N/A') {
          rowAny[field] = `8|${parts[1]}`;
        }
        if (parts.length === 2 && parts[1] === 'N/A') {
          rowAny[field] = `${parts[0]}|8`;
        }
      }

      return clone;
    });
  }
}
