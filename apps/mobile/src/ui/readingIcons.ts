import { Activity, Droplet, HeartPulse, Scale, type LucideIcon } from 'lucide-react-native';
import type { ReadingKind } from '../domain/types';

export const KIND_ICON: Record<ReadingKind, LucideIcon> = { BloodPressure: Activity, HeartRate: HeartPulse, Glucose: Droplet, Weight: Scale };
