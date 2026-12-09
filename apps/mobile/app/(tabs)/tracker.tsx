import { useCallback, useEffect, useState } from 'react';
import { View } from 'react-native';
import { api } from '../../src/api/client';
import { useApp } from '../../src/app-state';
import { KIND_LABEL, type AlertView } from '../../src/domain/types';
import { tokens as t } from '../../src/theme';
import { Body, Card, Empty, Pill, Row, Screen, SectionTitle, fmtDate } from '../../src/ui';

const TONE: Record<AlertView['status'], 'high' | 'low' | 'inRange'> = { Raised: 'high', Acknowledged: 'low', Closed: 'inRange' };
const STATUS_TEXT: Record<AlertView['status'], string> = {
  Raised: 'Your care team has been alerted',
  Acknowledged: 'A nurse is looking at this',
  Closed: 'Closed',
};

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
    <Screen title="Tracker" subtitle="Every flagged result stays here until someone has closed it." onRefresh={load} refreshing={busy}>
      {offline ? <Body muted>Offline. Showing nothing rather than something stale.</Body> : null}

      <SectionTitle>Open</SectionTitle>
      {open.length === 0 && !offline ? <Empty>Nothing open. No result or referral is waiting on anyone.</Empty> : null}
      {open.map((a) => <AlertCard key={a.id} a={a} />)}

      <SectionTitle>Referrals and appointments</SectionTitle>
      <Empty>Referrals appear here once your care team raises one. A booking is only ever shown as confirmed after the clinic confirms it.</Empty>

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
  return (
    <Card accent={a.status === 'Raised'}>
      <Row>
        <View style={{ flex: 1, gap: t.space1 }}>
          <Body style={{ fontWeight: '600' }}>{KIND_LABEL[a.kind]} outside your range</Body>
          <Body muted>Raised {fmtDate(a.raisedAt)}. {STATUS_TEXT[a.status]}.</Body>
        </View>
        <Pill tone={TONE[a.status]}>{a.status}</Pill>
      </Row>
    </Card>
  );
}
