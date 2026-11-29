import { SeverityUtils } from '@shared/utils/severity.utils';

export type DarkLightMode = 'Dark' | 'Light';

// the fill, the mark ("!") and the ring around the severity badge of a node
export interface SeverityBadgeColors {
  fill: string;
  text: string;
  ring: string;
}

// the severities of the badges: 0 critical ... 4 unknown
const SEVERITY_COUNT = 5;

/**
 * The colors of the severity badges, one per severity id: the fill is the color of the severity pills of the app
 * (SeverityUtils.getCssColor), the mark and the ring are --tod-severity-badge-text and --tod-severity-badge-ring of the
 * theme file; all read from the document as they are now (light or dark). The badges are images, which cannot use css
 * variables, so they are read when the stylesheet is built.
 */
export function readSeverityBadgeColors(): SeverityBadgeColors[] {
  const style = getComputedStyle(document.documentElement);
  const read = (name: string, fallback: string) => style.getPropertyValue(name).trim() || fallback;
  const text = read('--tod-severity-badge-text', '#0f172a');
  const ring = read('--tod-severity-badge-ring', '#ffffff');

  return Array.from({ length: SEVERITY_COUNT }, (_, i) => ({
    fill: SeverityUtils.getCssColor(i).trim() || '#888888',
    text,
    ring,
  }));
}

/**
 * Colors used by the graph stylesheet. Node text is dark in both modes on purpose:
 * node fills (including custom `extraColorClasses`) are always mid/light tones.
 */
export interface GraphTheme {
  nodeFill: string;
  nodeBorder: string;
  nodeText: string;
  edge: string;
  hover: string;
  hoverIncomers: string;
  hoverOutgoers: string;
  /** fill of the hovered node itself */
  hoverFill: string;
  /** border of the hovered node itself */
  hoverRing: string;
  selected: string;
  selectedIncomers: string;
  selectedOutgoers: string;
  /** fill of the selected node itself */
  selectedFill: string;
  /** border of the selected node itself */
  selectedRing: string;
  groupFill: string;
  groupBorder: string;
  groupText: string;
}

export const GRAPH_THEMES: Record<DarkLightMode, GraphTheme> = {
  Light: {
    nodeFill: '#ffa3bd',
    nodeBorder: '#2b7a8c',
    nodeText: '#0f172a',
    edge: '#94a3b8',
    hover: '#2563eb',
    hoverIncomers: '#3b82f6',
    hoverOutgoers: '#82b6fb',
    hoverFill: '#60a5fa',
    selected: '#dc2626',
    selectedIncomers: '#ef4444',
    selectedOutgoers: '#fa9696',
    selectedFill: '#f87171',
    selectedRing: '#000000',
    hoverRing: '#000000',
    groupFill: '#64748b',
    groupBorder: '#64748b',
    groupText: '#334155',
  },
  Dark: {
    nodeFill: '#ffb5c8',
    nodeBorder: '#1e6f80',
    nodeText: '#0f172a',
    edge: '#8b9bb4',
    hover: '#60a5fa',
    hoverIncomers: '#3b82f6',
    hoverOutgoers: '#82b6fb',
    hoverFill: '#60a5fa',
    selected: '#f87171',
    selectedIncomers: '#ef4444',
    selectedOutgoers: '#fa9696',
    selectedFill: '#f87171',
    selectedRing: '#ffffff',
    hoverRing: '#ffffff',
    groupFill: '#94a3b8',
    groupBorder: '#94a3b8',
    groupText: '#cbd5e1',
  },
};
