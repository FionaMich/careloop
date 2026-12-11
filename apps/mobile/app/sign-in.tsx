import { useRouter } from 'expo-router';
import { useState } from 'react';
import { Image } from 'expo-image';
import { LinearGradient } from 'expo-linear-gradient';
import { KeyboardAvoidingView, Platform, ScrollView, Text, View, useWindowDimensions } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { api } from '../src/api/client';
import { useApp } from '../src/app-state';
import { tokens as t, useTheme } from '../src/theme';
import { Body, Button, Card, Choice, Field } from '../src/ui';
import { Wordmark } from '../src/ui/Loading';

// Photo by Lena Polishko on Unsplash; attribution is kept in assets/photos/CREDITS.md, not on screen.
const HERO = require('../assets/photos/sign-in-hero.jpg');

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
  const { c } = useTheme();
  const { height } = useWindowDimensions();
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
    <View style={{ flex: 1, backgroundColor: c.paper }}>
      {/* Photo first, then the paper takes over: the gradient is the seam, so the headline sits on a surface that passes contrast. */}
      <Image source={HERO} contentFit="cover" transition={400} style={{ position: 'absolute', top: 0, left: 0, right: 0, height: height * 0.52 }} accessibilityIgnoresInvertColors />
      <LinearGradient colors={['rgba(15,19,36,0)', 'rgba(15,19,36,0.35)', c.paper]} locations={[0.25, 0.6, 0.86]} style={{ position: 'absolute', top: 0, left: 0, right: 0, height: height * 0.52 }} />
      <SafeAreaView style={{ flex: 1 }} edges={['top', 'left', 'right']}>
        <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
          <ScrollView contentContainerStyle={{ flexGrow: 1, padding: t.space5, paddingBottom: t.space12, justifyContent: 'flex-end', gap: t.space4 }} keyboardShouldPersistTaps="handled">
            <View style={{ gap: t.space2, marginTop: height * 0.42 }}>
              <Wordmark size={44} />
              <Text style={{ fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '600', color: c.text, letterSpacing: -0.3, maxWidth: 320 }}>
                Care that keeps going between visits.
              </Text>
              <Body muted>Medicines, home readings and check-ins, kept on this phone and shared with your care team.</Body>
            </View>
            <Card>
              <Body muted>Development sign-in. Choose a synthetic persona.</Body>
              <Choice options={[...PERSONAS]} value={mrn} onChange={setMrn} />
            </Card>
            <Card>
              <Field label="Or paste a patient id" value={patientId} onChangeText={setPatientId} autoCapitalize="none" autoCorrect={false} placeholder="00000000-0000-0000-0000-000000000000" />
            </Card>
            {error ? <Body style={{ color: c.high }}>{error}</Body> : null}
            <Button title={busy ? 'Signing in' : 'Continue'} onPress={go} disabled={busy} testID="sign-in" />
          </ScrollView>
        </KeyboardAvoidingView>
      </SafeAreaView>
    </View>
  );
}
