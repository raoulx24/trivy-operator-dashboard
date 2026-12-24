import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { MarkdownComponent, provideMarkdown } from 'ngx-markdown';
import { Subscription } from 'rxjs';

import { ButtonModule } from '@openng/optimus-ui/button';
import { MessageModule } from '@openng/optimus-ui/message';
import { TagModule } from '@openng/optimus-ui/tag';

import { AdvisoryDetailsDto } from '@api/models/advisory-details-dto';
import { ProblemDetails } from '@api/models/problem-details';
import { AdvisoryDetailsService } from '@api/services/advisory-details.service';

import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { cveDetailsReferenceColumns, CveDetailsReferenceRow } from '@shared/ui/cve-record/cve-record.constants';
import { CvssExplanation, CvssExplanationService } from '@shared/ui/cvss-vector-details/cvss-explanation.service';
import {
  cvssMetricColumns,
  CvssVectorDetailsComponent,
} from '@shared/ui/cvss-vector-details/cvss-vector-details.component';
import { PublicRecordSkeletonComponent } from '@shared/ui/public-record-skeleton/public-record-skeleton.component';
import { ScrollerComponent } from '@shared/ui/scroller/scroller.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { cvssVersion, cweUrl, vulnerabilityPageUrl } from '@shared/utils/public-record.utils';

type AdvisoryDetailsProblem = { severity: 'info' | 'warn' | 'error'; title: string; detail?: string };

// one severity row: the CVSS version (or the type, for the others - e.g. Ubuntu) and the vector (or the value);
// explanation - only for a CVSS vector
type AdvisorySeverityRow = { label: string; vector: string; explanation?: CvssExplanation };

// the public record of one vulnerability id that is not a CVE (GHSA, GO, DLA...), from OSV.dev: loaded when the
// component is created and when the id changes, so the host creates it only when it is to be seen
// the backend answers 200 (Ok, or Error - e.g. busy), 400 (not an advisory id) or 404 (not in the reports / unknown to
// OSV.dev / a Debian TEMP- id)
// no score is shown for the vectors - OSV.dev gives only the vector (explained, as in app-cve-record); the severity is
// the one the source states, if any
@Component({
  selector: 'app-advisory-record',
  standalone: true,
  imports: [
    ButtonModule,
    CvssVectorDetailsComponent,
    DatePipe,
    MarkdownComponent,
    MessageModule,
    PublicRecordSkeletonComponent,
    NgTemplateOutlet,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    TagModule,
    ScrollerComponent,
    TrivyTableComponent,
  ],
  // the description is markdown (CommonMark, per the OSV schema), sanitized by Angular (the default of provideMarkdown)
  providers: [provideMarkdown()],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl: './advisory-record.component.html',
})
export class AdvisoryRecordComponent {
  readonly vulnerabilityId = input.required<string>();

  private readonly advisoryDetailsService = inject(AdvisoryDetailsService);
  private readonly cvssExplanationService = inject(CvssExplanationService);

  protected readonly referenceColumns: TrivyTableColumn[] = [...cveDetailsReferenceColumns];

  protected readonly isLoading = signal(false);
  protected readonly advisory = signal<AdvisoryDetailsDto | undefined>(undefined);
  protected readonly problem = signal<AdvisoryDetailsProblem | undefined>(undefined);

  protected readonly osvUrl = computed(() => vulnerabilityPageUrl(this.vulnerabilityId()));

  protected readonly severityRows = computed<AdvisorySeverityRow[]>(() =>
    (this.advisory()?.severities ?? []).map((x) => {
      const version = cvssVersion(x.type, x.vector);

      return version
        ? {
            label: `v${version}`,
            vector: x.vector,
            explanation: this.cvssExplanationService.explain(x.vector, version),
          }
        : { label: x.type, vector: x.vector };
    }),
  );
  // the metric columns of all the CVSS vectors, so the (?) sit at the same x in every one of them
  protected readonly cvssMetricColumns = computed(() =>
    cvssMetricColumns(this.severityRows().flatMap((x) => (x.explanation ? [x.explanation] : []))),
  );
  // indexes of the severity rows whose vector explanation is open
  protected readonly expandedIndexes = signal<ReadonlySet<number>>(new Set());

