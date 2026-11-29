export interface NodeDataDto {
  id?: string;
  name?: string | null;
  dependsOn?: Array<string> | null;
  groupName?: string;
  isMain?: boolean;
  colorClass?: string;
  // the worst severity of the node's vulnerabilities (0 critical ... 4 unknown): a badge in its color on the top-right
  // corner; none without vulnerabilities
  severity?: number | null;
}

export interface DeletedNodes {
  deleteType: 'node' | 'nodeAndChildren';
  mainNodeIds: string[];
  nodeIds: string[];
}
