import { useState } from 'react';
import { api, type CaseState, type JourneyNode, type JourneySankey, type JourneyStage, type Priority } from '../api';
import { useRemote } from '../hooks';
import { patients, Sankey } from '../sankey';
import { caseStateLabel, Loaded, priorityTone, programmeLabel, reasonKindLabel, toneVar } from '../ui';

const WINDOWS = [30, 90, 365] as const;
type Window = (typeof WINDOWS)[number];

const stageTitle: Record<JourneyStage, string> = { programme: 'Programme', reason: 'Flag reason', priority: 'Priority', state: 'Case state' };

// Server labels are domain names (ReasonKind, Priority, CaseState, "Closed: <outcome>"); this spells them for a clinician.
const label = (n: JourneyNode): string => {
  switch (n.stage) {
    case 'programme': return programmeLabel[n.label] ?? n.label;
    case 'reason': return reasonKindLabel[n.label] ?? n.label;
    case 'state': return n.label.startsWith('Closed: ') ? `Closed: ${n.label.slice(8).replace(/_/g, ' ')}` : caseStateLabel[n.label as CaseState] ?? n.label;
    default: return n.label;
  }
};

// Ink for programmes, coral only where the priority is Urgent or High, calm slate and green elsewhere.
const colour = (n: JourneyNode): string => {
  switch (n.stage) {
    case 'programme': return 'var(--cl-color-primary)';
    case 'priority': return toneVar[priorityTone[n.label as Priority] ?? 'neutral'];
    case 'state': return n.label.startsWith('Closed') ? toneVar.inRange : n.label === 'InProgress' ? toneVar.low : toneVar.neutral;
    default: return toneVar.low;
  }
};

function insight(data: JourneySankey): string {
  const byId = new Map(data.nodes.map((n) => [n.id, n]));
  const largest = data.links.reduce((best, l) => (l.value > best.value ? l : best), data.links[0]);
  const closed = data.nodes.filter((n) => n.stage === 'state' && n.label.startsWith('Closed')).reduce((sum, n) => sum + n.value, 0);
  const share = Math.round((closed / data.cases) * 100);
  return `The largest flow is ${label(byId.get(largest.source)!)} to ${label(byId.get(largest.target)!)}, ${largest.value} of ${data.cases} cases. ${share}% of cases in this window are closed.`;
}

export function Journeys() {
  const [days, setDays] = useState<Window>(90);
  const remote = useRemote(() => api.journeys(days), [days]);
  return (
    <>
      <div className="page-head">
        <div>
          <h1>Patient journeys</h1>
          <p className="muted">How cases moved from programme to flag, priority and outcome. Counts only; no patient is identifiable here.</p>
        </div>
        <div className="segmented" role="group" aria-label="Window">
          {WINDOWS.map((w) => (
            <button key={w} type="button" aria-pressed={w === days} onClick={() => setDays(w)}>{w} days</button>
          ))}
        </div>
      </div>
      <section className="panel journeys" aria-label="Patient journeys">
        <Loaded remote={remote}>
          {(data: JourneySankey) => data.cases === 0 ? (
            <p className="muted">No cases were opened in the last {days} days.</p>
          ) : (
            <>
              <div className="journeys-summary">
                <div>
                  <span className="value num">{data.cases}</span>
                  <span className="label">cases opened in {days} days</span>
                </div>
                <p>{insight(data)}</p>
              </div>
              <Sankey nodes={data.nodes} links={data.links} stages={data.stages} stageTitle={(s) => stageTitle[s]} label={label} colour={colour} />
              <p className="muted sankey-hint">Hover a band for its count, hover a bar to follow its paths, click a bar to keep them lit. {patients(data.cases)} in total.</p>
            </>
          )}
        </Loaded>
      </section>
    </>
  );
}
