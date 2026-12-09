import { Link } from 'react-router';
import { api, type Case } from '../api';
import { shortDate, useRemote } from '../hooks';
import { caseStateLabel, Loaded, priorityTone, programmeLabel, reasonText, Tag } from '../ui';

// care-coordination already orders by priority then age; the table keeps that order.
export function Worklist() {
  const worklist = useRemote(() => api.worklist(), []);
  return (
    <>
      <div className="page-head">
        <div>
          <h1>Worklist</h1>
          <p className="muted">Live cases, most urgent first. Names are shown on the patient view, not here.</p>
        </div>
      </div>
      <section className="panel table-panel" aria-label="Open cases">
        <Loaded remote={worklist} empty="No open cases. Every alert has been closed.">
          {(cases: Case[]) => (
            <table className="worklist">
              <thead>
                <tr>
                  <th scope="col">Priority</th>
                  <th scope="col">Patient</th>
                  <th scope="col">Programme</th>
                  <th scope="col">Why it is here</th>
                  <th scope="col">State</th>
                  <th scope="col" className="num">Opened</th>
                </tr>
              </thead>
              <tbody>
                {cases.map((c) => (
                  <tr key={c.id}>
                    <td><Tag tone={priorityTone[c.priority]}>{c.priority}</Tag></td>
                    <td><Link to={`/patients/${c.patientId}`} className="row-link">Open patient</Link></td>
                    <td>{c.programme ? programmeLabel[c.programme] ?? c.programme : <span className="muted">Not enrolled</span>}{c.tier && <span className="muted"> · {c.tier} tier</span>}</td>
                    <td>
                      <ul className="reasons">
                        {c.reasons.map((r) => <li key={r.id} className={r.acknowledged ? 'muted' : undefined}>{reasonText(r.code)}</li>)}
                      </ul>
                    </td>
                    <td>{caseStateLabel[c.state]}{c.assignedTo && <span className="muted"> · {c.assignedTo}</span>}</td>
                    <td className="num">{shortDate(c.openedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Loaded>
      </section>
    </>
  );
}