  protected readonly referenceRows = computed<CveDetailsReferenceRow[]>(() =>
    (this.advisory()?.references ?? []).map((x) => ({ url: x.url, tags: x.tags.join(',') })),
  );

  private subscription?: Subscription;
  private countdownTimer?: ReturnType<typeof setInterval>;
  // seconds left until the automatic retry; undefined when none is pending
  protected readonly retryCountdown = signal<number | undefined>(undefined);

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.subscription?.unsubscribe();
      this.stopCountdown();
    });

    // an Ok answer is cached by the backend, so loading it again is cheap
    effect(() => {
      const id = this.vulnerabilityId();
      untracked(() => this.load(id));
    });
  }

  protected toggle(index: number) {
    this.expandedIndexes.update((x) => {
      const next = new Set(x);

      if (!next.delete(index)) {
        next.add(index);
      }

      return next;
    });
  }

  protected reload() {
    this.load(this.vulnerabilityId());
  }

  // the links of the description open in a new tab: in place they would leave the dashboard; only http(s) ones
  protected onDescriptionClick(event: MouseEvent) {
    const anchor = (event.target as HTMLElement | null)?.closest('a[href]') as HTMLAnchorElement | null;

    if (!anchor) {
      return;
    }

    event.preventDefault();

    if (/^https?:/i.test(anchor.href)) {
      window.open(anchor.href, '_blank', 'noopener,noreferrer');
    }
  }

  protected cweUrl(weakness: string): string | undefined {
    return cweUrl(weakness);
  }

  // CVE.org for a CVE, OSV.dev for the others
  protected pageUrl(id: string): string {
    return vulnerabilityPageUrl(id);
  }

  private load(id: string) {
    this.subscription?.unsubscribe();
    this.stopCountdown();
    this.isLoading.set(true);
    this.advisory.set(undefined);
    this.problem.set(undefined);
    this.expandedIndexes.set(new Set());

    this.subscription = this.advisoryDetailsService.getAdvisoryDetailsById({ id }).subscribe({
      next: (dto) => this.onLoaded(dto),
      error: (error: unknown) => this.onError(error),
    });
  }

  private onLoaded(dto: AdvisoryDetailsDto) {
    this.isLoading.set(false);

    if (dto.status === 'Ok') {
      this.advisory.set(dto);
      // every CVSS vector starts expanded (its chart and metrics); the chevrons collapse them
      this.expandedIndexes.set(new Set(this.severityRows().flatMap((x, index) => (x.explanation ? [index] : []))));
      return;
    }

    // the backend says when to retry inside the message ("... retry in 12s"): shown as a countdown, then retried
    const message = dto.errorMessage ?? undefined;
    const match = message ? /[\s-]*retry in (\d+)s/i.exec(message) : null;

    this.problem.set({
      severity: 'warn',
      title: 'Advisory details could not be fetched',
      detail: (match ? message?.replace(match[0], '') : message)?.trim() || undefined,
    });

    if (match) {
      this.startCountdown(Number(match[1]));
    }
  }

  private startCountdown(seconds: number) {
    this.stopCountdown();
    this.retryCountdown.set(Math.max(seconds, 1));

    this.countdownTimer = setInterval(() => {
      const left = (this.retryCountdown() ?? 0) - 1;

      if (left <= 0) {
        this.stopCountdown();
        this.reload();
      } else {
        this.retryCountdown.set(left);
      }
    }, 1000);
  }

  private stopCountdown() {
    if (this.countdownTimer) {
      clearInterval(this.countdownTimer);
      this.countdownTimer = undefined;
    }

    this.retryCountdown.set(undefined);
  }

  private onError(error: unknown) {
    this.isLoading.set(false);

    const status = error instanceof HttpErrorResponse ? error.status : 0;
    const details = error instanceof HttpErrorResponse ? (error.error as ProblemDetails | null) : null;

    this.problem.set({
      severity: status === 404 ? 'info' : status === 400 ? 'warn' : 'error',
      title: details?.title ?? (status === 0 ? 'The backend could not be reached' : `Request failed (${status})`),
      detail: details?.detail ?? undefined,
    });
  }
}
