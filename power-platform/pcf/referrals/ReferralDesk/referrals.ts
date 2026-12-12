type EntityRecord = ComponentFramework.PropertyHelper.DataSetApi.EntityRecord;

// Option values share the publisher's 54321 prefix; the last digit is the order in care-coordination.
export const STAGES = ["Sent", "Accepted", "Seen", "Closed"] as const;
const URGENCY = ["routine", "soon", "urgent"] as const;
const DAY = 86_400_000;

export type Bucket = "overdue" | "week" | "later";

export interface Referral {
    id: string;
    title: string;
    patientId: string;
    specialty: string;
    urgency: (typeof URGENCY)[number];
    urgencyLabel: string;
    stage: number;
    acceptedBy: string;
    sentAt: Date | null;
    dueBy: Date | null;
}

const date = (v: unknown) => (v ? new Date(v as string) : null);

export function toReferral(r: EntityRecord): Referral {
    const text = (c: string): string => r.getFormattedValue(c) ?? "";
    const urgency = r.getValue("cl_urgency") as number | null;
    const status = r.getValue("cl_status") as number | null;
    return {
        id: r.getRecordId(),
        title: text("cl_name"),
        patientId: text("cl_patientid"),
        specialty: text("cl_specialty"),
        urgency: URGENCY[urgency == null ? 0 : urgency % 10] ?? "routine",
        urgencyLabel: text("cl_urgency") || "Routine",
        stage: status == null ? 0 : status % 10 < STAGES.length ? status % 10 : -1,
        acceptedBy: text("cl_acceptedby"),
        sentAt: date(r.getValue("cl_sentat")),
        dueBy: date(r.getValue("cl_dueby")),
    };
}

// Whole days until due, counted from the coordinator's local midnight so "today" stays today all evening.
export function daysLeft(due: Date | null, now = new Date()): number | null {
    if (!due) return null;
    const midnight = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
    return Math.round((midnight(due) - midnight(now)) / DAY);
}

export function bucket(r: Referral, now = new Date()): Bucket {
    const d = daysLeft(r.dueBy, now);
    if (d == null) return "later";
    return d < 0 ? "overdue" : d <= 7 ? "week" : "later";
}

export function dueText(due: Date | null, now = new Date()): string {
    const d = daysLeft(due, now);
    if (d == null) return "No due date";
    if (d < 0) return `${-d} ${d === -1 ? "day" : "days"} overdue`;
    if (d === 0) return "Due today";
    return `Due in ${d} ${d === 1 ? "day" : "days"}`;
}

// Soonest due first; urgent before routine on the same day.
export const bySoonest = (a: Referral, b: Referral) =>
    (a.dueBy?.getTime() ?? Infinity) - (b.dueBy?.getTime() ?? Infinity) || URGENCY.indexOf(b.urgency) - URGENCY.indexOf(a.urgency);
