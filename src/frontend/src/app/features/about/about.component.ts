import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, OnInit, signal } from '@angular/core';

import { CardModule } from '@openng/optimus-ui/card';
import { PanelModule } from '@openng/optimus-ui/panel';
import { TagModule } from '@openng/optimus-ui/tag';
import { MarkdownModule, provideMarkdown } from 'ngx-markdown';

import { AppVersion } from '@api/models/app-version';
import { ReleaseDto } from '@api/models/release-dto';
import { AppVersionsService } from '@api/services/app-versions.service';
import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { AppLogoComponent } from '@shared/ui/app-logo/app-logo.component';
import { AppWordmarkComponent } from '@shared/ui/app-wordmark/app-wordmark.component';
import { VersionUtils } from '@shared/utils/version.utils';
import { AboutCredits } from './about.types';

import { findNavEntry } from '@core/layout/nav-menu/nav-menu.items';
import { injectLogger } from '@core/logging/inject-logger';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';

export interface BackendFeature {
  feature: string;
  enabled: boolean;
}

// a report the about page lists as supported: its label, and the route of its page (the menu entry gives the icon)
export interface ReportFeature {
  label: string;
  route: string;
  icon: string;
}

const reportFeature = (label: string, route: string): ReportFeature => ({
  label,
  route,
  icon: findNavEntry(route)?.icon ?? '',
});

