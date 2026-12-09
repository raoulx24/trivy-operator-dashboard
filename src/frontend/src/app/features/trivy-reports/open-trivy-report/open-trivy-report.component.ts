import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';

@Component({
  selector: 'app-open-trivy-report',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: '',
})
export class OpenTrivyReportComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  ngOnInit(): void {
    const target = this.route.snapshot.queryParamMap.get('page');

    const allowedTargets = new Set([
      'config-audit-reports',
      'exposed-secret-reports',
      // not a Trivy report page: the image updates of a digest (the page filters on it)
      'image-updates',
      'sbom-reports',
      'vulnerability-reports',
      'vulnerability-reports-history',
    ]);

    if (!target || !allowedTargets.has(target)) {
      this.router.navigate(['']);
      return;
    }

    const state: Record<string, unknown> = {};

    for (const key of this.route.snapshot.queryParamMap.keys) {
      if (key !== 'page') {
        state[key] = this.route.snapshot.queryParamMap.get(key);
      }
    }

    this.router.navigate(['/', target], {
      state,
      replaceUrl: true,
    });
  }
}
