import { useCallback, useState } from 'react';
import { View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { redFlag } from '../../src/domain/redFlags';
import { KIND_LABEL, UNIT, type ReadingKind, type RecordReadingRequest } from '../../src/domain/types';
import { recordReading } from '../../src/sync/sync';
import { tokens as t } from '../../src/theme';
import { Big, Body, Button, Card, Choice, EmergencyBanner, Empty, Field, Pill, Row, Screen, SectionTitle, fmtDate, fmtTime, showValue } from '../../src/ui';

const KINDS = (Object.keys(KIND_LABEL) as ReadingKind[]).map((k) => ({ value: k, label: KIND_LABEL[k] }));

export default function Readings() {
  const { db, session, syncing, refresh } = useApp();
  const [readings, reload] = useTable(useCallback((d, p) => d.readings.list(p), []), []);
  const [kind, setKind] = useState<ReadingKind>('BloodPressure');
  const [systolic, setSystolic] = useState('');
  const [diastolic, setDiastolic] = useState('');
  const [value, setValue] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [flag, setFlag] = useState<string | null>(null);

  async function save() {
    if (!db || !session) return;
    setError(null);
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
    // Red flags are decided here, on the device, before anything is stored or sent. The assistant never sees this reading.
    setFlag(redFlag(reading));
    await recordReading(db, reading);
    setSystolic('');
    setDiastolic('');
    setValue('');
    await reload();
    void refresh();
  }

  return (
    <Screen title="Readings" subtitle="Saved on your phone first, then sent to your care team." onRefresh={refresh} refreshing={syncing}>
      {flag ? <EmergencyBanner reason={flag} /> : null}
      <Card>
        <Choice options={KINDS} value={kind} onChange={(k) => { setKind(k); setError(null); }} />
        {kind === 'BloodPressure' ? (
          <View style={{ flexDirection: 'row', gap: t.space3 }}>
            <View style={{ flex: 1 }}>
              <Field label="Systolic (mmHg)" value={systolic} onChangeText={setSystolic} keyboardType="number-pad" placeholder="120" testID="systolic" />
            </View>
            <View style={{ flex: 1 }}>
              <Field label="Diastolic (mmHg)" value={diastolic} onChangeText={setDiastolic} keyboardType="number-pad" placeholder="80" testID="diastolic" />
            </View>
          </View>
        ) : (
          <Field label={`${KIND_LABEL[kind]} (${UNIT[kind]})`} value={value} onChangeText={setValue} keyboardType="decimal-pad" placeholder={kind === 'Glucose' ? '5.5' : kind === 'Weight' ? '72.0' : '70'} testID="value" />
        )}
        {error ? <Body style={{ color: '#B83E29' }}>{error}</Body> : null}
        <Button title="Save reading" onPress={save} testID="save-reading" />
      </Card>

      <SectionTitle>History</SectionTitle>
      {readings.length === 0 ? <Empty>No readings yet.</Empty> : null}
      {readings.map((r) => (
        <Card key={r.id}>
          <Row>
            <View style={{ flex: 1 }}>
              <Body muted>{KIND_LABEL[r.kind]}</Body>
              <Big unit={r.unit}>{showValue(r)}</Big>
            </View>
            <View style={{ alignItems: 'flex-end', gap: t.space1 }}>
              <Body muted style={{ fontSize: t.typeSmSize }}>{fmtDate(r.recordedAt)} {fmtTime(r.recordedAt)}</Body>
              <Pill tone={r.syncedAt ? 'inRange' : 'medium'}>{r.syncedAt ? 'Sent' : 'Waiting to send'}</Pill>
            </View>
          </Row>
        </Card>
      ))}
    </Screen>
  );
}
