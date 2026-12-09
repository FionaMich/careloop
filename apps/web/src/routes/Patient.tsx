import { useParams } from 'react-router';
import { api, type Alert, type Case, type Reading, type ReadingKind } from '../api';
import { ageOn, shortDate, shortDateTime, useRemote } from '../hooks';
import { alertTone, caseStateLabel, kindLabel, Loaded, Panel, priorityTone, programmeLabel, reasonText, Tag } from '../ui';

const readingText = (r: Reading) => (r.kind === 'BloodPressure' ? `${r.systolic}/${r.diastolic}` : String(r.value));

export function PatientView() {
  const { id = '' } = useParams();
  const patient = useRemote(() => api.patient(id), [id]);
  const medicines = useRemote(() => api.medicines(id), [id]);
  const readings = useRemote(() => api.readings(id), [id]);
  const alerts = useRemote(() => api.alerts(id), [id]);
  // shortcut: no per-patient case endpoint exists, so the live worklist is filtered here; replace when care-coordination adds one.
  const openCase = useRemote(() => api.worklist().then((cases) => cases.find((c) => c.patientId === id) ?? null), [id]);
  const epic = useRemote(() => api.epicSummary(id), [id]);

  return (
    <>
      <header className="patient-head">
        <Loaded remote={patient}>
          {(p) => (
            <>
              <div>
                <p className="eyebrow">Patient</p>
                <h1>{p.givenName} {p.familyName}</h1>
                <p className="identity">
                  <span>{ageOn(p.birthDate)} years</span>
                  <span>{p.sex}</span>
                  <span>Born {new Date(p.birthDate).toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' })}</span>
                  <span className="num">MRN {p.mrn}</span>
                  {p.deceasedAt && <Tag tone="neutral">Deceased</Tag>}
                </p>
              </div>
              <div className="enrolments">
                {p.enrolments.length === 0 && <span className="muted">Not enrolled in a programme</span>}
                {p.enrolments.map((e) => (
                  <div key={e.id} className="enrolment">
                    <strong>{programmeLabel[e.programme]}</strong>
                    <span className="muted">{e.tier} tier · since {shortDate(e.enrolledAt)}</span>
                  </div>
                ))}
              </div>
            </>
          )}
        </Loaded>
      </header>

      <div className="grid">
        <Panel title="Between visits" aside={<Loaded remote={alerts}>{(a: Alert[]) => {
          const open = a.filter((x) => x.status !== 'Closed');
          return open.length ? <Tag tone="high">{open.length} open {open.length === 1 ? 'alert' : 'alerts'}</Tag> : <Tag tone="inRange">Within thresholds</Tag>;
        }}</Loaded>}>
          <Loaded remote={alerts}>
            {(a: Alert[]) => a.filter((x) => x.status !== 'Closed').map((x) => (
              <div key={x.id} className={`alert tone-${alertTone[x.status]}`}>
                <div>
                  <strong>{kindLabel[x.kind]} threshold breached</strong>
                  <p className="muted">Observed value <span className="num">{x.observedValue}</span> · {x.readingIds.length} {x.readingIds.length === 1 ? 'reading' : 'readings'} attached · raised {shortDateTime(x.raisedAt)}</p>
                </div>
                <Tag tone={alertTone[x.status]}>{x.status}</Tag>
              </div>
            ))}
          </Loaded>
          <Loaded remote={readings} empty="No home readings yet.">
            {(rs: Reading[]) => {
              const byKind = Map.groupBy(rs, (r) => r.kind);
              return (
                <div className="readings">
                  {[...byKind].map(([kind, list]) => {
                    const latest = list[list.length - 1];
                    const previous = list.slice(-6, -1);
                    return (
                      <div key={kind} className="reading">
                        <p className="label">{kindLabel[kind]}</p>
                        <p className="value num">{readingText(latest)} <span className="unit">{latest.unit}</span></p>
                        <p className="muted">{shortDateTime(latest.recordedAt)} · {latest.source.toLowerCase()}</p>
                        {previous.length > 0 && (
                          <ol className="trend num" aria-label={`Previous ${kindLabel[kind]} readings`}>
                            {previous.map((r) => <li key={r.id}><span>{readingText(r)}</span><span className="muted">{shortDate(r.recordedAt)}</span></li>)}
                          </ol>
                        )}
                      </div>
                    );
                  })}
                </div>
              );
            }}
          </Loaded>
        </Panel>

        <Panel title="Open case">
          <Loaded remote={openCase}>
            {(c: Case | null) => c ? (
              <>
                <div className="case-line">
                  <Tag tone={priorityTone[c.priority]}>{c.priority}</Tag>
                  <span>{caseStateLabel[c.state]}</span>
                  <span className="muted">opened {shortDateTime(c.openedAt)}</span>
                  <span className="muted">{c.assignedTo ? `with ${c.assignedTo}` : 'unassigned'}</span>
                </div>
                <ul className="reason-list">
                  {c.reasons.map((r) => (
                    <li key={r.id}>
                      <span>{reasonText(r.code)}</span>
                      <span className="muted">{shortDate(r.observedAt)}{r.acknowledged ? ' · acknowledged' : ''}{r.alertClosed ? ' · alert closed' : ''}</span>
                    </li>
                  ))}
                </ul>
              </>
            ) : <p className="muted">No open case. Nothing on the worklist for this patient.</p>}
          </Loaded>
        </Panel>

        <Panel title="Epic chart" aside={<Loaded remote={epic}>{(e) => e.stale ? <Tag tone="medium">Stale</Tag> : <span className="muted">Read {shortDateTime(e.syncedAt)}</span>}</Loaded>}>
          <Loaded remote={epic}>
            {(e) => (
              <>
                {e.stale && <p className="ribbon" role="status">Epic has not been read since {shortDateTime(e.syncedAt)}. The chart may have changed; CareLoop will refresh it on the next poll.</p>}
                <dl className="facts">
                  <dt>Problems</dt>
                  <dd>{e.summary.conditions.map((c) => <div key={c.id}>{c.code.display ?? c.code.code}{c.onsetDate && <span className="muted"> · since {c.onsetDate.slice(0, 4)}</span>}</div>)}</dd>
                  <dt>Medications</dt>
                  <dd>{e.summary.medications.map((m) => <div key={m.id}>{m.medication.display ?? m.medication.code}{m.dosage && <span className="muted"> · {m.dosage}</span>}</div>)}</dd>
                  <dt>Recent results</dt>
                  <dd>{e.summary.vitals.map((v) => <div key={v.loinc}>{kindLabel[v.name as ReadingKind] ?? v.name} <span className="num">{v.systolic != null ? `${v.systolic}/${v.diastolic}` : v.value}</span>{v.unit && <span className="muted"> {v.unit}</span>}{v.effectiveAt && <span className="muted"> · {shortDate(v.effectiveAt)}</span>}</div>)}</dd>
                  <dt>Allergies</dt>
                  <dd>{e.summary.allergies.length ? e.summary.allergies.map((a) => <div key={a.id}>{a.code.display ?? a.code.code}{a.criticality && <span className="muted"> · {a.criticality}</span>}</div>) : <span className="muted">None recorded</span>}</dd>
                </dl>
              </>
            )}
          </Loaded>
        </Panel>

        <Panel title="Medicines">
          <Loaded remote={medicines} empty="No medicines recorded in CareLoop.">
            {(ms) => (
              <ul className="medicines">
                {ms.map((m) => (
                  <li key={m.id}>
                    <div><strong>{m.name}</strong> <span className="num">{m.dose}</span></div>
                    <div className="muted">
                      {m.schedule === 'Fixed' ? m.timesOfDay.map((t) => t.slice(0, 5)).join(', ') : m.schedule === 'AsNeeded' ? 'As needed' : 'Tapering'}
                      {m.highRisk && <> · <Tag tone="high">High risk</Tag></>}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </Loaded>
        </Panel>

        <Panel title="Chronic care review">
          <form className="review" onSubmit={(ev) => ev.preventDefault()} aria-describedby="review-note">
            <p id="review-note" className="muted">A structured review stored as an openEHR composition. The form arrives with the openEHR section; nothing is saved yet.</p>
            <label>Review type
              <select name="type" disabled><option>Between-visit review</option></select>
            </label>
            <label>Assessment
              <textarea name="assessment" rows={3} disabled placeholder="Not yet available" />
            </label>
            <button type="submit" className="button" disabled>Save review</button>
          </form>
        </Panel>
      </div>
    </>
  );
}
