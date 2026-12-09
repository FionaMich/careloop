import { useCallback } from 'react';
import { View } from 'react-native';
import { useApp, useTable } from '../../src/app-state';
import { doseStatuses } from '../../src/domain/medicinesDue';
import type { MedicineEventKind, MedicineResponse } from '../../src/domain/types';
import { tokens as t } from '../../src/theme';
import { Body, Button, Card, Empty, Pill, Row, Screen, fmtClock, fmtTime } from '../../src/ui';

export default function Medicines() {
  const { db, session, syncing, refresh } = useApp();
  const [medicines] = useTable(useCallback((d, p) => d.carePlan.medicines(p), []), []);
  const [events, reloadEvents] = useTable(useCallback((d, p) => d.medicineEvents.list(p), []), []);

  async function record(m: MedicineResponse, kind: MedicineEventKind) {
    if (!db || !session) return;
    await db.medicineEvents.add({ id: crypto.randomUUID(), patientId: session.patientId, medicineId: m.id, kind, at: new Date().toISOString() });
    await reloadEvents();
  }

  const statuses = doseStatuses(medicines, events);

  return (
    <Screen title="Medicines" subtitle="Your care plan comes from your care team. Mark each dose as you take it." onRefresh={refresh} refreshing={syncing}>
      {statuses.length === 0 ? <Empty>No medicines on your plan yet. Pull down to refresh once you are online.</Empty> : null}
      {statuses.map(({ medicine, today, dueTimes }) => (
        <Card key={medicine.id} accent={dueTimes.length > 0}>
          <Row>
            <View style={{ flex: 1, gap: t.space1 }}>
              <Body style={{ fontWeight: '600', fontSize: t.typeLgSize, lineHeight: t.typeLgLine }}>{medicine.name}</Body>
              <Body muted>
                {medicine.dose}
                {medicine.schedule === 'Fixed' ? `, at ${medicine.timesOfDay.map(fmtClock).join(' and ')}` : medicine.schedule === 'AsNeeded' ? ', as needed' : ', tapering dose'}
              </Body>
            </View>
            {today ? <Pill tone={today.kind === 'Taken' ? 'inRange' : 'medium'}>{today.kind} {fmtTime(today.at)}</Pill> : dueTimes.length > 0 ? <Pill tone="high">Due {dueTimes.join(', ')}</Pill> : null}
          </Row>
          {medicine.highRisk ? (
            <Body muted style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine }}>
              Missed or extra dose? Call your care team before taking anything. The app gives no dose advice for this medicine.
            </Body>
          ) : null}
          <View style={{ flexDirection: 'row', gap: t.space2, marginTop: t.space1 }}>
            <View style={{ flex: 1 }}>
              <Button title="Taken" kind={today?.kind === 'Taken' ? 'secondary' : 'primary'} onPress={() => record(medicine, 'Taken')} testID={`taken-${medicine.name}`} />
            </View>
            <View style={{ flex: 1 }}>
              <Button title="Missed" kind="secondary" onPress={() => record(medicine, 'Missed')} />
            </View>
          </View>
        </Card>
      ))}
    </Screen>
  );
}
