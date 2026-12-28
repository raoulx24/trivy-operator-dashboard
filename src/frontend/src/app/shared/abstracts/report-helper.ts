import { HasResources } from './types/trivy-report';

export interface NarrowedResourceNameInfo {
  label: string;
  buttonLink?: string;
  buttonIcon?: string;
}

// TODO: i do not know yet how to name this class...
export class ReportHelper {
  static getNarrowedResourceNames(dto: HasResources): NarrowedResourceNameInfo {
    const resourceNames: string[] = dto.resources?.map((x) => x.name ?? 'unknown') ?? [];

    const label = resourceNames.slice(0, 2).join(', ');

    // the button opens the details of the row: the count of the names not shown, else a list icon
    return resourceNames.length > 2
      ? { label, buttonLink: ` [+${resourceNames.length - 2}]` }
      : { label, buttonIcon: 'pi pi-list' };
  }
}
