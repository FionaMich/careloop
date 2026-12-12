import { sankey, sankeyJustify, sankeyLinkHorizontal, type SankeyLink, type SankeyNode } from 'd3-sankey';
import { useId, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { JourneyLink, JourneyNode, JourneyPath, JourneyStage } from './api';
import { flowThrough } from './journeyFlow';

type Node = SankeyNode<JourneyNode, JourneyLink>;
type Link = SankeyLink<JourneyNode, JourneyLink>;
export type Focus = { kind: 'node'; id: string } | { kind: 'link'; source: string; target: string } | null;

export interface SankeyProps {
  nodes: JourneyNode[];
  links: JourneyLink[];
  paths: JourneyPath[];
  stages: JourneyStage[];
  selected: ReadonlySet<string>;
  stageTitle: (stage: JourneyStage) => string;
  label: (node: JourneyNode) => string;
  colour: (node: JourneyNode) => string;
  format: (value: number) => string;
  onToggle: (id: string) => void;
  onFocus: (focus: Focus) => void;
}

const casesLabel = (n: number) => `${n.toLocaleString('en-GB')} ${n === 1 ? 'case' : 'cases'}`;

const NODE_WIDTH = 12;
const TOP = 36;

// A band of `part` cases inside a link, drawn along the top edge of the link so partial flows read as a share of it.
function partial(l: Link, part: number): { d: string; width: number } {
  const s = l.source as Node;
  const t = l.target as Node;
  const full = l.width ?? 0;
  const width = Math.max(1, (full * part) / l.value);
  const y0 = l.y0! - full / 2 + width / 2;
  const y1 = l.y1! - full / 2 + width / 2;
  const mid = (s.x1! + t.x0!) / 2;
  return { d: `M${s.x1},${y0}C${mid},${y0} ${mid},${y1} ${t.x0},${y1}`, width };
}

// Nodes arrive in the server's order (stage, then clinical order or busiest first), so the layout keeps it.
export function Sankey({ nodes, links, paths, stages, selected, stageTitle, label, colour, format, onToggle, onFocus }: SankeyProps) {
  const uid = useId();
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  const [focus, setFocusState] = useState<Focus>(null);
  const [tip, setTip] = useState<{ x: number; y: number; text: string } | null>(null);

  useLayoutEffect(() => {
    const el = box.current!;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width)));
    observer.observe(el);
    setWidth(el.clientWidth);
    return () => observer.disconnect();
  }, []);

  const busiest = Math.max(...stages.map((s) => nodes.filter((n) => n.stage === s).length), 1);
  const height = Math.round(Math.max(420, Math.min(720, busiest * 64, width * 0.55)));
  // Wide charts keep the last column's labels beside their bars, off the bands; narrow ones put them on the left.
  const rightMargin = width >= 760 ? 170 : 0;
  const graph = useMemo(() => {
    if (width === 0 || nodes.length === 0) return null;
    const layout = sankey<JourneyNode, JourneyLink>()
      .nodeId((n) => n.id)
      .nodeWidth(NODE_WIDTH)
      .nodePadding(Math.max(10, Math.round(height / (busiest * 3))))
      .nodeAlign(sankeyJustify)
      .nodeSort(null)
      .linkSort(null)
      .extent([[1, TOP], [width - 1 - rightMargin, height - 6]]);
    return layout({ nodes: nodes.map((n) => ({ ...n })), links: links.map((l) => ({ ...l })) });
  }, [nodes, links, width, height, rightMargin, busiest]);

  // The exact flow of the focused cases through every link, from whole paths rather than neighbouring links alone.
  const through = useMemo(() => {
    if (!focus) return null;
    return flowThrough(paths, focus.kind === 'node' ? [focus.id] : [focus.source, focus.target]);
  }, [paths, focus]);
  const lit = useMemo(() => {
    if (!through) return null;
    const ids = new Set<string>();
    for (const key of through.keys()) key.split('>').forEach((id) => ids.add(id));
    return ids;
  }, [through]);

  const setFocus = (next: Focus) => { setFocusState(next); onFocus(next); };
  const place = (e: React.MouseEvent, text: string) => {
    const r = box.current!.getBoundingClientRect();
    setTip({ x: e.clientX - r.left, y: e.clientY - r.top, text });
  };
  const lastStage = stages[stages.length - 1];
  const labelLeft = (n: Node) => n.stage === lastStage && rightMargin === 0;
  const path = sankeyLinkHorizontal<JourneyNode, JourneyLink>();
  const total = paths.reduce((sum, p) => sum + p.count, 0);

  return (
    <div ref={box} className="sankey" data-focus={focus ? 'on' : undefined}>
      {graph && (
        <svg width={width} height={height} viewBox={`0 0 ${width} ${height}`} role="group" aria-label={`Flow of ${casesLabel(total)} from programme to outcome`}>
          <defs>
            {graph.links.map((l, i) => {
              const s = l.source as Node;
              const t = l.target as Node;
              return (
                <linearGradient key={i} id={`${uid}-${i}`} gradientUnits="userSpaceOnUse" x1={s.x1} x2={t.x0}>
                  <stop offset="0" style={{ stopColor: colour(s) }} />
                  <stop offset="1" style={{ stopColor: colour(t) }} />
                </linearGradient>
              );
            })}
          </defs>
          {stages.map((stage) => {
            const first = graph.nodes.find((n) => n.stage === stage);
            if (!first) return null;
            const end = labelLeft(first);
            return (
              <text key={stage} className="sankey-stage" x={end ? first.x1! : first.x0!} y={14} textAnchor={end ? 'end' : 'start'}>
                {stageTitle(stage)}
              </text>
            );
          })}
          <g fill="none">
            {graph.links.map((l, i) => {
              const s = l.source as Node;
              const t = l.target as Node;
              const text = `${format(l.value)}: ${label(s)} to ${label(t)}`;
              return (
                <path
                  key={i}
                  className="sankey-link"
                  data-state={through ? 'dim' : undefined}
                  d={path(l) ?? undefined}
                  stroke={`url(#${uid}-${i})`}
                  strokeWidth={Math.max(1, l.width ?? 1)}
                  style={{ animationDelay: `${Math.min(i, 40) * 12}ms` }}
                  onMouseEnter={(e) => { setFocus({ kind: 'link', source: s.id, target: t.id }); place(e, text); }}
                  onMouseMove={(e) => place(e, text)}
                  onMouseLeave={() => { setFocus(null); setTip(null); }}
                >
                  <title>{text}</title>
                </path>
              );
            })}
          </g>
          {through && (
            <g fill="none" className="sankey-overlay" aria-hidden="true">
              {graph.links.map((l, i) => {
                const s = l.source as Node;
                const t = l.target as Node;
                const part = through.get(`${s.id}>${t.id}`);
                if (!part) return null;
                const band = partial(l, part);
                return <path key={i} className="sankey-link" data-state="hot" d={band.d} stroke={`url(#${uid}-${i})`} strokeWidth={band.width} />;
              })}
            </g>
          )}
          {graph.nodes.map((n) => {
            const end = labelLeft(n);
            const x = end ? n.x0! - 10 : n.x1! + 10;
            const mid = (n.y0! + n.y1!) / 2;
            const tall = n.y1! - n.y0! >= 30;
            const isSelected = selected.has(n.id);
            return (
              <g
                key={n.id}
                className="sankey-node"
                data-state={lit ? (lit.has(n.id) ? 'hot' : 'dim') : undefined}
                data-selected={isSelected || undefined}
                role="button"
                tabIndex={0}
                aria-pressed={isSelected}
                aria-label={`${label(n)}, ${format(n.value)}. ${isSelected ? 'Remove this filter' : 'Show only these cases'}`}
                onMouseEnter={() => setFocus({ kind: 'node', id: n.id })}
                onMouseLeave={() => setFocus(null)}
                onFocus={() => setFocus({ kind: 'node', id: n.id })}
                onBlur={() => setFocus(null)}
                onClick={() => onToggle(n.id)}
                onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onToggle(n.id); } }}
              >
                <rect className="sankey-hit" x={n.x0! - 6} y={n.y0! - 2} width={NODE_WIDTH + 12} height={Math.max(8, n.y1! - n.y0! + 4)} />
                <rect x={n.x0} y={n.y0} width={NODE_WIDTH} height={Math.max(2, n.y1! - n.y0!)} rx={4} style={{ fill: colour(n) }} />
                <text x={x} y={tall ? mid - 3 : mid + 4} textAnchor={end ? 'end' : 'start'} className="sankey-label">
                  {label(n)}
                  {!tall && <tspan className="sankey-count"> {format(n.value)}</tspan>}
                </text>
                {tall && <text x={x} y={mid + 13} textAnchor={end ? 'end' : 'start'} className="sankey-count">{format(n.value)}</text>}
              </g>
            );
          })}
        </svg>
      )}
      {tip && <div className="sankey-tip" role="tooltip" style={{ left: tip.x, top: tip.y }}>{tip.text}</div>}
      <table className="visually-hidden">
        <caption>Flows between stages</caption>
        <thead><tr><th scope="col">From</th><th scope="col">To</th><th scope="col">Cases</th></tr></thead>
        <tbody>
          {links.map((l) => {
            const s = nodes.find((n) => n.id === l.source);
            const t = nodes.find((n) => n.id === l.target);
            return <tr key={`${l.source}>${l.target}`}><td>{s ? label(s) : l.source}</td><td>{t ? label(t) : l.target}</td><td>{l.value}</td></tr>;
          })}
        </tbody>
      </table>
    </div>
  );
}
