import { test } from "node:test";
import assert from "node:assert/strict";
import { age, byUrgency, matches, type Row } from "./rows.ts";

const row = (p: Partial<Row>): Row => ({ id: "1", reference: "", priority: "", priorityRank: 0, tone: "low", patientId: "", programme: "", tier: "", state: "", assignedTo: "", reasons: [], openedAt: null, ...p });

test("most urgent first, then the one waiting longest", () => {
    const rows = [row({ id: "lowNew", priorityRank: 0, openedAt: new Date("2026-12-10T10:00Z") }),
        row({ id: "urgentNew", priorityRank: 3, openedAt: new Date("2026-12-10T10:00Z") }),
        row({ id: "urgentOld", priorityRank: 3, openedAt: new Date("2026-12-10T08:00Z") })];
    assert.deepEqual(rows.sort(byUrgency).map((r) => r.id), ["urgentOld", "urgentNew", "lowNew"]);
});

test("waiting time reads in minutes, hours, then days", () => {
    const now = new Date("2026-12-10T12:00Z");
    assert.equal(age(new Date("2026-12-10T11:35Z"), now), "25 min");
    assert.equal(age(new Date("2026-12-10T05:00Z"), now), "7 h");
    assert.equal(age(new Date("2026-12-04T12:00Z"), now), "6 d");
    assert.equal(age(null, now), "");
});

test("filters: urgent keeps high and urgent, unassigned keeps empty staff ids", () => {
    assert.equal(matches(row({ priorityRank: 2 }), "urgent"), true);
    assert.equal(matches(row({ priorityRank: 1 }), "urgent"), false);
    assert.equal(matches(row({ assignedTo: "" }), "unassigned"), true);
    assert.equal(matches(row({ assignedTo: "nurse-01" }), "unassigned"), false);
    assert.equal(matches(row({ assignedTo: "nurse-01" }), "all"), true);
});
