import { Text, View } from 'react-native';
import type { MedicineDay, SlotState } from '../domain/medicinesDue';
import { tokens as t, useTheme } from '../theme';
import { Card, Row, Small } from './index';

/** One segment per scheduled dose today, in time order, so the day reads at a glance. */
export function DoseProgress({ days, progress }: { days: MedicineDay[]; progress: { taken: number; reached: number; total: number } }) {
  const { c } = useTheme();
  const slots = days.flatMap((d) => d.slots).sort((a, b) => a.time.localeCompare(b.time));
  if (slots.length === 0) return null;
  const colour: Record<SlotState, string> = { taken: c.inRange, missed: c.medium, due: c.accent, later: c.line };
  const headline = progress.reached === 0 ? 'Nothing due yet today' : `${progress.taken} of ${progress.reached} ${progress.reached === 1 ? 'dose' : 'doses'} taken so far`;
  return (
    <Card tone="plain" style={{ gap: t.space2 }}>
      <Row>
        <Text style={{ fontSize: t.typeMdSize, fontWeight: '700', color: c.primary }}>{headline}</Text>
        <Small>{progress.total} today</Small>
      </Row>
      <View accessibilityRole="progressbar" accessibilityValue={{ min: 0, max: progress.total, now: progress.taken }} style={{ flexDirection: 'row', gap: 4 }}>
        {slots.map((s, i) => <View key={`${s.time}-${i}`} style={{ flex: 1, height: 8, borderRadius: 4, backgroundColor: colour[s.state] }} />)}
      </View>
      <Row style={{ justifyContent: 'flex-start', gap: t.space4 }}>
        {(['taken', 'due', 'missed', 'later'] as const).filter((k) => slots.some((s) => s.state === k)).map((k) => (
          <Row key={k} style={{ justifyContent: 'flex-start', gap: 6 }}>
            <View style={{ width: 8, height: 8, borderRadius: 4, backgroundColor: colour[k] }} />
            <Small>{{ taken: 'Taken', due: 'Due', missed: 'Missed', later: 'Later' }[k]}</Small>
          </Row>
        ))}
      </Row>
    </Card>
  );
}
