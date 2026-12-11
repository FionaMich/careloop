import { useRouter } from 'expo-router';
import { API_URL } from '../../src/api/client';
import { useApp } from '../../src/app-state';
import { inMemory } from '../../src/db';
import { useTheme } from '../../src/theme';
import { Body, Button, Card, Row, Screen, SectionTitle } from '../../src/ui';

export default function Settings() {
  const router = useRouter();
  const { dark } = useTheme();
  const { session, last, signOut } = useApp();

  async function out() {
    await signOut();
    router.replace('/sign-in');
  }

  return (
    <Screen title="Settings">
      <Card>
        <Row>
          <Body muted>Signed in as</Body>
          <Body style={{ fontWeight: '600' }}>{session?.displayName}</Body>
        </Row>
        <Row>
          <Body muted>Appearance</Body>
          <Body>{dark ? 'Dark' : 'Light'}, follows your phone</Body>
        </Row>
        <Row>
          <Body muted>Connection</Body>
          <Body>{last ? (last.online ? 'Online' : 'Offline') : 'Checking'}</Body>
        </Row>
        <Row>
          <Body muted>Gateway</Body>
          <Body>{API_URL}</Body>
        </Row>
      </Card>

      <SectionTitle>Your data on this phone</SectionTitle>
      <Card>
        <Body>
          {inMemory
            ? 'This build has no encrypted store (Expo Go or the web), so readings, medicine records and check-ins stay in memory and are gone when the app closes. The development build keeps them encrypted on the phone.'
            : 'Readings, medicine records and check-ins are stored encrypted on this phone so they work without signal. Signing out wipes all of it.'}
          {' '}Everything here is synthetic data.
        </Body>
      </Card>
      <Button title="Sign out and wipe this phone" kind="secondary" onPress={out} />
    </Screen>
  );
}
