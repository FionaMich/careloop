import { CalendarClock, CircleCheck, CloudOff, Inbox } from 'lucide-react-native';
import { useCallback, useEffect, useState } from 'react';
import { Text, View } from 'react-native';
import { api } from '../../src/api/client';
import { useApp } from '../../src/app-state';
import { KIND_LABEL, type AlertView } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { ProfileButton } from '../../src/ui/ProfileButton';
import { KIND_ICON } from '../../src/ui/readingIcons';
import { Body, Card, Empty, Glyph, Pill, Row, Screen, SectionTitle, Small, fmtDate, fmtLongDate, fmtTime } from '../../src/ui';

const STEPS: { status: AlertView['status']; label: string }[] = [
  { status: 'Raised', label: 'Care team alerted' },
  { status: 'Acknowledged', label: 'A nurse is on it' },
  { status: 'Closed', label: 'Closed' },
];

/**
 * Open items for this patient. Alerts come live from the readings service and are not cached.
 * shortcut: cases and referrals have no per-patient route yet (the worklist is staff-wide), so they appear here when section 09 adds one.
 */
export default function Tracker() {
  const { session, last } = useApp();
  const [alerts, setAlerts] = useState<AlertView[] | null>(null);
  const [offline, setOffline] = useState(false);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    if (!session) return;
    setBusy(true);
    try {
      setAlerts(await api.alerts(session.patientId));
      setOffline(false);
    } catch {
      setOffline(true);
    } finally {
      setBusy(false);
    }
  }, [session]);

  useEffect(() => {
    void load();
  }, [load, last]);

  const open = alerts?.filter((a) => a.status !== 'Closed') ?? [];
  const closed = alerts?.filter((a) => a.status === 'Closed') ?? [];

  return (
    <Screen eyebrow={fmtLongDate()} title="Care" subtitle="Every flagged result stays here until someone on your care team has closed it." right={<ProfileButton />} onRefresh={load} refreshing={busy}>
      {offline ? <Card><Row style={{ justifyContent: 'flex-start' }}><Glyph icon={CloudOff} tone="medium" /><Body style={{ flex: 1 }}>Offline. Showing nothing rather than something out of date. Pull down to try again.</Body></Row></Card> : null}

      <SectionTitle>Open{open.length ? ` (${open.length})` : ''}</SectionTitle>
      {open.length === 0 && !offline && alerts ? <Empty icon={CircleCheck}>Nothing open. No result or referral is waiting on anyone.</Empty> : null}
      {open.map((a) => <AlertCard key={a.id} a={a} />)}

      <SectionTitle>Referrals and appointments</SectionTitle>
      <Empty icon={CalendarClock}>Referrals appear here once your care team raises one. A booking is only shown as confirmed after the clinic confirms it.</Empty>

      {closed.length > 0 ? (
        <>
          <SectionTitle>Closed</SectionTitle>
          {closed.map((a) => <AlertCard key={a.id} a={a} />)}
        </>
      ) : null}
    </Screen>
  );
}

function AlertCard({ a }: { a: AlertView }) {
  const { c } = useTheme();
  const reached = STEPS.findIndex((s) => s.status === a.status);
  const when = [a.raisedAt, a.acknowledgedAt, a.closedAt];
  return (
    <Card tone={a.status === 'Raised' ? 'raised' : 'plain'} style={a.status === 'Raised' ? { borderColor: c.accent } : undefined}>
      <Row style={{ alignItems: 'flex-start' }}>
        <Glyph icon={KIND_ICON[a.kind] ?? Inbox} tone={a.status === 'Closed' ? 'neutral' : 'high'} />
        <View style={{ flex: 1, gap: 2 }}>
          <Body style={{ fontWeight: '700' }}>{KIND_LABEL[a.kind]} outside your range</Body>
          <Small>Reading of {a.observedValue}, raised {fmtDate(a.raisedAt)} at {fmtTime(a.raisedAt)}</Small>
        </View>
        {a.tier ? <Pill tone={a.tier === 'High' ? 'high' : a.tier === 'Medium' ? 'medium' : 'low'}>{a.tier} priority</Pill> : null}
      </Row>
      <View style={{ flexDirection: 'row', gap: t.space2 }}>
        {STEPS.map((s, i) => {
          const done = i <= reached;
          return (
            <View key={s.status} style={{ flex: 1, gap: 6 }}>
              <View style={{ height: 4, borderRadius: 2, backgroundColor: done ? (a.status === 'Closed' ? c.inRange : c.accent) : c.line }} />
              <Text style={{ fontSize: t.typeXsSize, fontWeight: done ? '700' : '500', color: done ? c.primary : c.textMuted }}>{s.label}</Text>
              {done && when[i] ? <Text style={{ fontSize: 11, color: c.textMuted }}>{fmtDate(when[i]!)}</Text> : null}
            </View>
          );
        })}
      </View>
    </Card>
  );
}
