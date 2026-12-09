import { Redirect } from 'expo-router';
import { useApp } from '../src/app-state';

export default function Index() {
  const { ready, session } = useApp();
  if (!ready) return null;
  return <Redirect href={session ? '/(tabs)' : '/sign-in'} />;
}
