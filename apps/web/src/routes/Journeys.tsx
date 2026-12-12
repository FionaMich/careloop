import { useMemo, useState } from 'react';
import { api, type CaseState, type JourneyNode, type JourneyPath, type JourneySankey, type JourneyStage, type Priority } from '../api';
import { useRemote } from '../hooks';
import { filterPaths, flowFrom, neighbours, project, stageOf } from '../journeyFlow';
import { type Focus, Sankey } from '../sankey';
import { caseStateLabel, kindLabel, Loaded, priorityTone, programmeLabel, reasonKindLabel, toneVar } from '../ui';

const WINDOWS = [30, 90, 365] as const;
type Window = (typeof WINDOWS)[number];
type Measure = 'count' | 'share';

const stageTitle: Record<JourneyStage, string> = {
  programme: 'Programme', tier: 'Care tier', reason: 'Flag', priority: 'Priority', contact: 'First contact', state: 'Outcome',
};
// Programme, priority and outcome carry the story; the rest can fold away to simplify the picture.
const OPTIONAL: JourneyStage[] = ['tier', 'reason', 'contact'];

const contactLabel: Record<string, string> = {
  Within4Hours: 'Within 4 hours', SameDay: 'Same day', Within3Days: '1 to 3 days', Over3Days: 'Over 3 days',
  ClosedBeforeContact: 'Not needed', AwaitingContact: 'Awaiting contact',
};
const outcomeLabel: Record<string, string> = {
  'RESOLVED-CALL': 'Resolved by call', 'RESOLVED-VISIT': 'Resolved at a visit', 'ESCALATED-GP': 'Escalated to GP',
  'NO-ACTION-NEEDED': 'No action needed', alerts_resolved: 'Alerts settled', admitted: 'Admitted', referral_completed: 'Referral completed', no_action_needed: 'No action needed',
};

// Server labels are domain names; this spells them for a clinician.
const label = (n: Pick<JourneyNode, 'stage' | 'label'>): string => {
  switch (n.stage) {
    case 'programme': return programmeLabel[n.label] ?? n.label;
    case 'tier': return n.label === 'Unknown' ? 'Tier unknown' : `${n.label} tier`;
    case 'reason': return n.label in kindLabel ? `${kindLabel[n.label as keyof typeof kindLabel]} alert` : reasonKindLabel[n.label] ?? n.label;
    case 'contact': return contactLabel[n.label] ?? n.label;
    case 'state': return n.label.startsWith('Closed: ') ? outcomeLabel[n.label.slice(8)] ?? n.label.slice(8).replace(/[_-]/g, ' ') : caseStateLabel[n.label as CaseState] ?? n.label;
    default: return n.label;
  }
};

const contactTone: Record<string, keyof typeof toneVar> = {
  Within4Hours: 'inRange', SameDay: 'low', Within3Days: 'medium', Over3Days: 'high', ClosedBeforeContact: 'neutral', AwaitingContact: 'high',
};
// Colour only where it carries meaning: priority and contact speed use the status tones; outcome is green once closed.
const colour = (n: JourneyNode): string => {
  switch (n.stage) {
    case 'programme': case 'tier': return 'var(--journey-ink)';
    case 'priority': return toneVar[priorityTone[n.label as Priority] ?? 'neutral'];
    case 'contact': return toneVar[contactTone[n.label] ?? 'neutral'];
    case 'state': return n.label.startsWith('Closed') ? toneVar.inRange : n.label === 'InProgress' ? toneVar.low : toneVar.neutral;
    default: return toneVar.neutral;
  }
};

const nodeFrom = (id: string): Pick<JourneyNode, 'stage' | 'label'> => ({ stage: stageOf(id), label: id.slice(id.indexOf(':') + 1) });
const sum = (paths: JourneyPath[], test: (p: JourneyPath) => boolean = () => true) => paths.reduce((n, p) => (test(p) ? n + p.count : n), 0);
const pct = (part: number, whole: number) => (whole === 0 || part === 0 ? '0%' : part / whole < 0.005 ? '<1%' : `${Math.round((part / whole) * 100)}%`);
const hours = (h: number) => (h < 1 ? `${Math.round(h * 60)} min` : h < 48 ? `${h.toFixed(1)} h` : `${(h / 24).toFixed(1)} days`);

