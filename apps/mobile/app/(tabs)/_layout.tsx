import { Redirect, Tabs } from 'expo-router';
import { useApp } from '../../src/app-state';
import { tokens as t, useTheme } from '../../src/theme';

const TABS = [
  ['index', 'Today'],
  ['medicines', 'Medicines'],
  ['readings', 'Readings'],
  ['check-in', 'Check-in'],
  ['tracker', 'Tracker'],
  ['settings', 'Settings'],
] as const;

export default function TabsLayout() {
  const { c } = useTheme();
  const { ready, session } = useApp();
  if (ready && !session) return <Redirect href="/sign-in" />;
  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: c.accent,
        tabBarInactiveTintColor: c.textMuted,
        tabBarStyle: { backgroundColor: c.paper, borderTopColor: c.line, height: 64, paddingTop: t.space2 },
        tabBarLabelStyle: { fontSize: t.typeXsSize, fontWeight: '600' },
        tabBarIconStyle: { display: 'none' },
      }}
    >
      {TABS.map(([name, title]) => (
        <Tabs.Screen key={name} name={name} options={{ title }} />
      ))}
    </Tabs>
  );
}
