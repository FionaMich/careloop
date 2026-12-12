import * as React from "react";
import { Row, age, byUrgency, matches, toRow } from "./rows";

type DataSet = ComponentFramework.PropertyTypes.DataSet;

export interface WorklistProps {
    dataset: DataSet;
    dark: boolean;
    open: (recordId: string) => void;
}

type Filter = "all" | "urgent" | "unassigned";
const FILTERS: [Filter, string][] = [["all", "All open"], ["urgent", "Urgent and high"], ["unassigned", "Unassigned"]];
const BANDS: [string, string, number][] = [["urgent", "Urgent", 3], ["high", "High", 2], ["medium", "Medium", 1], ["low", "Low", 0]];

export function Worklist({ dataset, dark, open }: WorklistProps) {
    const [filter, setFilter] = React.useState<Filter>("all");
    // Recomputed every render: the platform can hand back the same dataset object after a page loads.
    const rows = dataset.sortedRecordIds.map((id) => toRow(dataset.records[id])).sort(byUrgency);
    const shown = rows.filter((r) => matches(r, filter));
    const bands = BANDS.map(([tone, label, rank]) => ({ tone, label, n: rows.filter((r) => r.priorityRank === rank).length }));

    return (
        <div className="cl-wl" data-theme={dark ? "dark" : "light"}>
            <header className="cl-wl-head">
                <div>
                    <h1 className="cl-wl-title">
                        {rows.length === 0 ? "Nothing waiting" : `${rows.length} open ${rows.length === 1 ? "case" : "cases"}`}
                    </h1>
                    <p className="cl-wl-sub">Most urgent first, then longest waiting. Patients by id; names stay in the chart</p>
                </div>
                <span className="cl-wl-synthetic">Synthetic data</span>
            </header>

            {rows.length > 0 && (
                <section className="cl-wl-mix" aria-label="Open cases by priority">
                    <div className="cl-wl-mix-bar">
                        {bands.filter((b) => b.n > 0).map((b) => (
                            <span key={b.tone} className={`tone-${b.tone}`} style={{ flexGrow: b.n }} />
                        ))}
                    </div>
                    <ul className="cl-wl-mix-key">
                        {bands.map((b) => (
                            <li key={b.tone} className={`tone-${b.tone}`}>
                                <i aria-hidden="true" />{b.label}<b>{b.n}</b>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            <div className="cl-wl-bar" role="tablist" aria-label="Filter cases">
                {FILTERS.map(([f, label]) => (
                    <button key={f} role="tab" aria-selected={filter === f} className="cl-wl-tab" onClick={() => setFilter(f)}>
                        {label}<span className="cl-wl-count">{rows.filter((r) => matches(r, f)).length}</span>
                    </button>
                ))}
            </div>

            {shown.length === 0 ? (
                <p className="cl-wl-empty">
                    {rows.length === 0 ? "No open cases. Every alert has been closed" : "No cases match this filter"}
                </p>
            ) : (
                <table className="cl-wl-table">
                    <thead>
                        <tr>
                            <th scope="col">Priority</th>
                            <th scope="col">Patient</th>
                            <th scope="col">Programme</th>
                            <th scope="col">Why it is here</th>
                            <th scope="col">Owner</th>
                            <th scope="col" className="cl-wl-num">Waiting</th>
                        </tr>
                    </thead>
                    <tbody>{shown.map((r) => <CaseRow key={r.id} r={r} open={open} />)}</tbody>
                </table>
            )}
        </div>
    );
}

function CaseRow({ r, open }: { r: Row; open: (id: string) => void }) {
    const [first, ...rest] = r.reasons;
    return (
        <tr className={`cl-wl-row tone-${r.tone}`} tabIndex={0} onClick={() => open(r.id)}
            onKeyDown={(e) => e.key === "Enter" && open(r.id)} aria-label={`Open ${r.reference}, ${r.priority} priority`}>
            <td><span className="cl-wl-priority">{r.priority}</span></td>
            <td>
                <span className="cl-wl-id" title={r.patientId}>{r.patientId.slice(0, 8)}</span>
                <span className="cl-wl-line2">{r.reference}</span>
            </td>
            <td>
                {r.programme}
                {r.tier && <span className="cl-wl-line2">{r.tier} tier</span>}
            </td>
            <td className="cl-wl-why">
                {first ? (
                    <>
                        <span>{first.text}</span>
                        {first.code && <code className="cl-wl-code">{first.code}</code>}
                        <span className="cl-wl-line2">
                            {first.acknowledged ? "Acknowledged" : "Not yet acknowledged"}
                            {rest.length > 0 && ` · ${rest.length} more ${rest.length === 1 ? "reason" : "reasons"}`}
                        </span>
                    </>
                ) : <span className="cl-wl-line2">No reason recorded</span>}
            </td>
            <td>
                {r.assignedTo ? <span className="cl-wl-id">{r.assignedTo}</span> : <span className="cl-wl-unassigned">Unassigned</span>}
                <span className="cl-wl-line2">{r.state}</span>
            </td>
            <td className="cl-wl-num">{age(r.openedAt)}</td>
        </tr>
    );
}
