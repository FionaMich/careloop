import * as Haptics from 'expo-haptics';
import { Platform } from 'react-native';

/** A light tick on every press; the web has no haptics. */
export const tap = () => {
  if (Platform.OS !== 'web') void Haptics.selectionAsync().catch(() => undefined);
};

export const success = () => {
  if (Platform.OS !== 'web') void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success).catch(() => undefined);
};
