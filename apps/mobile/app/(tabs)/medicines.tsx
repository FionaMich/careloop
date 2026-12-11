import { Check, CircleAlert, Clock, HandHelping, Pill as PillIcon, Plus, ShieldAlert, X } from 'lucide-react-native';
import { useCallback, useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { useRecordDose } from '../../src/doses';
import { dayProgress, medicineDays, type DoseSlot, type MedicineDay } from '../../src/domain/medicinesDue';
import { extraDoseHelp, missedDoseHelp, type DoseHelp } from '../../src/domain/missedDose';
import type { MedicineResponse } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { DoseHelpSheet } from '../../src/ui/DoseHelpSheet';
import { ProfileButton } from '../../src/ui/ProfileButton';
import { Body, Button, Card, Empty, Glyph, Pill, Row, Screen, Small, fmtClock, fmtLongDate, fmtTime, tap } from '../../src/ui';
import { DoseProgress } from '../../src/ui/DoseProgress';

export default function Medicines() {
  const { syncing, refresh } = useApp();
  const [medicines] = useTable(useCallback((d, p) => d.carePlan.medicines(p), []), []);
  const [events] = useTable(useCallback((d, p) => d.medicineEvents.list(p), []), []);
  const [help, setHelp] = useState<{ medicine: MedicineResponse; help: DoseHelp } | null>(null);
  const record = useRecordDose();

  const days = medicineDays(medicines, events);
  const progress = dayProgress(days);

  return (
    <Screen
      eyebrow={fmtLongDate()}
      title="Medicines"
      subtitle="Your plan comes from your care team. Mark each dose as you take it."
      right={<ProfileButton />}
      onRefresh={refresh}
      refreshing={syncing}
    >
      {days.length === 0 ? <Empty icon={PillIcon}>No medicines on your plan yet. Pull down to refresh once you are online.</Empty> : <DoseProgress days={days} progress={progress} />}

      {days.map((day) => (
        <MedicineCard
          key={day.medicine.id}
          day={day}
          onRecord={async (slot, kind) => {
            await record(day.medicine, slot, kind);
            if (kind === 'Missed') setHelp({ medicine: day.medicine, help: missedDoseHelp(day.medicine) });
          }}
          onHelp={() => setHelp({ medicine: day.medicine, help: missedDoseHelp(day.medicine) })}
          onExtra={async () => {
            await record(day.medicine, null, 'Extra');
            setHelp({ medicine: day.medicine, help: extraDoseHelp() });
          }}
        />
      ))}

      <DoseHelpSheet medicine={help?.medicine ?? null} help={help?.help ?? null} onClose={() => setHelp(null)} />
    </Screen>
  );
}

function scheduleText(m: MedicineResponse) {
  if (m.schedule === 'AsNeeded') return 'As needed';
  if (m.schedule === 'Tapering') return 'Tapering dose, your care team sets each step';
  const n = m.timesOfDay.length;
  return `${n === 1 ? 'Once' : n === 2 ? 'Twice' : `${n} times`} a day`;
}

function MedicineCard({ day, onRecord, onHelp, onExtra }: { day: MedicineDay; onRecord: (slot: string | null, kind: 'Taken' | 'Missed') => void; onHelp: () => void; onExtra: () => void }) {
  const { c } = useTheme();
  const { medicine, slots, unscheduled } = day;
  const anyDue = slots.some((s) => s.state === 'due');
  const extra = unscheduled.find((e) => e.kind === 'Extra');
  return (
    <Card tone="raised" style={anyDue ? { borderColor: c.accent } : undefined}>
      <Row style={{ justifyContent: 'flex-start', alignItems: 'flex-start' }}>
        <Glyph icon={PillIcon} tone={anyDue ? 'accent' : 'neutral'} size={44} />
        <View style={{ flex: 1, gap: 2 }}>
          <Text style={{ fontSize: t.typeLgSize, lineHeight: t.typeLgLine, fontWeight: '800', color: c.primary }}>{medicine.name}</Text>
          <Small>{medicine.dose} · {scheduleText(medicine)}</Small>
          {medicine.highRisk ? <View style={{ marginTop: t.space1 }}><Pill tone="medium" icon={ShieldAlert}>Care team decides on missed doses</Pill></View> : null}
        </View>
      </Row>

      {slots.length > 0 ? (
        <View style={{ gap: t.space2 }}>
          {slots.map((slot) => <SlotRow key={slot.time} slot={slot} name={medicine.name} onRecord={(k) => onRecord(slot.time, k)} />)}
        </View>
      ) : (
        <View style={{ gap: t.space2 }}>
          {unscheduled.filter((e) => e.kind === 'Taken').map((e) => (
            <Row key={e.id} style={{ justifyContent: 'flex-start' }}>
              <Check size={16} color={c.inRange} strokeWidth={2.5} />
              <Small muted={false}>Taken at {fmtTime(e.at)}</Small>
            </Row>
          ))}
          <Button title="Record a dose" kind="secondary" icon={Plus} onPress={() => onRecord(null, 'Taken')} />
        </View>
      )}

      {extra ? <Pill tone="high" icon={CircleAlert}>Extra dose reported {fmtTime(extra.at)}, care team to call</Pill> : null}

      <View style={{ flexDirection: 'row', gap: t.space4, paddingTop: t.space1, borderTopWidth: 1, borderTopColor: c.line }}>
        <Link icon={HandHelping} label="Missed dose help" onPress={onHelp} />
        <Link icon={CircleAlert} label="Took too much?" onPress={onExtra} />
      </View>
    </Card>
  );
}

function SlotRow({ slot, name, onRecord }: { slot: DoseSlot; name: string; onRecord: (kind: 'Taken' | 'Missed') => void }) {
  const { c } = useTheme();
  const [editing, setEditing] = useState(false);
  const open = slot.state === 'due' || editing;
  return (
    <View style={{ backgroundColor: c.paper, borderRadius: t.radiusMd, borderWidth: 1, borderColor: slot.state === 'due' ? c.accent : c.line, padding: t.space3, gap: t.space3 }}>
      <Row>
        <Row style={{ justifyContent: 'flex-start', gap: t.space2 }}>
          <Clock size={16} color={c.textMuted} strokeWidth={2} />
          <Text style={{ fontSize: t.typeLgSize, fontWeight: '800', color: c.primary, fontVariant: ['tabular-nums'] }}>{fmtClock(slot.time)}</Text>
        </Row>
        {slot.state === 'taken' ? (
          <Pressable accessibilityRole="button" accessibilityLabel={`Change the ${slot.time} dose`} onPress={() => { tap(); setEditing((e) => !e); }}>
            <Pill tone="inRange" icon={Check}>Taken {fmtTime(slot.event!.at)}</Pill>
          </Pressable>
        ) : slot.state === 'missed' ? (
          <Pressable accessibilityRole="button" accessibilityLabel={`Change the ${slot.time} dose`} onPress={() => { tap(); setEditing((e) => !e); }}>
            <Pill tone="medium" icon={X}>Missed</Pill>
          </Pressable>
        ) : slot.state === 'due' ? (
          <Pill tone="high">Due now</Pill>
        ) : (
          <Pill tone="neutral">Later today</Pill>
        )}
      </Row>
      {open ? (
        <View style={{ flexDirection: 'row', gap: t.space2 }}>
          <View style={{ flex: 1 }}>
            <Button title="Taken" icon={Check} onPress={() => { setEditing(false); onRecord('Taken'); }} testID={`taken-${name}-${slot.time}`} />
          </View>
          <View style={{ flex: 1 }}>
            <Button title="Missed" kind="secondary" onPress={() => { setEditing(false); onRecord('Missed'); }} testID={`missed-${name}-${slot.time}`} />
          </View>
        </View>
      ) : null}
    </View>
  );
}

function Link({ icon: Icon, label, onPress }: { icon: typeof Check; label: string; onPress: () => void }) {
  const { c } = useTheme();
  return (
    <Pressable accessibilityRole="button" hitSlop={10} onPress={() => { tap(); onPress(); }} style={({ pressed }) => ({ flexDirection: 'row', alignItems: 'center', gap: 6, paddingVertical: t.space2, opacity: pressed ? 0.6 : 1 })}>
      <Icon size={16} color={c.primary} strokeWidth={2} />
      <Text style={{ fontSize: t.typeSmSize, fontWeight: '700', color: c.primary }}>{label}</Text>
    </Pressable>
  );
}
