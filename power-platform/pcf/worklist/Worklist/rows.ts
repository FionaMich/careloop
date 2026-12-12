type EntityRecord = ComponentFramework.PropertyHelper.DataSetApi.EntityRecord;

// Option values share the publisher's 54321 prefix; the last digit is the enum order from care-coordination.
const PRIORITY_TONE: Record<number, string> = { 0: "low", 1: "medium", 2: "high", 3: "urgent" };
const PRIORITY_RANK = (v: number | null) => (v == null ? -1 : v % 10);

export interface Reason {
    text: string;
    code: string;
    acknowledged: boolean;
}

// care-coordination writes each reason as "Text (RULE-CODE)" with an optional " acknowledged" suffix.
export function parseReason(raw: string): Reason | null {
    const s = raw.trim();
    if (!s) return null;
    const m = /^(.*?)\s*\(([^)]+)\)\s*(acknowledged)?$/.exec(s);
    return m ? { text: m[1], code: m[2], acknowledged: !!m[3] } : { text: s, code: "", acknowledged: false };
}

export interface Row {
    id: string;
    reference: string;
    priority: string;
    priorityRank: number;
    tone: string;
    patientId: string;
    programme: string;
    tier: string;
    state: string;
    assignedTo: string;
    reasons: Reason[];
    openedAt: Date | null;
}

export function toRow(r: EntityRecord): Row {
    const text = (c: string): string => r.getFormattedValue(c) ?? "";
    const raw = (c: string) => r.getValue(c);
    const priorityValue = raw("cl_priority") as number | null;
    const opened = raw("cl_openedat") as string | Date | null;
    return {
        id: r.getRecordId(),
        reference: text("cl_name"),
        priority: text("cl_priority") || "Unranked",
        priorityRank: PRIORITY_RANK(priorityValue),
        tone: PRIORITY_TONE[PRIORITY_RANK(priorityValue)] ?? "neutral",
        patientId: text("cl_patientid"),
        programme: text("cl_programme") || "Not enrolled",
        tier: text("cl_tier"),
        state: text("cl_state"),
        assignedTo: text("cl_assignedto"),
        reasons: text("cl_reasonsummary").split(";").map(parseReason).filter((x): x is Reason => x !== null),
        openedAt: opened ? new Date(opened) : null,
    };
}

// Most urgent first, then oldest first: the same order care-coordination serves.
export const byUrgency = (a: Row, b: Row) =>
    b.priorityRank - a.priorityRank || (a.openedAt?.getTime() ?? 0) - (b.openedAt?.getTime() ?? 0);

export function age(from: Date | null, now = new Date()): string {
    if (!from) return "";
    const minutes = Math.max(0, Math.round((now.getTime() - from.getTime()) / 60000));
    if (minutes < 60) return `${minutes} min`;
    const hours = Math.round(minutes / 60);
    if (hours < 48) return `${hours} h`;
    return `${Math.round(hours / 24)} d`;
}

export const matches = (row: Row, filter: "all" | "urgent" | "unassigned") =>
    filter === "all" || (filter === "urgent" ? row.priorityRank >= 2 : !row.assignedTo);
