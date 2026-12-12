// Due dates are judged on the coordinator's local calendar; pin a US zone so the test means the same everywhere.
process.env.TZ = "America/New_York";
import { test } from "node:test";
import assert from "node:assert/strict";
import { bucket, bySoonest, daysLeft, dueText, type Referral } from "./referrals.ts";

const now = new Date("2026-12-12T15:00Z");
const ref = (p: Partial<Referral>): Referral => ({ id: "1", title: "", patientId: "", specialty: "", urgency: "routine", urgencyLabel: "", stage: 0, acceptedBy: "", sentAt: null, dueBy: null, ...p });

test("days left count calendar days, so a referral due this morning is due today, not overdue", () => {
    assert.equal(daysLeft(new Date("2026-12-12T08:00Z"), now), 0);
    assert.equal(daysLeft(new Date("2026-12-11T23:00Z"), now), -1);
    assert.equal(daysLeft(new Date("2026-12-19T15:00Z"), now), 7);
    assert.equal(daysLeft(null, now), null);
});

test("an evening in New York is still the same day: due this morning reads due today, not overdue", () => {
    const evening = new Date("2026-12-13T01:00Z"); // 20:00 on 12 December in New York
    assert.equal(dueText(new Date("2026-12-12T15:00Z"), evening), "Due today");
    assert.equal(bucket(ref({ dueBy: new Date("2026-12-12T15:00Z") }), evening), "week");
});

test("buckets: overdue, due within a week, later", () => {
    assert.equal(bucket(ref({ dueBy: new Date("2026-12-04T11:00Z") }), now), "overdue");
    assert.equal(bucket(ref({ dueBy: new Date("2026-12-12T11:00Z") }), now), "week");
    assert.equal(bucket(ref({ dueBy: new Date("2026-12-19T11:00Z") }), now), "week");
    assert.equal(bucket(ref({ dueBy: new Date("2026-12-20T11:00Z") }), now), "later");
    assert.equal(bucket(ref({ dueBy: null }), now), "later");
});

test("due text reads the way a coordinator says it", () => {
    assert.equal(dueText(new Date("2026-12-04T11:00Z"), now), "8 days overdue");
    assert.equal(dueText(new Date("2026-12-11T11:00Z"), now), "1 day overdue");
    assert.equal(dueText(new Date("2026-12-12T20:00Z"), now), "Due today");
    assert.equal(dueText(new Date("2026-12-13T11:00Z"), now), "Due in 1 day");
    assert.equal(dueText(null, now), "No due date");
});

test("soonest due first, urgent ahead of routine on the same date, undated last", () => {
    const d = new Date("2026-12-14T11:00Z");
    const list = [ref({ id: "none" }), ref({ id: "routine", dueBy: d }), ref({ id: "urgent", dueBy: d, urgency: "urgent" }), ref({ id: "early", dueBy: new Date("2026-12-01T11:00Z") })];
    assert.deepEqual(list.sort(bySoonest).map((r) => r.id), ["early", "urgent", "routine", "none"]);
});
