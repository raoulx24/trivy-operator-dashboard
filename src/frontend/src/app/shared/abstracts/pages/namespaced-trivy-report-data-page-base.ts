import { signal } from '@angular/core';
import { PairedOptionsDto } from '@shared/ui/paired-options-selector/paired-options-selector.types';
import {
  HasNamespace,
  NamespacedAggregateTrivyReport,
  NamespacedResourceTrivyReport,
  TrivyReport,
  TrivyReportDetail,
} from '../types/trivy-report';
import { DataPageBase } from './data-page-base';
import { TrivyReportMasterDetailDataPageBase } from './trivy-report-data-page-base';

export abstract class NamespacedDataPageBase<TData extends HasNamespace> extends DataPageBase<TData> {
  protected activeNamespaces: string[] = [];

  protected override onGetDataDtos(dtos: TData[]): void {
    this.activeNamespaces = Array.from(new Set(dtos.map((dto) => dto.resourceNamespace))).sort();

    super.onGetDataDtos(dtos);
  }
}

export abstract class NamespacedTrivyReportDataPageBase<
  TTrivyReport extends TrivyReport<TTrivyReportDetail>,
  TTrivyReportDetail extends TrivyReportDetail,
> extends TrivyReportMasterDetailDataPageBase<TTrivyReport, TTrivyReportDetail> {
  protected activeNamespaces: string[] = [];
}

export abstract class NamespacedResourceTrivyReportDataPageBase<
  TTrivyReport extends NamespacedResourceTrivyReport<TTrivyReportDetail>,
  TTrivyReportDetail extends TrivyReportDetail,
> extends NamespacedTrivyReportDataPageBase<TTrivyReport, TTrivyReportDetail> {
  protected override onGetDataDtos(dtos: TTrivyReport[]): void {
    this.activeNamespaces = Array.from(new Set(dtos.map((dto) => dto.resourceNamespace))).sort();

    super.onGetDataDtos(dtos);
  }

  protected override prepareCompareDataDtos(): PairedOptionsDto[] {
    return this.dataDtos
      .filter((tr) => this.hasSeverities(tr))
      .map((tr) => ({
        uid: tr.uid ?? '',
        firstOption: tr.resourceNamespace ?? '',
        secondOption: tr.resourceName,
      }));
  }
}

export abstract class NamespacedAggregateTrivyReportDataPageBase<
  TTrivyReport extends NamespacedAggregateTrivyReport<TTrivyReportDetail>,
  TTrivyReportDetail extends TrivyReportDetail,
  TExtendedDataDto extends TTrivyReport = TTrivyReport,
> extends NamespacedTrivyReportDataPageBase<TTrivyReport, TTrivyReportDetail> {
  protected viewDataDtos: TExtendedDataDto[] = [];
  protected singleSelectDataDto?: TTrivyReport;

  protected isDependencyTreeViewVisible = signal<boolean>(false);

  // the image the page was opened for: selected when it comes, until the user chooses (onMainTableSelectedRowChanged)
  private queryDigest?: string;

  protected override initialize(): void {
    const state = history.state;
    this.queryDigest = state.digest;

    super.initialize();
  }

  protected override onGetDataDtos(dtos: TTrivyReport[]): void {
    this.activeNamespaces = Array.from(new Set(dtos.flatMap((dto) => dto.namespaceNames))).sort();

    this.viewDataDtos = dtos.map((dto) => this.prepareViewDataDtos(dto));

    super.onGetDataDtos(dtos);

    const queryDto = this.queryDigest ? dtos.find((x) => x.digest === this.queryDigest) : undefined;
    if (queryDto) {
      this.singleSelectDataDto = queryDto;
      // programmatic preselection does not go through onMainTableSelectedRowChanged,
      // but "Compare with..." and "Image overview" read selectedTrivyReportDto
      this.selectedTrivyReportDto = queryDto;
    }

    // we do not need to keep the original dataDtos since we have viewDataDtos, so we can clear it to save memory
    this.dataDtos = [];
  }

  // the search runs on the view dtos (the dtos are cleared once loaded)
  protected override searchSource(): TTrivyReport[] {
    return this.viewDataDtos;
  }

  protected override onMainTableSelectedRowChanged(event: TTrivyReport | null) {
    super.onMainTableSelectedRowChanged(event);

    this.singleSelectDataDto = event ?? undefined;
    this.queryDigest = undefined;
  }

  protected override onMainTableMultiHeaderActionRequested(event: string) {
    switch (event) {
      case 'Image overview':
        this.goToDependencyTree();
        break;

      default:
        super.onMainTableMultiHeaderActionRequested(event);
        break;
    }
  }

  protected goToDependencyTree() {
    if (this.selectedTrivyReportDto?.digest) {
      this.isDependencyTreeViewVisible.set(true);
    }
  }

  protected override prepareCompareDataDtos(): PairedOptionsDto[] {
    return this.viewDataDtos
      .filter((tr) => this.hasSeverities(tr))
      .flatMap((tr) =>
        tr.namespaceNames.map((namespaceName) => ({
          uid: tr.uid ?? '',
          firstOption: namespaceName,
          secondOption: tr.lastImageNameAndTag,
        })),
      );
  }

  protected abstract prepareViewDataDtos(dto: TTrivyReport): TExtendedDataDto;
}
