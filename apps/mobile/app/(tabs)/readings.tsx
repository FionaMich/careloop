import { Activity, Check, CloudUpload } from 'lucide-react-native';
import { Fragment, useCallback, useState } from 'react';
import { Text, View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { redFlag } from '../../src/domain/redFlags';
import { KIND_LABEL, UNIT, type LocalReading, type ReadingKind, type RecordReadingRequest } from '../../src/domain/types';
import { recordReading } from '../../src/sync/sync';
import { tokens as t, useTheme } from '../../src/theme';
import { success } from '../../src/ui/haptics';
import { ProfileButton } from '../../src/ui/ProfileButton';
import { Button, Card, Choice, Divider, EmergencyBanner, Empty, Field, Glyph, Pill, Row, Screen, SectionTitle, Small, fmtDate, fmtLongDate, fmtTime, showValue } from '../../src/ui';
import { KIND_ICON } from '../../src/ui/readingIcons';

const SHORT: Record<ReadingKind, string> = { BloodPressure: 'Blood pressure', HeartRate: 'Pulse', Glucose: 'Glucose', Weight: 'Weight' };
const ORDER: ReadingKind[] = ['BloodPressure', 'HeartRate', 'Glucose', 'Weight'];
const KINDS = ORDER.map((k) => ({ value: k, label: SHORT[k], icon: KIND_ICON[k] }));

export default function Readings() {
  const { db, session, syncing, refresh, changed } = useApp();
  const [readings] = useTable(useCallback((d, p) => d.readings.list(p), []), []);
  const [kind, setKind] = useState<ReadingKind>('BloodPressure');
  const [systolic, setSystolic] = useState('');
  const [diastolic, setDiastolic] = useState('');
  const [value, setValue] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [flag, setFlag] = useState<string | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function save() {
    if (!db || !session) return;
    setError(null);
    setSaved(null);
    const n = (s: string) => (s.trim() === '' ? NaN : Number(s.replace(',', '.')));
    const reading: RecordReadingRequest = {
      id: crypto.randomUUID(),
      patientId: session.patientId,
      kind,
      unit: UNIT[kind],
      recordedAt: new Date().toISOString(),
      source: 'Home',
      ...(kind === 'BloodPressure' ? { systolic: n(systolic), diastolic: n(diastolic) } : { value: n(value) }),
    };
    const numbers = kind === 'BloodPressure' ? [reading.systolic, reading.diastolic] : [reading.value];
    if (numbers.some((x) => !Number.isFinite(x) || (x as number) <= 0) || (kind === 'BloodPressure' && !numbers.every(Number.isInteger))) {
      setError(kind === 'BloodPressure' ? 'Enter both numbers as whole numbers.' : `Enter a number in ${UNIT[kind]}.`);
      return;
    }
    setBusy(true);
    try {
      // Red flags are decided here, on the device, before anything is stored or sent. The assistant never sees this reading.
      setFlag(redFlag(reading));
      await recordReading(db, reading);
      setSystolic('');
      setDiastolic('');
      setValue('');
      setSaved(`${SHORT[kind]} ${showValue(reading)} ${reading.unit} saved`);
      success();
      changed();
      void refresh();
    } finally {
      setBusy(false);
    }
  }

  const ofKind = readings.filter((r) => r.kind === kind);

  return (
    <Screen eyebrow={fmtLongDate()} title="Readings" subtitle="Saved on your phone first, then sent to your care team." right={<ProfileButton />} onRefresh={refresh} refreshing={syncing}>
      {flag ? <EmergencyBanner reason={flag} /> : null}

      <Choice options={KINDS} value={kind} wrap onChange={(k) => { setKind(k); setError(null); setSaved(null); }} />

      <Card tone="raised">
        {kind === 'BloodPressure' ? (
          <View style={{ flexDirection: 'row', gap: t.space3, alignItems: 'flex-start' }}>
            <View style={{ flex: 1 }}>
              <Field label="Top number" hint="Systolic, mmHg" value={systolic} onChangeText={setSystolic} keyboardType="number-pad" placeholder="120" testID="systolic" maxLength={3} />
            </View>
            <View style={{ flex: 1 }}>
              <Field label="Bottom number" hint="Diastolic, mmHg" value={diastolic} onChangeText={setDiastolic} keyboardType="number-pad" placeholder="80" testID="diastolic" maxLength={3} />
            </View>
          </View>
        ) : (
          <Field label={`${KIND_LABEL[kind]} (${UNIT[kind]})`} value={value} onChangeText={setValue} keyboardType="decimal-pad" placeholder={kind === 'Glucose' ? '5.5' : kind === 'Weight' ? '72.0' : '70'} testID="value" maxLength={6} />
        )}
        {error ? <Small style={{ color: '#B83E29' }}>{error}</Small> : null}
        <Button title="Save reading" icon={Check} onPress={save} busy={busy} testID="save-reading" />
        {saved ? <Pill tone="inRange" icon={Check}>{saved}</Pill> : null}
      </Card>

      {ofKind.length > 1 ? <Trend readings={ofKind.slice(0, 7).reverse()} /> : null}

      <SectionTitle>History</SectionTitle>
      {readings.length === 0 ? (
        <Empty icon={Activity}>No readings yet. Your first one appears here.</Empty>
      ) : (
        <Card tone="plain" style={{ gap: 0, paddingVertical: t.space1 }}>
          {readings.slice(0, 30).map((r, i) => (
            <Fragment key={r.id}>
              {i > 0 ? <Divider /> : null}
              <HistoryRow r={r} />
            </Fragment>
          ))}
        </Card>
      )}
    </Screen>
  );
}

function HistoryRow({ r }: { r: LocalReading }) {
  const { c } = useTheme();
  const flagged = !!redFlag(r);
  return (
    <Row style={{ paddingVertical: t.space3 }}>
      <Glyph icon={KIND_ICON[r.kind]} size={36} tone={flagged ? 'high' : 'neutral'} />
      <View style={{ flex: 1 }}>
        <Small>{SHORT[r.kind]}</Small>
        <Text style={{ fontSize: t.typeLgSize, fontWeight: '800', color: c.primary, fontVariant: ['tabular-nums'] }}>
          {showValue(r)} <Text style={{ fontSize: t.typeSmSize, fontWeight: '500', color: c.textMuted }}>{r.unit}</Text>
        </Text>
      </View>
      <View style={{ alignItems: 'flex-end', gap: 4 }}>
        <Small>{fmtDate(r.recordedAt)}, {fmtTime(r.recordedAt)}</Small>
        {r.syncedAt ? <Pill tone="neutral" icon={Check}>Sent</Pill> : <Pill tone="low" icon={CloudUpload}>Waiting</Pill>}
      </View>
    </Row>
  );
}

/** The last seven readings of one kind as bars, scaled between their own lowest and highest, oldest on the left. */
function Trend({ readings }: { readings: LocalReading[] }) {
  const { c } = useTheme();
  const v = (r: LocalReading) => (r.kind === 'BloodPressure' ? r.systolic ?? 0 : r.value ?? 0);
  const values = readings.map(v);
  const lo = Math.min(...values);
  const hi = Math.max(...values);
  const h = (x: number) => 28 + (hi === lo ? 40 : ((x - lo) / (hi - lo)) * 56);
  return (
    <Card tone="plain">
      <Row>
        <Small muted={false} style={{ fontWeight: '700' }}>Last {readings.length} {readings[0].kind === 'BloodPressure' ? 'blood pressure readings (top number)' : SHORT[readings[0].kind].toLowerCase() + ' readings'}</Small>
      </Row>
      <View accessibilityLabel={`Trend: ${readings.map(showValue).join(', ')}`} style={{ flexDirection: 'row', alignItems: 'flex-end', gap: t.space2, height: 100 }}>
        {readings.map((r, i) => (
          <View key={r.id} style={{ flex: 1, alignItems: 'center', gap: 4 }}>
            <Text style={{ fontSize: 10, color: c.textMuted, fontVariant: ['tabular-nums'] }}>{v(r)}</Text>
            <View style={{ width: '100%', height: h(v(r)), borderRadius: 6, backgroundColor: redFlag(r) ? c.high : i === readings.length - 1 ? c.primary : c.lineStrong }} />
          </View>
        ))}
      </View>
    </Card>
  );
}
