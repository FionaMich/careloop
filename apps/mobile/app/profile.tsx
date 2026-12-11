import { useRouter } from 'expo-router';
import { Bell, ChevronLeft, LogOut, Phone, Server, ShieldCheck, Stethoscope } from 'lucide-react-native';
import { useCallback, useEffect, useState } from 'react';
import { Linking, Pressable, ScrollView, Switch, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { API_URL, api } from '../src/api/client';
import { useApp, useTable } from '../src/app-state';
import { inMemory } from '../src/db';
import { CARE_TEAM_PHONE, CARE_TEAM_PHONE_LABEL } from '../src/domain/missedDose';
import type { PatientResponse } from '../src/domain/types';
import { disableReminders, enableReminders, remindersOn, remindersSupported } from '../src/reminders';
import { tokens as t, useTheme } from '../src/theme';
import { Body, Button, Card, Divider, Glyph, Pill, Row, SectionTitle, Small, tap, WEB_THUMB } from '../src/ui';

const PROGRAMME: Record<PatientResponse['enrolments'][number]['programme'], string> = { Hypertension: 'Hypertension', Diabetes: 'Diabetes', HeartFailure: 'Heart failure' };

export default function Profile() {
  const router = useRouter();
  const { c } = useTheme();
  const { session, last, signOut } = useApp();
  const [medicines] = useTable(useCallback((d, p) => d.carePlan.medicines(p), []), []);
  const [patient, setPatient] = useState<PatientResponse | null>(null);
  const [reminders, setReminders] = useState(false);
  const [reminderNote, setReminderNote] = useState<string | null>(null);

  useEffect(() => {
    if (session) api.patient(session.patientId).then(setPatient).catch(() => setPatient(null));
    void remindersOn().then(setReminders);
  }, [session]);

  async function toggleReminders(on: boolean) {
    tap();
    if (!on) {
      await disableReminders();
      setReminders(false);
      setReminderNote(null);
      return;
    }
    const result = await enableReminders(medicines);
    setReminders(result === 'on');
    setReminderNote(result === 'on' ? 'Reminders set for each scheduled dose.' : 'Notifications are turned off for CareLoop in your phone settings.');
  }

  async function out() {
    await signOut();
    router.replace('/sign-in');
  }

  const initial = (session?.displayName ?? '?').charAt(0).toUpperCase();

  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.paper }} edges={['top', 'left', 'right', 'bottom']}>
      <Row style={{ paddingHorizontal: t.space3, paddingVertical: t.space2, justifyContent: 'flex-start' }}>
        <Pressable accessibilityRole="button" accessibilityLabel="Back" hitSlop={10} onPress={() => { tap(); router.back(); }} style={{ flexDirection: 'row', alignItems: 'center', padding: t.space2 }}>
          <ChevronLeft size={24} color={c.primary} strokeWidth={2.2} />
          <Text style={{ fontSize: t.typeMdSize, fontWeight: '600', color: c.primary }}>Back</Text>
        </Pressable>
      </Row>
      <ScrollView contentContainerStyle={{ paddingHorizontal: t.space5, paddingBottom: t.space10, gap: t.space4 }}>
        <Card tone="ink" style={{ alignItems: 'center', paddingVertical: t.space6 }}>
          <View style={{ width: 72, height: 72, borderRadius: 36, backgroundColor: c.accent, alignItems: 'center', justifyContent: 'center' }}>
            <Text style={{ color: c.onAccent, fontSize: 30, fontWeight: '800' }}>{initial}</Text>
          </View>
          <Text style={{ fontSize: t.typeXlSize, fontWeight: '800', color: c.onPrimary }}>{session?.displayName}</Text>
          {patient ? (
            <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 6, justifyContent: 'center' }}>
              {patient.enrolments.map((e) => (
                <View key={e.programme} style={{ borderRadius: t.radiusPill, paddingHorizontal: 12, paddingVertical: 4, backgroundColor: 'rgba(250,250,247,0.14)' }}>
                  <Text style={{ color: c.onPrimary, fontSize: t.typeXsSize, fontWeight: '700' }}>{PROGRAMME[e.programme]} programme</Text>
                </View>
              ))}
            </View>
          ) : null}
        </Card>

        <SectionTitle>Your care team</SectionTitle>
        <Card tone="raised">
          <Row>
            <Glyph icon={Stethoscope} tone="accent" />
            <View style={{ flex: 1 }}>
              <Body style={{ fontWeight: '700' }}>Chronic care team</Body>
              <Small>Weekdays 8:00 to 18:00. Out of hours, call 911 in an emergency.</Small>
            </View>
          </Row>
          <Button title={`Call ${CARE_TEAM_PHONE_LABEL}`} icon={Phone} kind="secondary" onPress={() => void Linking.openURL(`tel:${CARE_TEAM_PHONE}`)} />
        </Card>

        <SectionTitle>Reminders</SectionTitle>
        <Card tone="raised">
          <Row>
            <Glyph icon={Bell} tone={reminders ? 'accent' : 'neutral'} />
            <View style={{ flex: 1 }}>
              <Body style={{ fontWeight: '700' }}>Dose reminders</Body>
              <Small>{remindersSupported ? 'A reminder at each scheduled dose time. It never names your medicine, so your lock screen stays private.' : 'Reminders work in the phone app, not in the web preview.'}</Small>
            </View>
            {remindersSupported ? <Switch accessibilityLabel="Dose reminders" value={reminders} onValueChange={toggleReminders} trackColor={{ true: c.accent, false: c.lineStrong }} thumbColor="#FFFFFF" {...WEB_THUMB} testID="reminders" /> : null}
          </Row>
          {reminderNote ? <Small>{reminderNote}</Small> : null}
        </Card>

        <SectionTitle>Privacy and this phone</SectionTitle>
        <Card tone="plain" style={{ gap: 0, paddingVertical: t.space1 }}>
          <Row style={{ paddingVertical: t.space3 }}>
            <Glyph icon={ShieldCheck} size={36} />
            <Small muted={false} style={{ flex: 1 }}>
              {inMemory
                ? 'This preview has no encrypted store (Expo Go or the web), so your records stay in memory and are gone when the app closes. The installed app keeps them encrypted.'
                : 'Readings, doses and check-ins are stored encrypted on this phone so they work without signal. Signing out wipes all of it.'}
            </Small>
          </Row>
          <Divider />
          <Row style={{ paddingVertical: t.space3 }}>
            <Glyph icon={Server} size={36} />
            <View style={{ flex: 1 }}>
              <Small muted={false}>{last ? (last.online ? 'Connected to your care team' : 'Offline, saving on the phone') : 'Checking connection'}</Small>
              <Small>{API_URL}</Small>
            </View>
            <Pill tone={last?.online ? 'inRange' : 'medium'}>{last?.online ? 'Online' : 'Offline'}</Pill>
          </Row>
        </Card>
        <Small style={{ textAlign: 'center' }}>Everything in this app is synthetic data. CareLoop 0.1.0</Small>
        <Button title="Sign out and wipe this phone" kind="secondary" icon={LogOut} onPress={out} />
      </ScrollView>
    </SafeAreaView>
  );
}
