import * as Notifications from 'expo-notifications';
import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';
import { scheduledTimes } from './domain/medicinesDue';
import type { MedicineResponse } from './domain/types';

/**
 * Local dose reminders, scheduled on the phone; nothing goes to a push service.
 * The text never names a medicine or a condition: a lock screen is visible to anyone nearby.
 */
export const remindersSupported = Platform.OS !== 'web';
const KEY = 'careloop.reminders';

Notifications.setNotificationHandler({
  handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: false }),
});

export async function remindersOn(): Promise<boolean> {
  return remindersSupported && (await SecureStore.getItemAsync(KEY)) === 'on';
}

/** One daily reminder per scheduled time across all fixed-schedule medicines; returns how many were set. */
export async function scheduleReminders(medicines: MedicineResponse[]): Promise<number> {
  if (!remindersSupported) return 0;
  await Notifications.cancelAllScheduledNotificationsAsync();
  const times = [...new Set(medicines.flatMap(scheduledTimes))];
  if (Platform.OS === 'android') await Notifications.setNotificationChannelAsync('doses', { name: 'Dose reminders', importance: Notifications.AndroidImportance.HIGH });
  for (const time of times) {
    const [hour, minute] = time.split(':').map(Number);
    await Notifications.scheduleNotificationAsync({
      content: { title: 'CareLoop', body: 'A dose is due. Open CareLoop to record it.' },
      trigger: { type: Notifications.SchedulableTriggerInputTypes.DAILY, hour, minute, channelId: 'doses' },
    });
  }
  return times.length;
}

export async function enableReminders(medicines: MedicineResponse[]): Promise<'on' | 'denied'> {
  const { granted } = await Notifications.requestPermissionsAsync();
  if (!granted) return 'denied';
  await SecureStore.setItemAsync(KEY, 'on');
  await scheduleReminders(medicines);
  return 'on';
}

export async function disableReminders(): Promise<void> {
  if (!remindersSupported) return;
  await SecureStore.deleteItemAsync(KEY);
  await Notifications.cancelAllScheduledNotificationsAsync();
}
