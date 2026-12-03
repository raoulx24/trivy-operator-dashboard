import { Routes } from '@angular/router';

export const trivyReportsRoutes: Routes = [
  {
    path: 'config-audit-reports',
    loadComponent: () =>
      import('./config-audit/config-audit-reports/config-audit-reports.component').then(
        (m) => m.ConfigAuditReportsComponent,
      ),
    data: { title: 'Config Audit Reports' },
  },
  {
    path: 'config-audit-reports-detailed',
    loadComponent: () =>
      import('./config-audit/config-audit-reports-detailed/config-audit-reports-detailed.component').then(
        (m) => m.ConfigAuditReportsDetailedComponent,
      ),
    data: { title: 'Config Audit Reports Detailed', titleLines: ['Config Audit', 'Detailed'] },
  },
  {
    path: 'exposed-secret-reports',
    loadComponent: () =>
      import('./exposed-secrets/exposed-secret-reports/exposed-secret-reports.component').then(
        (m) => m.ExposedSecretReportsComponent,
      ),
    data: { title: 'Exposed Secret Reports' },
  },
  {
    path: 'exposed-secret-reports-detailed',
    loadComponent: () =>
      import('./exposed-secrets/exposed-secret-reports-detailed/exposed-secret-reports-detailed.component').then(
        (m) => m.ExposedSecretReportsDetailedComponent,
      ),
    data: { title: 'Exposed Secret Reports Detailed', titleLines: ['Exposed Secret', 'Detailed'] },
  },
  {
    path: 'infra-assessment-reports',
    loadComponent: () =>
      import('./infra-assessment/infra-assessment-reports/infra-assessment-reports.component').then(
        (m) => m.InfraAssessmentReportsComponent,
      ),
    data: { title: 'Infra Assessment Reports' },
  },
  {
    path: 'infra-assessment-reports-detailed',
    loadComponent: () =>
      import('./infra-assessment/infra-assessment-reports-detailed/infra-assessment-reports-detailed.component').then(
        (m) => m.InfraAssessmentReportsDetailedComponent,
      ),
    data: { title: 'Infra Assessment Reports Detailed', titleLines: ['Infra Assessment', 'Detailed'] },
  },
  {
    path: 'rbac-assessment-reports',
    loadComponent: () =>
      import('./rbac-assessment/rbac-assessment-reports/rbac-assessment-reports.component').then(
        (m) => m.RbacAssessmentReportsComponent,
      ),
    data: { title: 'RBAC Assessment Reports' },
  },
  {
    path: 'rbac-assessment-reports-detailed',
    loadComponent: () =>
      import('./rbac-assessment/rbac-assessment-reports-detailed/rbac-assessment-reports-detailed.component').then(
        (m) => m.RbacAssessmentReportsDetailedComponent,
      ),
    data: { title: 'RBAC Assessment Reports Detailed', titleLines: ['RBAC Assessment', 'Detailed'] },
  },
  {
    path: 'sbom-reports',
    loadComponent: () =>
      import('./sbom/sbom-reports/sbom-reports.component').then((m) => m.SbomReportsComponent),
    data: { title: 'SBOM Reports' },
  },
  {
    path: 'sbom-reports-detailed',
    loadComponent: () =>
      import('./sbom/sbom-reports-detailed/sbom-reports-detailed.component').then(
        (m) => m.SbomReportsDetailedComponent,
      ),
    data: { title: 'SBOM Reports Detailed', titleLines: ['SBOM', 'Detailed'] },
  },
  {
    path: 'vulnerability-reports',
    loadComponent: () =>
      import('./vulnerability/vulnerability-reports/vulnerability-reports.component').then(
        (m) => m.VulnerabilityReportsComponent,
      ),
    data: { title: 'Vulnerability Reports' },
  },
  {
    path: 'vulnerability-reports-detailed',
    loadComponent: () =>
      import('./vulnerability/vulnerability-reports-detailed/vulnerability-reports-detailed.component').then(
        (m) => m.VulnerabilityReportsDetailedComponent,
      ),
    data: { title: 'Vulnerability Reports Detailed', titleLines: ['Vulnerability', 'Detailed'] },
  },
  {
    path: 'cluster-compliance-reports',
    loadComponent: () =>
      import('./compliance/cluster-compliance-reports/cluster-compliance-reports.component').then(
        (m) => m.ClusterComplianceReportsComponent,
      ),
    data: { title: 'Cluster Compliance Reports', titleLines: ['Compliance', 'Cluster'] },
  },
  {
    path: 'cluster-compliance-reports-detailed',
    loadComponent: () =>
      import('./compliance/cluster-compliance-reports-detailed/cluster-compliance-reports-detailed.component').then(
        (m) => m.ClusterComplianceReportsDetailedComponent,
      ),
    data: { title: 'Cluster Compliance Reports Detailed', titleLines: ['Compliance', 'Cluster Detailed'] },
  },
  {
    path: 'cluster-config-audit-reports',
    loadComponent: () =>
      import('./config-audit/cluster-config-audit-reports/cluster-config-audit-reports.component').then(
        (m) => m.ClusterConfigAuditReportsComponent,
      ),
    data: { title: 'Cluster Config Audit Reports', titleLines: ['Config Audit', 'Cluster'] },
  },
  {
    path: 'cluster-config-audit-reports-detailed',
    loadComponent: () =>
      import('./config-audit/cluster-config-audit-reports-detailed/cluster-config-audit-reports-detailed.component').then(
        (m) => m.ClusterConfigAuditReportsDetailedComponent,
      ),
    data: { title: 'Cluster Config Audit Reports Detailed', titleLines: ['Config Audit', 'Cluster Detailed'] },
  },
  {
    path: 'cluster-infra-assessment-reports',
    loadComponent: () =>
      import('./infra-assessment/cluster-infra-assessment-reports/cluster-infra-assessment-reports.component').then(
        (m) => m.ClusterInfraAssessmentReportsComponent,
      ),
    data: { title: 'Cluster Infra Assessment Reports', titleLines: ['Infra Assessment', 'Cluster'] },
  },
  {
    path: 'cluster-infra-assessment-reports-detailed',
    loadComponent: () =>
      import('./infra-assessment/cluster-infra-assessment-reports-detailed/cluster-infra-assessment-reports-detailed.component').then(
        (m) => m.ClusterInfraAssessmentReportsDetailedComponent,
      ),
    data: { title: 'Cluster Infra Assessment Reports Detailed', titleLines: ['Infra Assessment', 'Cluster Detailed'] },
  },
  {
    path: 'cluster-rbac-assessment-reports',
    loadComponent: () =>
      import('./rbac-assessment/cluster-rbac-assessment-reports/cluster-rbac-assessment-reports.component').then(
        (m) => m.ClusterRbacAssessmentReportsComponent,
      ),
    data: { title: 'Cluster RBAC Assessment Reports', titleLines: ['RBAC Assessment', 'Cluster'] },
  },
  {
    path: 'cluster-rbac-assessment-reports-detailed',
    loadComponent: () =>
      import('./rbac-assessment/cluster-rbac-assessment-reports-detailed/cluster-rbac-assessment-reports-detailed.component').then(
        (m) => m.ClusterRbacAssessmentReportsDetailedComponent,
      ),
    data: { title: 'Cluster RBAC Assessment Reports Detailed', titleLines: ['RBAC Assessment', 'Cluster Detailed'] },
  },
  {
    path: 'cluster-sbom-reports',
    loadComponent: () =>
      import('./sbom/cluster-sbom-reports/cluster-sbom-reports.component').then(
        (m) => m.ClusterSbomReportsComponent,
      ),
    data: { title: 'Cluster SBOM Reports', titleLines: ['SBOM', 'Cluster'] },
  },
  {
    path: 'cluster-vulnerability-reports',
    loadComponent: () =>
      import('./vulnerability/cluster-vulnerability-reports/cluster-vulnerability-reports.component').then(
        (m) => m.ClusterVulnerabilityReportsComponent,
      ),
    data: { title: 'Cluster Vulnerability Reports', titleLines: ['Vulnerability', 'Cluster'] },
  },
  {
    path: 'cluster-vulnerability-reports-detailed',
    loadComponent: () =>
      import('./vulnerability/cluster-vulnerability-reports-detailed/cluster-vulnerability-reports-detailed.component').then(
        (m) => m.ClusterVulnerabilityReportsDetailedComponent,
      ),
    data: { title: 'Cluster Vulnerability Reports Detailed', titleLines: ['Vulnerability', 'Cluster Detailed'] },
  },
  {
    path: 'open-trivy-rep',
    loadComponent: () => import('./open-trivy-report/open-trivy-report.component').then((m) => m.OpenTrivyReportComponent),
    data: { title: 'Open Trivy Report' },
  },
];
