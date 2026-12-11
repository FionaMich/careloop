import { nextDose } from './medicinesDue';
import type { MedicineResponse } from './types';

/**
 * Missed-dose help comes only from an approved rule written from the medicine's official patient information.
 * The app adds one fact, when the next dose is due, and never a threshold of its own: "nearly time" is the patient's call or the care team's.
 * Every rule needs clinical sign-off before real use; these are written for the synthetic personas.
 */
export interface LabelRule {
  steps: string[];
  source: { name: string; url: string; reviewed: string };
}

export type DoseHelp =
  | { kind: 'rule'; rule: LabelRule; next: Date | null }
  | { kind: 'care-team'; why: 'high-risk' | 'no-approved-rule' | 'extra-dose' };

const NEVER_DOUBLE = 'Never take two doses to make up for the one you missed.';
const nhs = (slug: string, reviewed: string) => ({ name: 'NHS medicines information', url: `https://www.nhs.uk/medicines/${slug}/how-and-when-to-take-${slug}/`, reviewed });

const RULES: Record<string, (m: MedicineResponse) => LabelRule> = {
  amlodipine: () => ({
    steps: ['Skip the dose you missed.', 'Take your next dose at the usual time.', NEVER_DOUBLE],
    source: nhs('amlodipine', '2026-06-09'),
  }),
  furosemide: () => ({
    steps: ['Take it as soon as you remember.', 'If your next dose is nearly due, skip the missed one and take the next at the usual time.', NEVER_DOUBLE],
    source: nhs('furosemide', '2026-07-07'),
  }),
  metformin: (m) => ({
    steps:
      m.timesOfDay.length > 1
        ? ['If your next dose is nearly due, skip the dose you missed.', 'Take your next dose at the usual time.', NEVER_DOUBLE]
        : ['Take it as soon as you remember.', 'If your next dose is nearly due, skip the missed one and take the next at the usual time.', NEVER_DOUBLE],
    source: nhs('metformin', '2026-08-05'),
  }),
};

const generic = (name: string) => name.trim().split(/\s+/)[0].toLowerCase();

export function missedDoseHelp(medicine: MedicineResponse, now = new Date()): DoseHelp {
  // High-risk medicines (warfarin, tapering doses) always go to a person, even where a public leaflet has a rule.
  if (medicine.highRisk || medicine.schedule === 'Tapering') return { kind: 'care-team', why: 'high-risk' };
  const rule = RULES[generic(medicine.name)];
  return rule ? { kind: 'rule', rule: rule(medicine), next: nextDose(medicine, now) } : { kind: 'care-team', why: 'no-approved-rule' };
}

/** Taking too much is never handled by the app, whatever the medicine. */
export const extraDoseHelp = (): DoseHelp => ({ kind: 'care-team', why: 'extra-dose' });

// Synthetic contact for the demo: 555-01xx numbers are reserved for fiction.
export const CARE_TEAM_PHONE = '+15555550100';
export const CARE_TEAM_PHONE_LABEL = '(555) 555-0100';
