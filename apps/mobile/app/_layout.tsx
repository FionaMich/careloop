import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { AppProvider } from '../src/app-state';
import { useTheme } from '../src/theme';

export default function RootLayout() {
  const { c, dark } = useTheme();
  return (
    <AppProvider>
      <StatusBar style={dark ? 'light' : 'dark'} />
      <Stack screenOptions={{ headerShown: false, contentStyle: { backgroundColor: c.paper } }} />
    </AppProvider>
  );
}
