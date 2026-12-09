import { Link } from 'expo-router';
import { useCallback } from 'react';
import { View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { doseStatuses } from '../../src/domain/medicinesDue';
import { redFlag } from '../../src/domain/redFlags';
import { KIND_LABEL, type LocalReading, type ReadingKind } from '../../src/domain/types';
import { tokens as t, useTheme } from '../../src/theme';
import { Big, Body, Card, EmergencyBanner, Empty, Pill, Row, Screen, SectionTitle, fmtDate, fmtTime, showValue } from '../../src/ui';

const KINDS: ReadingKind[] = ['BloodPressure', 'Glucose', 'Weight', 'HeartRate'];

export default function Today() {
  const { c } = useTheme();
  const { session, last, syncing, refresh } = useApp();
  const [readings] = useTable(useCallback((db, p) => db.readings.list(p), []), []);
  const [medicines] = useTable(useCallback((db, p) => db.carePlan.medicines(p), []), []);
  const [events] = useTable(useCallback((db, p) => db.medicineEvents.list(p), []), []);

  const latest = KINDS.map((k) => readings.find((r) => r.kind === k)).filter((r): r is LocalReading => !!r);
  const flagged = latest.map((r) => ({ r, reason: redFlag(r) })).find((x) => x.reason);
  const due = doseStatuses(medicines, events).filter((d) => d.dueTimes.length > 0);
  const unsynced = readings.filter((r) => !r.syncedAt).length;
  const greeting = new Date().getHours() < 12 ? 'Good morning' : new Date().getHours() < 18 ? 'Good afternoon' : 'Good evening';

  return (
    <Screen title={`${greeting}, ${session?.displayName ?? ''}`} subtitle={last?.online === false ? 'Offline. Everything you record is kept on this phone and sent later.' : 'Up to date.'} onRefresh={refresh} refreshing={syncing}>
      {flagged ? <EmergencyBanner reason={`${KIND_LABEL[flagged.r.kind]} ${showValue(flagged.r)} ${flagged.r.unit}: ${flagged.reason}`} /> : null}

      <SectionTitle>Medicines due</SectionTitle>
      {due.length === 0 ? (
        <Empty>Nothing due right now.</Empty>
      ) : (
        due.map(({ medicine, dueTimes }) => (
          <Card key={medicine.id} accent>
            <Row>
              <View style={{ flex: 1 }}>
                <Body style={{ fontWeight: '600' }}>{medicine.name}</Body>
                <Body muted>{medicine.dose}, due {dueTimes.join(', ')}</Body>
              </View>
              <Link href="/(tabs)/medicines" style={{ color: c.accent, fontWeight: '600', fontSize: t.typeMdSize }}>Record</Link>
            </Row>
          </Card>
        ))
      )}

      <SectionTitle>Latest readings</SectionTitle>
      {latest.length === 0 ? (
        <Empty>No readings yet. Record one on the Readings tab.</Empty>
      ) : (
        <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: t.space3 }}>
          {latest.map((r) => (
            <Card key={r.id} style={{ flexBasis: '47%', flexGrow: 1 }}>
              <Body muted>{KIND_LABEL[r.kind]}</Body>
              <Big unit={r.unit}>{showValue(r)}</Big>
              <Body muted style={{ fontSize: t.typeXsSize }}>{fmtDate(r.recordedAt)} {fmtTime(r.recordedAt)}</Body>
            </Card>
          ))}
        </View>
      )}

      <SectionTitle>Open items</SectionTitle>
      <Card>
        <Row>
          <Body>Readings waiting to send</Body>
          <Pill tone={unsynced > 0 ? 'medium' : 'inRange'}>{unsynced > 0 ? `${unsynced} pending` : 'All sent'}</Pill>
        </Row>
        <Row>
          <Body>Results and referrals</Body>
          <Link href="/(tabs)/tracker" style={{ color: c.accent, fontWeight: '600', fontSize: t.typeMdSize }}>Tracker</Link>
        </Row>
      </Card>
    </Screen>
  );
}
