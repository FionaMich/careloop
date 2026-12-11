import { Redirect, Tabs } from 'expo-router';
import { Activity, ClipboardCheck, House, Inbox, Pill, type LucideIcon } from 'lucide-react-native';
import { useCallback, type ComponentProps } from 'react';
import { Pressable, Text, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { useApp, useTable } from '../../src/app-state';
import { medicineDays } from '../../src/domain/medicinesDue';
import { tokens as t, useTheme } from '../../src/theme';
import { tap } from '../../src/ui';

const TABS: { name: string; title: string; icon: LucideIcon }[] = [
  { name: 'index', title: 'Today', icon: House },
  { name: 'medicines', title: 'Medicines', icon: Pill },
  { name: 'readings', title: 'Readings', icon: Activity },
  { name: 'check-in', title: 'Check-in', icon: ClipboardCheck },
  { name: 'tracker', title: 'Care', icon: Inbox },
];

type TabBarProps = Parameters<NonNullable<ComponentProps<typeof Tabs>['tabBar']>>[0];

export default function TabsLayout() {
  const { ready, session } = useApp();
  if (ready && !session) return <Redirect href="/sign-in" />;
  return (
    <Tabs screenOptions={{ headerShown: false }} tabBar={(props) => <TabBar {...props} />}>
      {TABS.map(({ name, title }) => (
        <Tabs.Screen key={name} name={name} options={{ title }} />
      ))}
    </Tabs>
  );
}

/**
 * Five destinations, each an icon and a word, with the selected one on a soft coral pill.
 * Profile and settings live behind the avatar on every screen, so the bar holds only daily tasks.
 */
function TabBar({ state, navigateToTab }: TabBarProps) {
  const { c } = useTheme();
  const insets = useSafeAreaInsets();
  const [medicines] = useTable(useCallback((db, p) => db.carePlan.medicines(p), []), []);
  const [events] = useTable(useCallback((db, p) => db.medicineEvents.list(p), []), []);
  const due = medicineDays(medicines, events).flatMap((d) => d.slots).filter((s) => s.state === 'due').length;

  return (
    <View
      accessibilityRole="tablist"
      style={{ flexDirection: 'row', backgroundColor: c.paper, borderTopWidth: 1, borderTopColor: c.line, paddingTop: t.space2, paddingBottom: Math.max(insets.bottom, t.space2), paddingHorizontal: t.space2 }}
    >
      {state.routes.map((route, i) => {
        const tab = TABS.find((x) => x.name === route.name);
        if (!tab) return null;
        const focused = state.index === i;
        const Icon = tab.icon;
        const badge = route.name === 'medicines' && due > 0 ? due : 0;
        return (
          <Pressable
            key={route.key}
            accessibilityRole="tab"
            accessibilityState={{ selected: focused }}
            accessibilityLabel={badge ? `${tab.title}, ${badge} due` : tab.title}
            testID={`tab-${route.name}`}
            onPress={() => {
              if (focused) return;
              tap();
              navigateToTab(route.key);
            }}
            style={{ flex: 1, alignItems: 'center', gap: 4, paddingVertical: 2 }}
          >
            <View style={{ width: 60, height: 32, borderRadius: 16, alignItems: 'center', justifyContent: 'center', backgroundColor: focused ? c.accentSoft : 'transparent' }}>
              <Icon size={22} color={focused ? c.accent : c.textMuted} strokeWidth={focused ? 2.3 : 1.8} />
              {badge ? (
                <View style={{ position: 'absolute', top: 0, right: 10, minWidth: 18, height: 18, borderRadius: 9, paddingHorizontal: 5, backgroundColor: c.accent, borderWidth: 2, borderColor: c.paper, alignItems: 'center', justifyContent: 'center' }}>
                  <Text style={{ color: c.onAccent, fontSize: 10, fontWeight: '800' }}>{badge}</Text>
                </View>
              ) : null}
            </View>
            <Text numberOfLines={1} style={{ fontSize: t.typeXsSize, fontWeight: focused ? '700' : '600', color: focused ? c.primary : c.textMuted }}>{tab.title}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}
