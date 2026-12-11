import { useRouter } from 'expo-router';
import { useState } from 'react';
import { Image } from 'expo-image';
import { LinearGradient } from 'expo-linear-gradient';
import { KeyboardAvoidingView, Platform, Pressable, ScrollView, Text, View, useWindowDimensions } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { api, signInError } from '../src/api/client';
import { useApp } from '../src/app-state';
import { tokens as t, useTheme } from '../src/theme';
import { Button, Field } from '../src/ui';
import { Wordmark } from '../src/ui/Loading';

// Photo by Lena Polishko on Unsplash; attribution is kept in assets/photos/CREDITS.md, not on screen.
const HERO = require('../assets/photos/sign-in-hero.jpg');
const HERO_RATIO = 1440 / 1080;

// Seeded personas from services/care-record Seeder.cs. Ids are looked up by MRN through the real API, never hard-coded.
const PERSONAS = [
  { value: 'SYN-0001', name: 'Ruth', programme: 'Heart failure' },
  { value: 'SYN-0002', name: 'Daniel', programme: 'Hypertension' },
  { value: 'SYN-0003', name: 'Amina', programme: 'Diabetes' },
] as const;
type Mrn = (typeof PERSONAS)[number]['value'];

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// Text on the photo is always light: the wall behind it is dark in both themes.
const ON_PHOTO = t.darkText;

/** Development sign-in only. The MVP has no identity provider; a persona MRN or a pasted patient id becomes the session. */
export default function SignIn() {
  const router = useRouter();
  const { signIn } = useApp();
  const { c } = useTheme();
  const { width } = useWindowDimensions();
  const heroHeight = width * HERO_RATIO;
  const [mrn, setMrn] = useState<Mrn>('SYN-0001');
  const [useId, setUseId] = useState(false);
  const [patientId, setPatientId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function go() {
    setBusy(true);
    setError(null);
    try {
      if (useId && patientId.trim()) {
        if (!GUID.test(patientId.trim())) throw new Error('That is not a patient id.');
        await signIn({ patientId: patientId.trim().toLowerCase(), displayName: 'Patient' });
      } else {
        const [p] = await api.findPatientByMrn(mrn);
        if (!p) throw new Error('No seeded patient with that record number. Run make seed.');
        await signIn({ patientId: p.id, displayName: p.givenName });
      }
      router.replace('/(tabs)');
    } catch (e) {
      setError(signInError(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <View style={{ flex: 1, backgroundColor: c.paper }}>
      {/* The whole photo width is shown, so the woman by the window stays in frame; the headline sits on the dark wall above her. */}
      <Image source={HERO} contentFit="cover" contentPosition="top" transition={300} style={{ position: 'absolute', top: 0, left: 0, width, height: heroHeight }} accessibilityIgnoresInvertColors />
      <LinearGradient colors={['rgba(15,19,36,0.3)', 'rgba(15,19,36,0)', c.paper, c.paper]} locations={[0, 0.28, 0.7, 1]} style={{ position: 'absolute', top: 0, left: 0, width, height: heroHeight }} />
      <SafeAreaView style={{ flex: 1 }} edges={['top', 'left', 'right']}>
        <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1 }}>
          <ScrollView contentContainerStyle={{ flexGrow: 1, paddingHorizontal: t.space6, paddingBottom: t.space8 }} keyboardShouldPersistTaps="handled">
            <View style={{ paddingTop: t.space8, gap: t.space3, maxWidth: 260 }}>
              <Wordmark size={40} color={ON_PHOTO} />
              <Text style={{ fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '500', color: ON_PHOTO }}>
                Care that keeps going between visits
              </Text>
            </View>

            {/* Leaves the woman and the window light visible; the panel rises over the bottom of the photo. */}
            <View style={{ flexGrow: 1, minHeight: heroHeight * 0.42 }} />

            <View style={{ gap: t.space5 }}>
              <View style={{ gap: t.space1 }}>
                <Text style={{ fontSize: t.typeLgSize, lineHeight: t.typeLgLine, fontWeight: '600', color: c.text }}>Choose who is signing in</Text>
                <Text style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, color: c.textMuted }}>
                  Medicines, home readings and check-ins, kept on this phone and shared with the care team
                </Text>
              </View>

              {useId ? (
                <View style={{ gap: t.space2 }}>
                  <Field label="Patient id" value={patientId} onChangeText={setPatientId} autoCapitalize="none" autoCorrect={false} placeholder="Paste a CareLoop patient id" autoFocus />
                  <Quiet onPress={() => setUseId(false)}>Choose a persona instead</Quiet>
                </View>
              ) : (
                <View style={{ gap: t.space2 }}>
                  <Personas value={mrn} onChange={setMrn} />
                  <Quiet onPress={() => setUseId(true)}>Use a patient id instead</Quiet>
                </View>
              )}

              {error ? <Problem>{error}</Problem> : null}
              <Button title={busy ? 'Signing in' : 'Continue'} onPress={go} disabled={busy} testID="sign-in" />
            </View>
          </ScrollView>
        </KeyboardAvoidingView>
      </SafeAreaView>
    </View>
  );
}

