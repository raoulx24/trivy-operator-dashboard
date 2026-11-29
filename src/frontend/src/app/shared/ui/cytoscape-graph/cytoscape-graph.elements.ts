import { ElementDefinition } from 'cytoscape';

import { SEVERITY_BADGE_CLASS } from './cytoscape-graph.styles';
import { NodeDataDto } from './cytoscape-graph.types';

// the class of the severity badge (see SEVERITY_BADGE_CLASS in the styles), with its leading space; none without one
function severityClass(severity: number | null | undefined): string {
  return severity === null || severity === undefined ? '' : ` ${SEVERITY_BADGE_CLASS}${severity}`;
}

export function buildElements(nodeDataDtos: NodeDataDto[]): ElementDefinition[] {
  const elements: ElementDefinition[] = [];
  const groupMap = new Map<string, number>();
  nodeDataDtos
    .filter((x) => x.groupName)
    .forEach((x) => {
      const currentCount = (groupMap.get(x.groupName ?? '') || 0) + 1;
      groupMap.set(x.groupName ?? '', currentCount);
    });
  groupMap.forEach((value, key) => {
    if (value > 1) {
      elements.push({ data: { id: key, label: key }, classes: 'parentNode' });
    }
  });

  nodeDataDtos.forEach((nodeData) => {
    const parentId = (groupMap.get(nodeData.groupName ?? '') || 0) > 1 ? nodeData.groupName : undefined;
    elements.push({
      data: {
        id: nodeData.id,
        label: nodeData.name ? nodeData.name : ' ', // so called 'em space' - just a 'long' space,
        parent: parentId,
      },
      classes: `nodeCommon nodePackage ${nodeData.colorClass ?? 'mainBackgroundColor'} ${!nodeData.dependsOn?.length ? 'nodeLeaf' : 'nodeBranch'}${severityClass(nodeData.severity)}`,
    });
    nodeData.dependsOn?.forEach((depends) => {
      elements.push({
        data: {
          source: nodeData.id,
          target: depends,
        },
        classes: 'edgeCommon',
      });
    });
  });

  return elements;
}
