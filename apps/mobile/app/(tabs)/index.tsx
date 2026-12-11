import { useRouter } from 'expo-router';
import { Activity, Check, ChevronRight, ClipboardCheck, Inbox, Minus, TrendingDown, TrendingUp } from 'lucide-react-native';
import { useCallback, useState } from 'react';
import { Text, View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { useRecordDose } from '../../src/doses';
import { dayProgress, medicineDays, nextDose } from '../../src/domain/medicinesDue';
import { missedDoseHelp, type DoseHelp } from '../../src/domain/missedDose';
import { redFlag } from '../../src/domain/redFlags';
import { KIND_LABEL, type LocalReading, type MedicineResponse, type ReadingKind } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { DoseHelpSheet } from '../../src/ui/DoseHelpSheet';
import { DoseProgress } from '../../src/ui/DoseProgress';
import { ProfileButton } from '../../src/ui/ProfileButton';
import { KIND_ICON } from '../../src/ui/readingIcons';
import { Body, Button, Card, EmergencyBanner, Empty, Glyph, Row, Screen, SectionTitle, Small, SyncChip, fmtClock, fmtDate, fmtIn, fmtLongDate, fmtTime, showValue } from '../../src/ui';

const KINDS: ReadingKind[] = ['BloodPressure', 'HeartRate', 'Glucose', 'Weight'];

const greeting = (h = new Date().getHours()) => (h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening');
const isToday = (iso: string) => new Date(iso).toDateString() === new Date().toDateString();
const primaryValue = (r: LocalReading) => (r.kind === 'BloodPressure' ? r.systolic ?? 0 : r.value ?? 0);

export default function Today() {
  const { c } = useTheme();
  const router = useRouter();
  const { session, last, syncing, refresh } = useApp();
  const [readings] = useTable(useCallback((db, p) => db.readings.list(p), []), []);
  const [medicines] = useTable(useCallback((db, p) => db.carePlan.medicines(p), []), []);
  const [events] = useTable(useCallback((db, p) => db.medicineEvents.list(p), []), []);
  const [checkIns] = useTable(useCallback((db, p) => db.checkIns.list(p), []), []);
  const [help, setHelp] = useState<{ medicine: MedicineResponse; help: DoseHelp } | null>(null);
  const record = useRecordDose();

  const latest = KINDS.map((k) => readings.filter((r) => r.kind === k)).filter((rs) => rs.length > 0);
  const flagged = latest.map((rs) => ({ r: rs[0], reason: redFlag(rs[0]) })).find((x) => x.reason);
  const days = medicineDays(medicines, events);
  const dueNow = days.flatMap((d) => d.slots.filter((s) => s.state === 'due').map((slot) => ({ medicine: d.medicine, slot })))[0];
  const upcoming = medicines
    .map((m) => ({ m, at: nextDose(m) }))
    .filter((x): x is { m: MedicineResponse; at: Date } => !!x.at)
    .sort((a, b) => a.at.getTime() - b.at.getTime())[0];
  const unsynced = readings.filter((r) => !r.syncedAt).length;
  const lastCheckIn = checkIns[0];
  const checkInDue = !lastCheckIn || Date.now() - new Date(lastCheckIn.at).getTime() > 6 * 24 * 3600 * 1000;

  return (
    <Screen eyebrow={fmtLongDate()} title={`${greeting()}, ${session?.displayName ?? ''}`} right={<ProfileButton />} onRefresh={refresh} refreshing={syncing}>
      <SyncChip online={last ? last.online : null} pending={unsynced} />
      {flagged ? <EmergencyBanner reason={`${KIND_LABEL[flagged.r.kind]} ${showValue(flagged.r)} ${flagged.r.unit}: ${flagged.reason}`} /> : null}

      {dueNow ? (
        <Card tone="raised" style={{ borderColor: c.accent, borderWidth: 1.5 }}>
          <Small style={{ color: c.accent, fontWeight: '700' }}>Due now, {fmtClock(dueNow.slot.time)} dose</Small>
          <Text style={{ fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '800', color: c.primary }}>{dueNow.medicine.name} {dueNow.medicine.dose}</Text>
          <View style={{ flexDirection: 'row', gap: t.space2 }}>
            <View style={{ flex: 1 }}>
              <Button title="Taken" icon={Check} onPress={() => void record(dueNow.medicine, dueNow.slot.time, 'Taken')} testID="today-taken" />
            </View>
            <View style={{ flex: 1 }}>
              <Button
                title="Missed"
                kind="secondary"
                onPress={async () => {
                  await record(dueNow.medicine, dueNow.slot.time, 'Missed');
                  setHelp({ medicine: dueNow.medicine, help: missedDoseHelp(dueNow.medicine) });
                }}
              />
            </View>
          </View>
        </Card>
      ) : (
        <Card tone="ink">
          <Body onInk muted>{upcoming ? 'Next dose' : 'Medicines'}</Body>
          <Text style={{ fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '800', color: c.onPrimary }}>
            {upcoming ? `${upcoming.m.name} at ${fmtTime(upcoming.at)}` : medicines.length ? 'Nothing scheduled' : 'No medicines yet'}
          </Text>
          {upcoming ? <Body onInk muted>{fmtIn(upcoming.at)}. You are up to date until then.</Body> : null}
        </Card>
      )}

      <DoseProgress days={days} progress={dayProgress(days)} />

      <SectionTitle action={{ label: 'Add reading', onPress: () => router.navigate('/readings') }}>Latest readings</SectionTitle>
      {latest.length === 0 ? (
        <Empty icon={Activity}>No readings yet. Add your first one from the Readings tab.</Empty>
      ) : (
        <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: t.space3 }}>
          {latest.map(([r, previous]) => {
            const Icon = KIND_ICON[r.kind];
            const delta = previous ? primaryValue(r) - primaryValue(previous) : 0;
            const Trend = !previous || delta === 0 ? Minus : delta > 0 ? TrendingUp : TrendingDown;
            return (
              <Card key={r.id} tone="raised" style={{ flexBasis: '47%', flexGrow: 1, gap: t.space2 }} onPress={() => router.navigate('/readings')} accessibilityLabel={`${KIND_LABEL[r.kind]} ${showValue(r)} ${r.unit}`}>
                <Row>
                  <Glyph icon={Icon} size={34} tone={redFlag(r) ? 'high' : 'neutral'} />
                  <Trend size={18} color={c.textMuted} strokeWidth={2} />
                </Row>
                <Small>{KIND_LABEL[r.kind]}</Small>
                <View style={{ flexDirection: 'row', alignItems: 'baseline', gap: 4 }}>
                  <Text style={{ fontSize: 26, lineHeight: 30, fontWeight: '800', color: c.primary, fontVariant: ['tabular-nums'] }}>{showValue(r)}</Text>
                  <Small>{r.unit}</Small>
                </View>
                <Small>{isToday(r.recordedAt) ? `Today ${fmtTime(r.recordedAt)}` : fmtDate(r.recordedAt)}</Small>
              </Card>
            );
          })}
        </View>
      )}

      <SectionTitle>This week</SectionTitle>
      <Card tone={checkInDue ? 'raised' : 'plain'} onPress={() => router.navigate('/check-in')} accessibilityLabel="Weekly check-in">
        <Row>
          <Glyph icon={ClipboardCheck} tone={checkInDue ? 'accent' : 'inRange'} />
          <View style={{ flex: 1 }}>
            <Body style={{ fontWeight: '700' }}>{checkInDue ? 'Weekly check-in' : 'Check-in sent'}</Body>
            <Small>{checkInDue ? 'Four questions, about a minute' : `On ${fmtDate(lastCheckIn.at)}. Thank you.`}</Small>
          </View>
          <ChevronRight size={20} color={c.textMuted} />
        </Row>
      </Card>
      <Card onPress={() => router.navigate('/tracker')} accessibilityLabel="Results and referrals">
        <Row>
          <Glyph icon={Inbox} />
          <View style={{ flex: 1 }}>
            <Body style={{ fontWeight: '700' }}>Results and referrals</Body>
            <Small>Every flagged result stays open until someone closes it</Small>
          </View>
          <ChevronRight size={20} color={c.textMuted} />
        </Row>
      </Card>

      <DoseHelpSheet medicine={help?.medicine ?? null} help={help?.help ?? null} onClose={() => setHelp(null)} />
    </Screen>
  );
}