/** One list, one row per persona: equal heights, the initial in a quiet disc, a radio on the right. */
function Personas({ value, onChange }: { value: Mrn; onChange: (v: Mrn) => void }) {
  const { c } = useTheme();
  return (
    <View accessibilityRole="radiogroup" style={{ borderWidth: 1, borderColor: c.line, borderRadius: t.radiusLg, backgroundColor: c.card, overflow: 'hidden' }}>
      {PERSONAS.map((p, i) => {
        const on = p.value === value;
        return (
          <Pressable
            key={p.value}
            testID={`persona-${p.value}`}
            accessibilityRole="radio"
            accessibilityState={{ selected: on }}
            accessibilityLabel={`${p.name}, ${p.programme}`}
            onPress={() => onChange(p.value)}
            style={({ pressed }) => ({
              flexDirection: 'row', alignItems: 'center', gap: t.space3, height: 64, paddingHorizontal: t.space4,
              borderTopWidth: i === 0 ? 0 : 1, borderTopColor: c.line, backgroundColor: pressed ? c.line : 'transparent',
            })}
          >
            <View style={{ width: 36, height: 36, borderRadius: 18, backgroundColor: on ? c.primary : c.line, alignItems: 'center', justifyContent: 'center' }}>
              <Text style={{ fontSize: t.typeSmSize, fontWeight: '600', color: on ? c.onPrimary : c.text }}>{p.name[0]}</Text>
            </View>
            <View style={{ flex: 1 }}>
              <Text style={{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, fontWeight: '500', color: c.text }}>{p.name}</Text>
              <Text style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, color: c.textMuted }}>{p.programme}</Text>
            </View>
            <View style={{ width: 20, height: 20, borderRadius: 10, borderWidth: 2, borderColor: on ? c.accent : c.lineStrong, alignItems: 'center', justifyContent: 'center' }}>
              {on ? <View style={{ width: 10, height: 10, borderRadius: 5, backgroundColor: c.accent }} /> : null}
            </View>
          </Pressable>
        );
      })}
    </View>
  );
}

function Quiet({ children, onPress }: { children: string; onPress: () => void }) {
  const { c } = useTheme();
  return (
    <Pressable accessibilityRole="button" onPress={onPress} hitSlop={8} style={{ alignSelf: 'flex-start', paddingVertical: t.space1 }}>
      <Text style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, fontWeight: '500', color: c.textMuted, textDecorationLine: 'underline' }}>{children}</Text>
    </Pressable>
  );
}

/** Errors read as a note, not in the button's coral: a small status dot carries the colour, the text stays neutral. */
function Problem({ children }: { children: string }) {
  const { c } = useTheme();
  return (
    <View accessibilityRole="alert" style={{ flexDirection: 'row', gap: t.space3, padding: t.space4, borderRadius: t.radiusMd, borderWidth: 1, borderColor: c.line, backgroundColor: c.card }}>
      <View style={{ width: 8, height: 8, borderRadius: 4, backgroundColor: c.high, marginTop: 8 }} />
      <Text style={{ flex: 1, fontSize: t.typeSmSize, lineHeight: t.typeSmLine, color: c.text }}>{children}</Text>
    </View>
  );
}
