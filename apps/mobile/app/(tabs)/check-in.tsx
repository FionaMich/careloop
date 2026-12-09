import { useCallback, useState } from 'react';
import { Switch, View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import type { CheckIn } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { Body, Button, Card, Choice, Empty, Field, Row, Screen, SectionTitle, fmtDate, fmtTime } from '../../src/ui';

const FEELINGS = [
  { value: 'Better', label: 'Better' },
  { value: 'Same', label: 'About the same' },
  { value: 'Worse', label: 'Worse' },
] as const;

export default function CheckInScreen() {
  const { c } = useTheme();
  const { db, session } = useApp();
  const [history, reload] = useTable(useCallback((d, p) => d.checkIns.list(p), []), []);
  const [feeling, setFeeling] = useState<CheckIn['feeling']>('Same');
  const [breathless, setBreathless] = useState(false);
  const [swollenAnkles, setSwollenAnkles] = useState(false);
  const [missedDoses, setMissedDoses] = useState(false);
  const [note, setNote] = useState('');
  const [saved, setSaved] = useState(false);

  async function save() {
    if (!db || !session) return;
    await db.checkIns.add({ id: crypto.randomUUID(), patientId: session.patientId, at: new Date().toISOString(), feeling, breathless, swollenAnkles, missedDoses, note: note.trim() });
    setNote('');
    setSaved(true);
    await reload();
  }

  const Toggle = ({ label, value, onChange }: { label: string; value: boolean; onChange: (v: boolean) => void }) => (
    <Row>
      <Body>{label}</Body>
      <Switch value={value} onValueChange={onChange} trackColor={{ true: c.accent, false: c.lineStrong }} thumbColor={c.paper} />
    </Row>
  );

  return (
    <Screen title="Check-in" subtitle="Four quick questions. Your care team reads these alongside your readings.">
      <Card>
        <Body style={{ fontWeight: '600' }}>Compared with last week, how do you feel?</Body>
        <Choice options={[...FEELINGS]} value={feeling} onChange={setFeeling} />
      </Card>
      <Card>
        <Toggle label="More breathless than usual" value={breathless} onChange={setBreathless} />
        <Toggle label="Swollen ankles or feet" value={swollenAnkles} onChange={setSwollenAnkles} />
        <Toggle label="Missed any doses this week" value={missedDoses} onChange={setMissedDoses} />
      </Card>
      <Card>
        <Field label="Anything else (optional)" value={note} onChangeText={setNote} multiline placeholder="A few words for your nurse" />
      </Card>
      <Button title="Send check-in" onPress={save} />
      {saved ? <Body muted>Saved on your phone. Your care team sees it at the next sync.</Body> : null}

      <SectionTitle>Previous check-ins</SectionTitle>
      {history.length === 0 ? <Empty>No check-ins yet.</Empty> : null}
      {history.map((h) => (
        <Card key={h.id}>
          <Row>
            <Body style={{ fontWeight: '600' }}>{h.feeling === 'Same' ? 'About the same' : h.feeling}</Body>
            <Body muted style={{ fontSize: t.typeSmSize }}>{fmtDate(h.at)} {fmtTime(h.at)}</Body>
          </Row>
          <View>
            {[h.breathless && 'More breathless', h.swollenAnkles && 'Swollen ankles', h.missedDoses && 'Missed doses'].filter(Boolean).map((x) => (
              <Body key={String(x)} muted>{x}</Body>
            ))}
            {h.note ? <Body>{h.note}</Body> : null}
          </View>
        </Card>
      ))}
    </Screen>
  );
}
