import { sankey, sankeyJustify, sankeyLinkHorizontal, type SankeyNode } from 'd3-sankey';
import { useId, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { JourneyLink, JourneyNode, JourneyStage } from './api';

type Node = SankeyNode<JourneyNode, JourneyLink>;
type Focus = { kind: 'node'; id: string } | { kind: 'link'; index: number } | null;

export interface SankeyProps {
  nodes: JourneyNode[];
  links: JourneyLink[];
  stages: JourneyStage[];
  stageTitle: (stage: JourneyStage) => string;
  label: (node: JourneyNode) => string;
  colour: (node: JourneyNode) => string;
}

export const patients = (n: number) => `${n} ${n === 1 ? 'patient' : 'patients'}`;

const NODE_WIDTH = 10;
const TOP = 36;

// Nodes and links arrive ordered by care-coordination (stage, then clinical order), so the layout keeps that order.
export function Sankey({ nodes, links, stages, stageTitle, label, colour }: SankeyProps) {
  const uid = useId();
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  const [focus, setFocus] = useState<Focus>(null);
  const [pinned, setPinned] = useState(false);
  const [tip, setTip] = useState<{ x: number; y: number; text: string } | null>(null);

  useLayoutEffect(() => {
    const el = box.current!;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width)));
    observer.observe(el);
    setWidth(el.clientWidth);
    return () => observer.disconnect();
  }, []);

  const height = Math.round(Math.max(380, Math.min(560, width * 0.46)));
  // On a wide chart the last column's labels sit beside their bars, off the bands; on a narrow one they fall back to the left.
  const rightMargin = width >= 800 ? 200 : 0;
  const graph = useMemo(() => {
    if (width === 0) return null;
    const layout = sankey<JourneyNode, JourneyLink>()
      .nodeId((n) => n.id)
      .nodeWidth(NODE_WIDTH)
      .nodePadding(Math.max(10, Math.round(height / 24)))
      .nodeAlign(sankeyJustify)
      .nodeSort(null)
      .linkSort(null)
      .extent([[1, TOP], [width - 1 - rightMargin, height - 6]]);
    return layout({ nodes: nodes.map((n) => ({ ...n })), links: links.map((l) => ({ ...l })) });
  }, [nodes, links, width, height, rightMargin]);

  const hot = useMemo(() => {
    if (!graph || !focus) return null;
    const linkIds = new Set<number>();
    const nodeIds = new Set<string>();
    graph.links.forEach((l, i) => {
      const s = l.source as Node;
      const t = l.target as Node;
      const on = focus.kind === 'link' ? i === focus.index : s.id === focus.id || t.id === focus.id;
      if (on) { linkIds.add(i); nodeIds.add(s.id); nodeIds.add(t.id); }
    });
    return { linkIds, nodeIds };
  }, [graph, focus]);

  const hover = (next: Focus) => { if (!pinned) setFocus(next); };
  const pin = (id: string) => {
    if (pinned && focus?.kind === 'node' && focus.id === id) { setPinned(false); setFocus(null); return; }
    setPinned(true);
    setFocus({ kind: 'node', id });
  };
  const place = (e: React.MouseEvent, text: string) => {
    const r = box.current!.getBoundingClientRect();
    setTip({ x: e.clientX - r.left, y: e.clientY - r.top, text });
  };
  const lastStage = stages[stages.length - 1];
  const labelLeft = (n: Node) => n.stage === lastStage && rightMargin === 0;
  const path = sankeyLinkHorizontal<JourneyNode, JourneyLink>();

  return (
    <div ref={box} className="sankey" data-pinned={pinned || undefined} onClick={(e) => { if (e.target === e.currentTarget.querySelector('svg')) { setPinned(false); setFocus(null); } }}>
      {graph && (
        <svg width={width} height={height} viewBox={`0 0 ${width} ${height}`} role="group" aria-label="Flow of cases from programme to case state">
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
              const text = `${patients(l.value)}: ${label(s)} to ${label(t)}`;
              return (
                <path
                  key={i}
                  className="sankey-link"
                  data-state={hot ? (hot.linkIds.has(i) ? 'hot' : 'dim') : undefined}
                  d={path(l) ?? undefined}
                  stroke={`url(#${uid}-${i})`}
                  strokeWidth={Math.max(1, l.width ?? 1)}
                  style={{ animationDelay: `${i * 18}ms` }}
                  onMouseEnter={(e) => { hover({ kind: 'link', index: i }); place(e, text); }}
                  onMouseMove={(e) => place(e, text)}
                  onMouseLeave={() => { hover(null); setTip(null); }}
                >
                  <title>{text}</title>
                </path>
              );
            })}
          </g>
          {graph.nodes.map((n) => {
            const end = labelLeft(n);
            const x = end ? n.x0! - 10 : n.x1! + 10;
            const mid = (n.y0! + n.y1!) / 2;
            const tall = n.y1! - n.y0! >= 30;
            return (
              <g
                key={n.id}
                className="sankey-node"
                data-state={hot ? (hot.nodeIds.has(n.id) ? 'hot' : 'dim') : undefined}
                role="img"
                tabIndex={0}
                aria-label={`${label(n)}, ${patients(n.value)}`}
                onMouseEnter={() => hover({ kind: 'node', id: n.id })}
                onMouseLeave={() => hover(null)}
                onFocus={() => hover({ kind: 'node', id: n.id })}
                onBlur={() => hover(null)}
                onClick={() => pin(n.id)}
                onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pin(n.id); } }}
              >
                <rect x={n.x0} y={n.y0} width={NODE_WIDTH} height={Math.max(2, n.y1! - n.y0!)} rx={NODE_WIDTH / 2} style={{ fill: colour(n) }} />
                <text x={x} y={tall ? mid - 3 : mid + 4} textAnchor={end ? 'end' : 'start'} className="sankey-label">
                  {label(n)}
                  {!tall && <tspan className="sankey-count"> {n.value}</tspan>}
                </text>
                {tall && <text x={x} y={mid + 13} textAnchor={end ? 'end' : 'start'} className="sankey-count">{patients(n.value)}</text>}
              </g>
            );
          })}
        </svg>
      )}
      {tip && <div className="sankey-tip" role="tooltip" style={{ left: tip.x, top: tip.y }}>{tip.text}</div>}
      <table className="visually-hidden">
        <caption>Flows between stages</caption>
        <thead><tr><th scope="col">From</th><th scope="col">To</th><th scope="col">Patients</th></tr></thead>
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