function Kpis({ data, paths }: { data: JourneySankey; paths: JourneyPath[] }) {
  const total = sum(paths);
  const has = (id: string) => (p: JourneyPath) => p.nodes.includes(id);
  const urgent = sum(paths, has('priority:Urgent'));
  const urgentFast = sum(paths, (p) => p.nodes.includes('priority:Urgent') && p.nodes.includes('contact:Within4Hours'));
  const waiting = sum(paths, has('contact:AwaitingContact'));
  const closed = sum(paths, (p) => p.nodes.some((n) => n.startsWith('state:Closed')));
  return (
    <dl className="kpis">
      {total < data.cases
        ? <div><dt>Cases in this selection</dt><dd className="num">{total.toLocaleString('en-GB')}</dd><span>of {data.cases.toLocaleString('en-GB')} cases from {data.patients.toLocaleString('en-GB')} patients</span></div>
        : <div><dt>Patients</dt><dd className="num">{data.patients.toLocaleString('en-GB')}</dd><span>{data.cases.toLocaleString('en-GB')} cases opened</span></div>}
      <div><dt>Median first contact</dt><dd className="num">{data.medianHoursToFirstContact === null ? 'None yet' : hours(data.medianHoursToFirstContact)}</dd><span>from flag to first acknowledgement{total < data.cases ? ', all cases in the window' : ''}</span></div>
      <div><dt>Urgent reached in 4 hours</dt><dd className="num">{pct(urgentFast, urgent)}</dd><span>{urgentFast} of {urgent} urgent cases{total < data.cases ? ' in this selection' : ''}</span></div>
      <div data-tone={waiting > 0 ? 'high' : undefined}><dt>Awaiting contact</dt><dd className="num">{waiting}</dd><span>open cases nobody has acknowledged</span></div>
      <div><dt>Closed</dt><dd className="num">{pct(closed, total)}</dd><span>{closed.toLocaleString('en-GB')} of {total.toLocaleString('en-GB')} cases</span></div>
    </dl>
  );
}

function Breakdown({ title, items, total }: { title: string; items: { id: string; value: number }[]; total: number }) {
  if (items.length === 0) return null;
  return (
    <div className="breakdown">
      <h3>{title}</h3>
      <ul>
        {items.slice(0, 5).map((item) => (
          <li key={item.id}>
            <span className="breakdown-label">{label(nodeFrom(item.id))}</span>
            <span className="breakdown-value num">{pct(item.value, total)}</span>
            <span className="breakdown-bar" aria-hidden="true"><span style={{ width: pct(item.value, total) }} /></span>
          </li>
        ))}
      </ul>
    </div>
  );
}

function Detail({ id, paths, total }: { id: string | null; paths: JourneyPath[]; total: number }) {
  if (!id) {
    return (
      <aside className="journey-detail" aria-live="polite">
        <div className="detail-head">
          <h2>Read the flow</h2>
          <p className="muted">Hover a bar to trace exactly where its cases came from and went, across every stage. Click bars to filter the whole page; bars in one stage combine with or, stages combine with and.</p>
        </div>
      </aside>
    );
  }
  const node = nodeFrom(id);
  const value = sum(paths, (p) => p.nodes.includes(id));
  return (
    <aside className="journey-detail" aria-live="polite">
      <div className="detail-head">
        <p className="eyebrow">{stageTitle[node.stage]}</p>
        <h2>{label(node)}</h2>
        <p className="detail-value"><span className="num">{value.toLocaleString('en-GB')}</span> cases, {pct(value, total)} of this view</p>
      </div>
      <Breakdown title="Came from" items={neighbours(paths, id, -1)} total={value} />
      <Breakdown title="Went to" items={neighbours(paths, id, 1)} total={value} />
    </aside>
  );
}

