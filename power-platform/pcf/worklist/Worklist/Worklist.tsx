import * as React from "react";
import { Row, age, byUrgency, matches, toRow } from "./rows";

type DataSet = ComponentFramework.PropertyTypes.DataSet;

export interface WorklistProps {
    dataset: DataSet;
    dark: boolean;
    open: (recordId: string) => void;
}

type Filter = "all" | "urgent" | "unassigned";

export function Worklist({ dataset, dark, open }: WorklistProps) {
    const [filter, setFilter] = React.useState<Filter>("all");
    const rows = React.useMemo(
        () => dataset.sortedRecordIds.map((id) => toRow(dataset.records[id])).sort(byUrgency),
        [dataset],
    );
    const shown = rows.filter((r) => matches(r, filter));
    const count = (min: number, max: number) => rows.filter((r) => r.priorityRank >= min && r.priorityRank <= max).length;

    return (
        <div className="cl-wl" data-theme={dark ? "dark" : "light"}>
            <header className="cl-wl-head">
                <div>
                    <p className="cl-wl-eyebrow">Care team worklist</p>
                    <h1 className="cl-wl-title">
                        {rows.length === 0 ? "Nothing waiting" : `${rows.length} ${rows.length === 1 ? "case" : "cases"} waiting`}
                    </h1>
                    <p className="cl-wl-sub">Most urgent first. Patients appear by id; names live in the chart, not here.</p>
                </div>
                <div className="cl-wl-stats" aria-label="Cases by priority">
                    <Stat label="Urgent" n={count(3, 3)} tone="high" />
                    <Stat label="High" n={count(2, 2)} tone="high" />
                    <Stat label="Medium" n={count(1, 1)} tone="medium" />
                    <Stat label="Low" n={count(0, 0)} tone="low" />
                </div>
            </header>

            <div className="cl-wl-bar">
                <div className="cl-wl-chips" role="tablist" aria-label="Filter">
                    {(["all", "urgent", "unassigned"] as Filter[]).map((f) => (
                        <button key={f} role="tab" aria-selected={filter === f} className="cl-wl-chip" onClick={() => setFilter(f)}>
                            {f === "all" ? "All" : f === "urgent" ? "Urgent and high" : "Unassigned"}
                        </button>
                    ))}
                </div>
                <span className="cl-wl-synthetic">Synthetic data</span>
            </div>

            {shown.length === 0 ? (
                <p className="cl-wl-empty">
                    {rows.length === 0 ? "No open cases. Every alert has been closed." : "No cases match this filter."}
                </p>
            ) : (
                <table className="cl-wl-table">
                    <thead>
                        <tr>
                            <th scope="col">Priority</th>
                            <th scope="col">Patient</th>
                            <th scope="col">Programme</th>
                            <th scope="col">Why it is here</th>
                            <th scope="col">State</th>
                            <th scope="col" className="cl-wl-num">Waiting</th>
                        </tr>
                    </thead>
                    <tbody>
                        {shown.map((r) => (
                            <tr key={r.id} className={`cl-wl-row tone-${r.tone}`} tabIndex={0} onClick={() => open(r.id)}
                                onKeyDown={(e) => e.key === "Enter" && open(r.id)} aria-label={`Open ${r.reference}`}>
                                <td><span className={`cl-wl-tag tone-${r.tone}`}>{r.priority}</span></td>
                                <td>
                                    <span className="cl-wl-id" title={r.patientId}>{r.patientId.slice(0, 8)}</span>
                                    <span className="cl-wl-muted"> · {r.reference}</span>
                                </td>
                                <td>{r.programme}{r.tier && <span className="cl-wl-muted"> · {r.tier} tier</span>}</td>
                                <td>
                                    <ul className="cl-wl-reasons">{r.reasons.map((x, i) => <li key={i}>{x}</li>)}</ul>
                                </td>
                                <td>{r.state}{r.assignedTo ? <span className="cl-wl-muted"> · {r.assignedTo}</span> : <span className="cl-wl-muted"> · unassigned</span>}</td>
                                <td className="cl-wl-num">{age(r.openedAt)}</td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            )}
        </div>
    );
}

const Stat = ({ label, n, tone }: { label: string; n: number; tone: string }) => (
    <div className={`cl-wl-stat tone-${tone}`}>
        <span className="cl-wl-stat-n">{n}</span>
        <span className="cl-wl-stat-l">{label}</span>
    </div>
);
