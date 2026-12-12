import * as React from "react";
import { Bucket, Referral, STAGES, bucket, bySoonest, dueText, toReferral } from "./referrals";

type DataSet = ComponentFramework.PropertyTypes.DataSet;

export interface ReferralDeskProps {
    dataset: DataSet;
    dark: boolean;
    open: (recordId: string) => void;
}

const GROUPS: [Bucket, string][] = [["overdue", "Overdue"], ["week", "Due this week"], ["later", "Later"]];

export function ReferralDesk({ dataset, dark, open }: ReferralDeskProps) {
    // Recomputed every render: the platform can hand back the same dataset object after a page loads.
    const now = new Date();
    const all = dataset.sortedRecordIds.map((id) => toReferral(dataset.records[id])).sort(bySoonest);
    const groups = GROUPS.map(([key, label]) => ({ key, label, items: all.filter((r) => bucket(r, now) === key) }));
    const total = groups.reduce((n, g) => n + g.items.length, 0);
    const awaiting = groups.reduce((n, g) => n + g.items.filter((r) => r.stage === 0).length, 0);

    return (
        <div className="cl-rd" data-theme={dark ? "dark" : "light"}>
            <header className="cl-rd-head">
                <div>
                    <h1 className="cl-rd-title">{total === 0 ? "No open referrals" : `${total} open ${total === 1 ? "referral" : "referrals"}`}</h1>
                    <p className="cl-rd-sub">
                        {groups[0].items.length} overdue · {awaiting} waiting for the receiving team to accept. Soonest due first
                    </p>
                </div>
                <span className="cl-rd-synthetic">Synthetic data</span>
            </header>

            {total === 0 && <p className="cl-rd-empty">Every referral has been seen and closed</p>}

            {groups.filter((g) => g.items.length > 0).map((g) => (
                <section key={g.key} className={`cl-rd-group is-${g.key}`} aria-label={g.label}>
                    <h2 className="cl-rd-group-title">{g.label}<span>{g.items.length}</span></h2>
                    <ol className="cl-rd-list">
                        {g.items.map((r) => <Item key={r.id} r={r} now={now} overdue={g.key === "overdue"} open={open} />)}
                    </ol>
                </section>
            ))}
        </div>
    );
}

function Item({ r, now, overdue, open }: { r: Referral; now: Date; overdue: boolean; open: (id: string) => void }) {
    return (
        <li className={`cl-rd-item urgency-${r.urgency}`} tabIndex={0} onClick={() => open(r.id)}
            onKeyDown={(e) => e.key === "Enter" && open(r.id)} aria-label={`Open referral ${r.title}`}>
            <div className="cl-rd-what">
                <span className="cl-rd-name">{r.title}</span>
                <span className="cl-rd-line2">
                    <span className="cl-rd-mono" title={r.patientId}>{r.patientId.slice(0, 8)}</span>
                    {r.sentAt && ` · sent ${r.sentAt.toLocaleDateString("en-GB", { day: "numeric", month: "short" })}`}
                </span>
            </div>
            <span className="cl-rd-urgency">{r.urgencyLabel}</span>
            <Track stage={r.stage} />
            <span className="cl-rd-who">
                {r.acceptedBy ? <span className="cl-rd-mono">{r.acceptedBy.split("@")[0]}</span> : <span className="cl-rd-line2">Not accepted yet</span>}
            </span>
            <span className={`cl-rd-due${overdue ? " is-late" : ""}`}>{dueText(r.dueBy, now)}</span>
        </li>
    );
}

// The referral's journey as four stops; filled up to where it is now.
const Track = ({ stage }: { stage: number }) => (
    <span className="cl-rd-track" role="img" aria-label={`Status ${STAGES[stage] ?? "unknown"}`}>
        {STAGES.map((s, i) => (
            <span key={s} className={`cl-rd-stop${i < stage ? " is-done" : i === stage ? " is-now" : ""}`}>
                <i aria-hidden="true" />{i === stage && <b>{s}</b>}
            </span>
        ))}
    </span>
);
