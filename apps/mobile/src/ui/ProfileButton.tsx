import { useRouter } from 'expo-router';
import { Pressable, Text } from 'react-native';
import { useApp } from '../app-state';
import { useTheme } from '../theme';
import { tap } from './haptics';

/** The avatar in every screen's header: profile, reminders, care plan and sign-out live behind it. */
export function ProfileButton() {
  const { c } = useTheme();
  const { session } = useApp();
  const router = useRouter();
  const initial = (session?.displayName ?? '?').trim().charAt(0).toUpperCase();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel="Profile and settings"
      testID="profile"
      hitSlop={8}
      onPress={() => { tap(); router.push('/profile'); }}
      style={({ pressed }) => ({ width: 44, height: 44, borderRadius: 22, backgroundColor: c.primary, alignItems: 'center', justifyContent: 'center', opacity: pressed ? 0.75 : 1, marginTop: 4 })}
    >
      <Text style={{ color: c.onPrimary, fontSize: 17, fontWeight: '800' }}>{initial}</Text>
    </Pressable>
  );
}
