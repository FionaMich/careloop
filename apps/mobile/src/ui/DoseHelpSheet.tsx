import { BookOpen, ExternalLink, Phone, ShieldAlert } from 'lucide-react-native';
import { Linking, Text, View } from 'react-native';
import type { DoseHelp } from '../domain/missedDose';
import { CARE_TEAM_PHONE, CARE_TEAM_PHONE_LABEL } from '../domain/missedDose';
import type { MedicineResponse } from '../domain/types';
import { tokens as t, useTheme } from '../theme';
import { Body, Button, Card, Glyph, Row, Sheet, Small, fmtIn, fmtTime } from './index';

const CARE_TEAM_TEXT = {
  'high-risk': (name: string) => ({
    title: 'Call your care team first',
    body: `${name} needs a person to decide what to do about a missed dose. CareLoop never gives dose advice for it, so please do not take anything extra until you have spoken to them.`,
  }),
  'no-approved-rule': (name: string) => ({
    title: 'Ask your care team',
    body: `Your care team has not approved missed-dose guidance for ${name} in CareLoop yet. Call them or your pharmacist before you take it.`,
  }),
  'extra-dose': (name: string) => ({
    title: 'Taking too much needs a person',
    body: `Call your care team or pharmacist now and tell them how much ${name} you took and when. If you feel unwell, call 911.`,
  }),
} as const;

const fmtDay = (iso: string) => new Date(`${iso}T12:00:00`).toLocaleDateString([], { day: 'numeric', month: 'long', year: 'numeric' });

/** Missed-dose help from an approved rule, or the route to a person. Never anything in between. */
export function DoseHelpSheet({ medicine, help, onClose }: { medicine: MedicineResponse | null; help: DoseHelp | null; onClose: () => void }) {
  const { c } = useTheme();
  if (!medicine || !help) return null;

  if (help.kind === 'care-team') {
    const text = CARE_TEAM_TEXT[help.why](medicine.name);
    return (
      <Sheet visible onClose={onClose} title={text.title}>
        <Card tone="raised">
          <Row style={{ justifyContent: 'flex-start' }}>
            <Glyph icon={ShieldAlert} tone="high" />
            <View style={{ flex: 1 }}>
              <Body style={{ fontWeight: '700' }}>{medicine.name} {medicine.dose}</Body>
              <Small>{help.why === 'extra-dose' ? 'Extra dose reported' : 'Missed dose'}</Small>
            </View>
          </Row>
          <Body>{text.body}</Body>
        </Card>
        <Button title={`Call care team ${CARE_TEAM_PHONE_LABEL}`} icon={Phone} onPress={() => void Linking.openURL(`tel:${CARE_TEAM_PHONE}`)} testID="call-care-team" />
        <Small style={{ textAlign: 'center' }}>Synthetic number for the demo. Your record of this dose is saved on the phone.</Small>
      </Sheet>
    );
  }

  return (
    <Sheet visible onClose={onClose} title={`Missed ${medicine.name}`}>
      {help.next ? (
        <Card tone="ink">
          <Body onInk muted>Your next dose</Body>
          <Text style={{ fontSize: 28, lineHeight: 34, fontWeight: '800', color: c.onPrimary }}>{fmtTime(help.next)}  <Text style={{ fontSize: t.typeMdSize, fontWeight: '600', color: 'rgba(250,250,247,0.72)' }}>{fmtIn(help.next)}</Text></Text>
        </Card>
      ) : null}
      <Card tone="raised">
        <Row style={{ justifyContent: 'flex-start' }}>
          <Glyph icon={BookOpen} tone="accent" />
          <Body style={{ fontWeight: '700', flex: 1 }}>What to do</Body>
        </Row>
        {help.rule.steps.map((step, i) => (
          <Row key={step} style={{ alignItems: 'flex-start', justifyContent: 'flex-start' }}>
            <View style={{ width: 26, height: 26, borderRadius: 13, backgroundColor: c.card, borderWidth: 1, borderColor: c.line, alignItems: 'center', justifyContent: 'center' }}>
              <Text style={{ fontSize: t.typeSmSize, fontWeight: '800', color: c.primary }}>{i + 1}</Text>
            </View>
            <Body style={{ flex: 1 }}>{step}</Body>
          </Row>
        ))}
      </Card>
      <Row style={{ justifyContent: 'flex-start', alignItems: 'flex-start' }}>
        <Small style={{ flex: 1 }}>
          From {help.rule.source.name} for {medicine.name.split(' ')[0]}, page reviewed {fmtDay(help.rule.source.reviewed)}. Only rules your care team has approved appear here.
        </Small>
      </Row>
      <Button title="Read the official page" kind="secondary" icon={ExternalLink} onPress={() => void Linking.openURL(help.rule.source.url)} />
      <Button title={`Unsure? Call ${CARE_TEAM_PHONE_LABEL}`} kind="quiet" icon={Phone} onPress={() => void Linking.openURL(`tel:${CARE_TEAM_PHONE}`)} />
    </Sheet>
  );
}
