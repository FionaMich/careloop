import type { JourneyLink, JourneyNode, JourneyPath, JourneyStage } from './api';

export const stageOf = (id: string) => id.slice(0, id.indexOf(':')) as JourneyStage;

/** Keeps the paths that pass every stage's selection: any selected node within a stage, every stage with a selection. */
export function filterPaths(paths: JourneyPath[], selected: ReadonlySet<string>): JourneyPath[] {
  if (selected.size === 0) return paths;
  const byStage = new Map<JourneyStage, Set<string>>();
  for (const id of selected) byStage.set(stageOf(id), (byStage.get(stageOf(id)) ?? new Set()).add(id));
  return paths.filter((p) => [...byStage.values()].every((ids) => p.nodes.some((n) => ids.has(n))));
}

/** Drops hidden stages from every path and merges the routes that become identical. */
export function project(paths: JourneyPath[], visible: readonly JourneyStage[]): JourneyPath[] {
  const keep = new Set(visible);
  const merged = new Map<string, JourneyPath>();
  for (const p of paths) {
    const nodes = p.nodes.filter((n) => keep.has(stageOf(n)));
    const key = nodes.join('|');
    const found = merged.get(key);
    if (found) found.count += p.count;
    else merged.set(key, { nodes, count: p.count });
  }
  return [...merged.values()].sort((a, b) => b.count - a.count);
}

/** Rebuilds nodes and links from paths, keeping the server's node order (stage, then clinical or busiest first). */
export function flowFrom(paths: JourneyPath[], order: readonly JourneyNode[]): { nodes: JourneyNode[]; links: JourneyLink[] } {
  const values = new Map<string, number>();
  const links = new Map<string, JourneyLink>();
  for (const p of paths) {
    p.nodes.forEach((id, i) => {
      values.set(id, (values.get(id) ?? 0) + p.count);
      if (i === 0) return;
      const key = `${p.nodes[i - 1]}>${id}`;
      const link = links.get(key) ?? { source: p.nodes[i - 1], target: id, value: 0 };
      link.value += p.count;
      links.set(key, link);
    });
  }
  const nodes = order.filter((n) => values.has(n.id)).map((n) => ({ ...n, value: values.get(n.id)! }));
  const position = new Map(nodes.map((n, i) => [n.id, i]));
  const ordered = [...links.values()].sort((a, b) => position.get(a.source)! - position.get(b.source)! || position.get(a.target)! - position.get(b.target)!);
  return { nodes, links: ordered };
}

/** Cases on each link that also pass through every node in `through`: the partial ribbons drawn on hover. */
export function flowThrough(paths: JourneyPath[], through: readonly string[]): Map<string, number> {
  const flow = new Map<string, number>();
  for (const p of paths) {
    if (!through.every((id) => p.nodes.includes(id))) continue;
    for (let i = 1; i < p.nodes.length; i++) {
      const key = `${p.nodes[i - 1]}>${p.nodes[i]}`;
      flow.set(key, (flow.get(key) ?? 0) + p.count);
    }
  }
  return flow;
}

/** The neighbouring stage's split for cases through one node: where they came from or went next. */
export function neighbours(paths: JourneyPath[], id: string, direction: -1 | 1): { id: string; value: number }[] {
  const counts = new Map<string, number>();
  for (const p of paths) {
    const i = p.nodes.indexOf(id);
    const next = p.nodes[i + direction];
    if (i < 0 || next === undefined) continue;
    counts.set(next, (counts.get(next) ?? 0) + p.count);
  }
  return [...counts].map(([key, value]) => ({ id: key, value })).sort((a, b) => b.value - a.value);
}
