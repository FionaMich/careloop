import { Redirect } from 'expo-router';
import { useApp } from '../src/app-state';
import { Loading } from '../src/ui/Loading';

export default function Index() {
  const { ready, session } = useApp();
  if (!ready) return <Loading />;
  return <Redirect href={session ? '/(tabs)' : '/sign-in'} />;
}