@Component({
  selector: 'app-about',
  standalone: true,
  imports: [
    AppLogoComponent,
    AppWordmarkComponent,
    CommonModule,
    MarkdownModule,
    CardModule,
    PanelModule,
    TagModule,
    IconComponent,
    PopoverDirective,
  ],
  providers: [provideMarkdown()],
  templateUrl: './about.component.html',
  styleUrl: './about.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AboutComponent implements OnInit {
  releaseNotes = signal<ReleaseDto[]>([]);
  currentVersion = signal<AppVersion | undefined>(undefined);
  latestVersion = signal<string | undefined>(undefined);
  newVersionAvailable = signal<boolean>(false);
  // the Version Info cards (with the cube on them) hovered: the cube's shield out
  protected readonly versionInfoHovered = signal(false);
  experimentalVersion = signal<boolean>(false);
  // the installed version as the releases are named (1.9.0, 2.0.0-beta.1): the informational version (the SemVer the build
  // was given) without its build metadata (+commit); the file version has four parts (1.9.0.0), unlike the release tags
  installedVersion = computed(() => {
    const version = this.currentVersion();
    if (!version) return undefined;
    return version.informationalVersion?.split('+')[0] || version.fileVersion;
  });
  backendFeatures = signal<BackendFeature[]>([]);

  clusterFeatures: ReportFeature[] = [
    reportFeature('Compliance', 'cluster-compliance-reports'),
    reportFeature('Config Audit', 'cluster-config-audit-reports'),
    reportFeature('Infra Assessment', 'cluster-infra-assessment-reports'),
    reportFeature('RBAC Assessment', 'cluster-rbac-assessment-reports'),
    reportFeature('SBOM', 'cluster-sbom-reports'),
    reportFeature('Vulnerability', 'cluster-vulnerability-reports'),
  ];
  namespacedFeatures: ReportFeature[] = [
    reportFeature('Config Audit', 'config-audit-reports'),
    reportFeature('Infra Assessment', 'infra-assessment-reports'),
    reportFeature('Exposed Secret', 'exposed-secret-reports'),
    reportFeature('RBAC Assessment', 'rbac-assessment-reports'),
    reportFeature('SBOM', 'sbom-reports'),
    reportFeature('Vulnerability', 'vulnerability-reports'),
  ];

  credits: AboutCredits[] = [
    {
      name: 'Trivy Operator',
      imgSrc: 'assets/trivy-operator-logo.png',
      imgAlt: 'Trivy Operator Logo',
      imgExtraStyle: 'filter: invert(1)',
      homeUrl: 'https://trivy.dev/latest/',
      gitUrl: 'https://github.com/aquasecurity/trivy-operator',
      docsUrl: 'https://aquasecurity.github.io/trivy-operator/latest/',
    },
    {
      name: '.NET',
      imgSrc: 'assets/dotnet.png',
      imgAlt: '.NET Logo',
      homeUrl: 'https://dotnet.microsoft.com/en-us/',
      gitUrl: 'https://github.com/dotnet/core',
      docsUrl: 'https://learn.microsoft.com/en-us/dotnet/',
    },
    {
      name: 'Angular',
      imgSrc: 'assets/angular-js.png',
      imgAlt: 'Angular Logo',
      homeUrl: 'https://angular.dev/',
      gitUrl: 'https://github.com/angular/angular',
      docsUrl: 'https://angular.dev/overview',
    },
    {
      name: 'Optimus UI',
      imgSrc: 'assets/optimus-logo.svg',
      imgAlt: 'Optimus UI Logo',
      homeUrl: 'https://optimus.openng.org/',
      gitUrl: 'https://github.com/openng-org/optimus-ui',
      docsUrl: 'https://optimus.openng.org/installation',
    },
    {
      name: 'Tailwind CSS',
      imgSrc: 'assets/tailwind.png',
      imgAlt: 'Tailwind CSS Logo',
      homeUrl: 'https://tailwindcss.com/',
      gitUrl: 'https://github.com/tailwindlabs/tailwindcss',
      docsUrl: 'https://tailwindcss.com/docs/installation/using-vite',
    },
    {
      name: 'Open Telemetry',
      imgSrc: 'assets/opentelemetry.png',
      imgAlt: 'OpenTelemetry Logo',
      homeUrl: 'https://opentelemetry.io/',
      gitUrl: 'https://github.com/open-telemetry',
      docsUrl: 'https://opentelemetry.io/docs/',
    },
  ];

  private readonly log = injectLogger('About');
  private readonly appVersionsService = inject(AppVersionsService);
  private readonly mainAppInitService = inject(MainAppInitService);
  private readonly newTab = inject(NewTabNavigationService);

  // the report opens in a new tab: this page stays as it is
  openReport(route: string): void {
    this.newTab.open([`/${route}`]);
  }

  constructor() {
    effect(() => {
      const backendSettings = this.mainAppInitService.backendSettingsDto();

      const newFeatures: BackendFeature[] = [];
      newFeatures.push({ feature: 'Use Default Context', enabled: backendSettings.isDefaultContextUsed });
      newFeatures.push({ feature: 'Static Namespace List', enabled: backendSettings.isNamespaceListUsed });
      newFeatures.push({ feature: 'Custom kube.config', enabled: backendSettings.isKubeConfigUsed });
      newFeatures.push({ feature: 'Alternative Storage', enabled: backendSettings.isFileRepositoryUsed });

      this.backendFeatures.set(newFeatures);
    });
  }

  ngOnInit() {
    this.getReleaseNotesDtos();
  }

  getReleaseNotesDtos() {
    this.appVersionsService.getGitHubVersions().subscribe({
      next: (res) => this.onReleaseNoteDtos(res),
      error: (err) => this.log.error('Failed to load release notes.', { error: err, toast: false }),
    });
    this.appVersionsService.getCurrentVersion().subscribe({
      next: (res) => this.onCurrentVersion(res),
      error: (err) => this.log.error('Failed to load current version.', { error: err, toast: false }),
    });
  }

  private onReleaseNoteDtos(data: ReleaseDto[]) {
    this.releaseNotes.set(
      data.sort((a, b) => VersionUtils.parseVersion(b.tagName ?? '') - VersionUtils.parseVersion(a.tagName ?? '')),
    );
    this.latestVersion.set(data.find((x) => x.isLatest)?.tagName?.replace('v', ''));
    this.checkNewVersionAvailable();
  }

  private onCurrentVersion(data: AppVersion) {
    this.currentVersion.set(data);
    this.checkNewVersionAvailable();
  }

  private checkNewVersionAvailable() {
    const localCurrentVersion = this.currentVersion();
    const localReleaseNotes = this.releaseNotes();

    if (!localCurrentVersion || !localReleaseNotes || !localReleaseNotes[0]) {
      return;
    }

    const parsedCurrentVersion = VersionUtils.parseVersion(localCurrentVersion.fileVersion ?? '0.0');
    const parsedLastVersion = VersionUtils.parseVersion(localReleaseNotes[0].tagName ?? '0.0');

    this.newVersionAvailable.set(parsedLastVersion - parsedCurrentVersion > 0);
    this.experimentalVersion.set(parsedLastVersion - parsedCurrentVersion < 0);
  }
}
