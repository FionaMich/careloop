import { Check, ClipboardCheck, Footprints, Frown, Meh, Pill as PillIcon, Smile, Wind, type LucideIcon } from 'lucide-react-native';
import { Fragment, useCallback, useState } from 'react';
import { Pressable, Switch, Text, View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import type { CheckIn } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { success } from '../../src/ui/haptics';
import { ProfileButton } from '../../src/ui/ProfileButton';
import { Body, Button, Card, Divider, Empty, Field, Glyph, Pill, Row, Screen, SectionTitle, Small, fmtDate, fmtLongDate, fmtTime, tap, WEB_THUMB } from '../../src/ui';

const FEELINGS: { value: CheckIn['feeling']; label: string; icon: LucideIcon }[] = [
  { value: 'Better', label: 'Better', icon: Smile },
  { value: 'Same', label: 'The same', icon: Meh },
  { value: 'Worse', label: 'Worse', icon: Frown },
];
const WEEK = 7 * 24 * 3600 * 1000;

export default function CheckInScreen() {
  const { c } = useTheme();
  const { db, session, changed, refresh } = useApp();
  const [history] = useTable(useCallback((d, p) => d.checkIns.list(p), []), []);
  const [events] = useTable(useCallback((d, p) => d.medicineEvents.list(p), []), []);
  const missedThisWeek = events.filter((e) => e.kind === 'Missed' && Date.now() - new Date(e.at).getTime() < WEEK).length;

  const [feeling, setFeeling] = useState<CheckIn['feeling'] | null>(null);
  const [breathless, setBreathless] = useState(false);
  const [swollenAnkles, setSwollenAnkles] = useState(false);
  const [missedDoses, setMissedDoses] = useState<boolean | null>(null);
  const [note, setNote] = useState('');
  const [sent, setSent] = useState<string | null>(null);
  const missed = missedDoses ?? missedThisWeek > 0;

  async function save() {
    if (!db || !session || !feeling) return;
    const at = new Date().toISOString();
    await db.checkIns.add({ id: crypto.randomUUID(), patientId: session.patientId, at, feeling, breathless, swollenAnkles, missedDoses: missed, note: note.trim() });
    success();
    setFeeling(null);
    setBreathless(false);
    setSwollenAnkles(false);
    setMissedDoses(null);
    setNote('');
    setSent(at);
    changed();
    void refresh();
  }

  const Toggle = ({ icon, label, hint, value, onChange }: { icon: LucideIcon; label: string; hint?: string; value: boolean; onChange: (v: boolean) => void }) => (
    <Row style={{ paddingVertical: t.space3 }}>
      <Glyph icon={icon} size={36} tone={value ? 'accent' : 'neutral'} />
      <View style={{ flex: 1 }}>
        <Body style={{ fontWeight: '600' }}>{label}</Body>
        {hint ? <Small>{hint}</Small> : null}
      </View>
      <Switch accessibilityLabel={label} value={value} onValueChange={(v) => { tap(); onChange(v); }} trackColor={{ true: c.accent, false: c.lineStrong }} thumbColor="#FFFFFF" {...WEB_THUMB} ios_backgroundColor={c.lineStrong} />
    </Row>
  );

  return (
    <Screen eyebrow={fmtLongDate()} title="Check-in" subtitle="Four questions, about a minute." right={<ProfileButton />}>
      {sent ? (
        <Card tone="raised" style={{ borderColor: c.inRange }}>
          <Row style={{ justifyContent: 'flex-start' }}>
            <Glyph icon={Check} tone="inRange" />
            <View style={{ flex: 1 }}>
              <Body style={{ fontWeight: '700' }}>Check-in saved, thank you</Body>
              <Small>Saved on this phone. If something feels urgent, call your care team now.</Small>
            </View>
          </Row>
        </Card>
      ) : null}

      <Body style={{ fontWeight: '700' }}>1. Compared with last week, how do you feel?</Body>
      <View accessibilityRole="radiogroup" style={{ flexDirection: 'row', gap: t.space3 }}>
        {FEELINGS.map(({ value, label, icon: Icon }) => {
          const on = feeling === value;
          return (
            <Pressable
              key={value}
              accessibilityRole="radio"
              accessibilityState={{ selected: on }}
              accessibilityLabel={label}
              onPress={() => { tap(); setFeeling(value); }}
              style={({ pressed }) => ({
                flex: 1, alignItems: 'center', gap: t.space2, paddingVertical: t.space4, borderRadius: t.radiusLg, borderWidth: on ? 2 : 1,
                borderColor: on ? c.accent : c.line, backgroundColor: on ? c.accentSoft : c.card, transform: [{ scale: pressed ? 0.97 : 1 }],
              })}
            >
              <Icon size={30} color={on ? c.accent : c.primary} strokeWidth={1.8} />
              <Text style={{ fontSize: t.typeSmSize, fontWeight: on ? '800' : '600', color: c.primary }}>{label}</Text>
            </Pressable>
          );
        })}
      </View>

      <Body style={{ fontWeight: '700', marginTop: t.space2 }}>2 to 4. Since your last check-in</Body>
      <Card tone="raised" style={{ gap: 0, paddingVertical: t.space1 }}>
        <Toggle icon={Wind} label="More breathless than usual" value={breathless} onChange={setBreathless} />
        <Divider />
        <Toggle icon={Footprints} label="Swollen ankles or feet" value={swollenAnkles} onChange={setSwollenAnkles} />
        <Divider />
        <Toggle
          icon={PillIcon}
          label="Missed any doses"
          hint={missedThisWeek ? `You recorded ${missedThisWeek} missed ${missedThisWeek === 1 ? 'dose' : 'doses'} this week` : undefined}
          value={missed}
          onChange={setMissedDoses}
        />
      </Card>

      <Field label="Anything else your nurse should know (optional)" value={note} onChangeText={setNote} multiline placeholder="A few words" maxLength={500} />
      <Button title={feeling ? 'Send check-in' : 'Choose how you feel first'} icon={ClipboardCheck} disabled={!feeling} onPress={save} testID="send-check-in" />

      <SectionTitle>Previous check-ins</SectionTitle>
      {history.length === 0 ? (
        <Empty icon={ClipboardCheck}>No check-ins yet. Your first one appears here.</Empty>
      ) : (
        <Card tone="plain" style={{ gap: 0, paddingVertical: t.space1 }}>
          {history.slice(0, 12).map((h, i) => {
            const symptoms = [h.breathless && 'More breathless', h.swollenAnkles && 'Swollen ankles', h.missedDoses && 'Missed doses'].filter(Boolean) as string[];
            const Icon = FEELINGS.find((f) => f.value === h.feeling)?.icon ?? Meh;
            return (
              <Fragment key={h.id}>
                {i > 0 ? <Divider /> : null}
                <Row style={{ paddingVertical: t.space3, alignItems: 'flex-start' }}>
                  <Glyph icon={Icon} size={36} />
                  <View style={{ flex: 1, gap: 4 }}>
                    <Body style={{ fontWeight: '700' }}>Feeling {FEELINGS.find((f) => f.value === h.feeling)?.label.toLowerCase()}</Body>
                    {symptoms.length ? <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 6 }}>{symptoms.map((s) => <Pill key={s} tone="medium">{s}</Pill>)}</View> : <Small>No new symptoms</Small>}
                    {h.note ? <Small muted={false}>“{h.note}”</Small> : null}
                  </View>
                  <Small>{fmtDate(h.at)}, {fmtTime(h.at)}</Small>
                </Row>
              </Fragment>
            );
          })}
        </Card>
      )}
    </Screen>
  );
}