function Routes({ paths, total }: { paths: JourneyPath[]; total: number }) {
  return (
    <section className="routes" aria-labelledby="routes-title">
      <h2 id="routes-title">Most common routes</h2>
      <table>
        <thead><tr><th scope="col">Route</th><th scope="col" className="num">Cases</th><th scope="col" className="num">Share</th></tr></thead>
        <tbody>
          {paths.slice(0, 8).map((p) => (
            <tr key={p.nodes.join('|')}>
              <td><ol className="route">{p.nodes.map((id) => <li key={id}>{label(nodeFrom(id))}</li>)}</ol></td>
              <td className="num">{p.count}</td>
              <td className="num"><span className="share"><span style={{ width: pct(p.count, total) }} /></span>{pct(p.count, total)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

function Explorer({ data }: { data: JourneySankey }) {
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [hidden, setHidden] = useState<ReadonlySet<JourneyStage>>(new Set());
  const [measure, setMeasure] = useState<Measure>('count');
  const [focus, setFocus] = useState<Focus>(null);

  const stages = useMemo(() => data.stages.filter((s) => !hidden.has(s)), [data.stages, hidden]);
  const filtered = useMemo(() => filterPaths(data.paths, selected), [data.paths, selected]);
  const shown = useMemo(() => project(filtered, stages), [filtered, stages]);
  const flow = useMemo(() => flowFrom(shown, data.nodes), [shown, data.nodes]);
  const total = sum(shown);
  const format = (v: number) => (measure === 'share' ? pct(v, total) : v.toLocaleString('en-GB'));
  const toggle = (id: string) => setSelected((s) => { const next = new Set(s); if (!next.delete(id)) next.add(id); return next; });
  const toggleStage = (stage: JourneyStage) => setHidden((h) => { const next = new Set(h); if (!next.delete(stage)) next.add(stage); return next; });
  const detailId = focus?.kind === 'node' ? focus.id : [...selected].at(-1) ?? null;

  return (
    <>
      <Kpis data={data} paths={filtered} />
      <div className="journey-toolbar">
        <div className="segmented" role="group" aria-label="Measure">
          <button type="button" aria-pressed={measure === 'count'} onClick={() => setMeasure('count')}>Counts</button>
          <button type="button" aria-pressed={measure === 'share'} onClick={() => setMeasure('share')}>Share</button>
        </div>
        <div className="chips" role="group" aria-label="Stages shown">
          {OPTIONAL.map((s) => (
            <button key={s} type="button" className="chip" aria-pressed={!hidden.has(s)} onClick={() => toggleStage(s)}>{stageTitle[s]}</button>
          ))}
        </div>
        {selected.size > 0 && (
          <div className="chips filters" role="group" aria-label="Active filters">
            {[...selected].map((id) => (
              <button key={id} type="button" className="chip chip-active" onClick={() => toggle(id)} aria-label={`Remove filter ${label(nodeFrom(id))}`}>
                {label(nodeFrom(id))} <span aria-hidden="true">×</span>
              </button>
            ))}
            <button type="button" className="link-button" onClick={() => setSelected(new Set())}>Clear filters</button>
          </div>
        )}
      </div>
      <Detail id={detailId} paths={shown} total={total} />
      <div className="journey-chart">
        {total === 0 ? (
          <p className="muted">No cases match these filters.</p>
        ) : (
          <Sankey
            nodes={flow.nodes} links={flow.links} paths={shown} stages={stages} selected={selected}
            stageTitle={(s) => stageTitle[s]} label={label} colour={colour} format={format} onToggle={toggle} onFocus={setFocus}
          />
        )}
      </div>
      <Routes paths={shown} total={total} />
    </>
  );
}

export function Journeys() {
  const [days, setDays] = useState<Window>(365);
  const remote = useRemote(() => api.journeys(days), [days]);
  return (
    <>
      <div className="page-head">
        <div>
          <h1>Patient journeys</h1>
          <p className="muted">Every case from programme to flag, priority, first contact and outcome. Counts only; no patient is identifiable here.</p>
        </div>
        <div className="segmented" role="group" aria-label="Window">
          {WINDOWS.map((w) => (
            <button key={w} type="button" aria-pressed={w === days} onClick={() => setDays(w)}>{w} days</button>
          ))}
        </div>
      </div>
      <section className="panel journeys" aria-label="Patient journeys">
        <Loaded remote={remote}>
          {(data: JourneySankey) => data.cases === 0
            ? <p className="muted">No cases were opened in the last {days} days.</p>
            : <Explorer key={days} data={data} />}
        </Loaded>
      </section>
    </>
  );
}
