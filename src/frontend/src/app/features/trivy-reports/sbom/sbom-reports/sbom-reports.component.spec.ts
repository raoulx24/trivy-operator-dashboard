import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';

import { provideHttpClient } from '@angular/common/http';
import { SbomReportImageDto } from '@api/models/sbom-report-image-dto';
import { SbomReportImageMinimalDto } from '@api/models/sbom-report-image-minimal-dto';
import { SbomReportService } from '@api/services/sbom-report.service';
import { LOG_SINKS } from '@core/logging/log-sink';
import { CurrentPageService } from '@core/services/current-page.service';
import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { KubernetesContextStateService } from '@core/state/kubernetes-context-state.service';
import { RecordingLogSink } from '../../../../../testing/recording-log-sink';
import { SbomReportsComponent } from './sbom-reports.component';

const image = (name: string) => ({ uid: name, digest: `sha256:${name}` }) as SbomReportImageMinimalDto;
const sbom = (name: string) =>
  ({ uid: name, digest: `sha256:${name}`, resources: [] }) as unknown as SbomReportImageDto;

// the class only, without its template
describe('SbomReportsComponent', () => {
  let lists: Subject<SbomReportImageMinimalDto[]>[];
  let sboms: Record<string, Subject<SbomReportImageDto>>;
  let page: SbomReportsComponent;

  beforeEach(() => {
    history.replaceState({ navigationId: 1 }, '');
    lists = [];
    sboms = {};
    const service = {
      getSbomReportImageMinimalDtos: () => {
        lists.push(new Subject());
        return lists.at(-1);
      },
      getSbomReportImageDtoByDigest: ({ digest }: { digest: string }) => (sboms[digest] = new Subject()),
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        { provide: SbomReportService, useValue: service },
        { provide: LOG_SINKS, useClass: RecordingLogSink, multi: true },
        { provide: CurrentPageService, useValue: { title: () => 'SBOM' } },
        { provide: NewTabNavigationService, useValue: {} },
        { provide: KubernetesContextStateService, useValue: { selectedContext: signal('dev') } },
      ],
    });
    page = TestBed.runInInjectionContext(() => new SbomReportsComponent());
    page.ngOnInit();
  });

  it('shows the SBOM of the last chosen image, whichever answer comes last', () => {
    lists[0].next([image('nginx'), image('redis')]);
    page.onSelectedImageIdChange('nginx');
    page.onSelectedImageIdChange('redis');

    sboms['sha256:redis'].next(sbom('redis'));
    sboms['sha256:nginx'].next(sbom('nginx'));

    expect(page.fullSbomDataDto?.uid).toBe('redis');
  });

  it('lists the images of the last request, whichever answer comes last', () => {
    page.onRefreshRequestedChange();
    lists[1].next([image('new')]);
    lists[0].next([image('old')]);

    expect(page['dataDtos'].map((x) => x.uid)).toEqual(['new']);
  });
});
