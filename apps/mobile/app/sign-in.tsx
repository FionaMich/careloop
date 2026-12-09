import { useRouter } from 'expo-router';
import { useState } from 'react';
import { View } from 'react-native';
import { api } from '../src/api/client';
import { useApp } from '../src/app-state';
import { tokens as t } from '../src/theme';
import { Body, Button, Card, Choice, Field, Screen } from '../src/ui';

// Seeded personas from services/care-record Seeder.cs. Ids are looked up by MRN through the real API, never hard-coded.
const PERSONAS = [
  { value: 'SYN-0001', label: 'Ruth, heart failure' },
  { value: 'SYN-0002', label: 'Daniel, hypertension' },
  { value: 'SYN-0003', label: 'Amina, diabetes' },
] as const;

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Development sign-in only. The MVP has no identity provider; a persona MRN or a pasted patient id becomes the session. */
export default function SignIn() {
  const router = useRouter();
  const { signIn } = useApp();
  const [mrn, setMrn] = useState<(typeof PERSONAS)[number]['value']>('SYN-0001');
  const [patientId, setPatientId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function go() {
    setBusy(true);
    setError(null);
    try {
      if (patientId.trim()) {
        if (!GUID.test(patientId.trim())) throw new Error('That is not a patient id.');
        await signIn({ patientId: patientId.trim().toLowerCase(), displayName: 'Patient' });
      } else {
        const [p] = await api.findPatientByMrn(mrn);
        if (!p) throw new Error('No seeded patient with that record number. Run make seed.');
        await signIn({ patientId: p.id, displayName: p.givenName });
      }
      router.replace('/(tabs)');
    } catch (e) {
      const msg = e instanceof Error ? e.message : '';
      setError(msg.startsWith('HTTP') || msg.includes('Network') || msg === '' ? 'Cannot reach the CareLoop gateway. Paste a patient id to continue offline.' : msg);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Screen title="CareLoop" subtitle="Your care plan, readings and medicines between visits.">
      <Card>
        <Body>Development sign-in. Choose a synthetic persona.</Body>
        <Choice options={[...PERSONAS]} value={mrn} onChange={setMrn} />
      </Card>
      <Card>
        <Field label="Or paste a patient id" value={patientId} onChangeText={setPatientId} autoCapitalize="none" autoCorrect={false} placeholder="00000000-0000-0000-0000-000000000000" />
      </Card>
      {error ? <Body style={{ color: '#B83E29' }}>{error}</Body> : null}
      <View style={{ marginTop: t.space2 }}>
        <Button title={busy ? 'Signing in' : 'Continue'} onPress={go} disabled={busy} testID="sign-in" />
      </View>
    </Screen>
  );
}
