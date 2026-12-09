import type { PropsWithChildren, ReactNode } from 'react';
import { Pressable, RefreshControl, ScrollView, StyleSheet, Text, TextInput, View, type TextInputProps, type ViewStyle } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { EMERGENCY_MESSAGE } from '../domain/redFlags';
import { tokens as t, useTheme } from '../theme';

export function Screen({ title, subtitle, children, onRefresh, refreshing = false }: PropsWithChildren<{ title: string; subtitle?: string; onRefresh?: () => void; refreshing?: boolean }>) {
  const { c } = useTheme();
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.paper }} edges={['top', 'left', 'right']}>
      <ScrollView
        contentContainerStyle={{ padding: t.space5, paddingBottom: t.space12, gap: t.space4 }}
        refreshControl={onRefresh ? <RefreshControl refreshing={refreshing} onRefresh={onRefresh} tintColor={c.accent} /> : undefined}
      >
        <View style={{ gap: t.space1, marginBottom: t.space2 }}>
          <Text style={[styles.label, { color: c.accent }]}>Synthetic data</Text>
          <Text style={{ fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '700', color: c.primary, letterSpacing: -0.4 }}>{title}</Text>
          {subtitle ? <Text style={{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, color: c.textMuted }}>{subtitle}</Text> : null}
        </View>
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

export function Card({ children, style, accent }: PropsWithChildren<{ style?: ViewStyle; accent?: boolean }>) {
  const { c } = useTheme();
  return (
    <View style={[{ backgroundColor: c.card, borderColor: accent ? c.accent : c.line, borderWidth: 1, borderRadius: t.radiusLg, padding: t.space4, gap: t.space2 }, style]}>
      {children}
    </View>
  );
}

export function SectionTitle({ children }: { children: ReactNode }) {
  const { c } = useTheme();
  return <Text style={{ fontSize: t.typeLgSize, lineHeight: t.typeLgLine, fontWeight: '600', color: c.text, marginTop: t.space2 }}>{children}</Text>;
}

export function Body({ children, muted, style }: { children: ReactNode; muted?: boolean; style?: object }) {
  const { c } = useTheme();
  return <Text style={[{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, color: muted ? c.textMuted : c.text }, style]}>{children}</Text>;
}

export function Big({ children, unit }: { children: ReactNode; unit?: string }) {
  const { c } = useTheme();
  return (
    <View style={{ flexDirection: 'row', alignItems: 'baseline', gap: t.space2 }}>
      <Text style={{ fontSize: t.typeReadingSize, lineHeight: t.typeReadingLine, fontWeight: '700', color: c.primary, fontVariant: ['tabular-nums'] }}>{children}</Text>
      {unit ? <Text style={{ fontSize: t.typeSmSize, color: c.textMuted }}>{unit}</Text> : null}
    </View>
  );
}

export function Button({ title, onPress, kind = 'primary', disabled, testID }: { title: string; onPress: () => void; kind?: 'primary' | 'secondary' | 'quiet'; disabled?: boolean; testID?: string }) {
  const { c } = useTheme();
  const bg = kind === 'primary' ? c.accent : kind === 'secondary' ? c.paper : 'transparent';
  const fg = kind === 'primary' ? c.onAccent : c.primary;
  return (
    <Pressable
      testID={testID}
      accessibilityRole="button"
      onPress={onPress}
      disabled={disabled}
      style={({ pressed }) => ({
        backgroundColor: pressed && kind === 'primary' ? c.accentHover : bg,
        borderColor: kind === 'secondary' ? c.lineStrong : 'transparent',
        borderWidth: 1,
        borderRadius: t.radiusMd,
        paddingVertical: t.space3,
        paddingHorizontal: t.space5,
        alignItems: 'center',
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <Text style={{ color: fg, fontSize: t.typeMdSize, fontWeight: '600' }}>{title}</Text>
    </Pressable>
  );
}

export function Field({ label, ...props }: TextInputProps & { label: string }) {
  const { c } = useTheme();
  return (
    <View style={{ gap: t.space1 }}>
      <Text style={[styles.label, { color: c.textMuted }]}>{label}</Text>
      <TextInput
        accessibilityLabel={label}
        placeholderTextColor={c.textMuted}
        {...props}
        style={{
          borderWidth: 1, borderColor: c.lineStrong, borderRadius: t.radiusMd, paddingHorizontal: t.space4, paddingVertical: t.space3,
          fontSize: t.typeLgSize, color: c.text, backgroundColor: c.paper,
        }}
      />
    </View>
  );
}

export function Choice<T extends string>({ options, value, onChange }: { options: { value: T; label: string }[]; value: T; onChange: (v: T) => void }) {
  const { c } = useTheme();
  return (
    <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: t.space2 }}>
      {options.map((o) => {
        const on = o.value === value;
        return (
          <Pressable
            key={o.value}
            accessibilityRole="radio"
            accessibilityState={{ selected: on }}
            onPress={() => onChange(o.value)}
            style={{ paddingVertical: t.space2, paddingHorizontal: t.space4, borderRadius: t.radiusPill, borderWidth: 1, borderColor: on ? c.primary : c.lineStrong, backgroundColor: on ? c.primary : 'transparent' }}
          >
            <Text style={{ color: on ? c.onPrimary : c.text, fontSize: t.typeSmSize, fontWeight: '600' }}>{o.label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

export function Pill({ children, tone }: { children: ReactNode; tone: 'high' | 'medium' | 'low' | 'inRange' }) {
  const { c } = useTheme();
  const fg = c[tone];
  const bg = tone === 'inRange' ? c.card : c[`${tone}Soft`];
  return (
    <View style={{ alignSelf: 'flex-start', backgroundColor: bg, borderRadius: t.radiusPill, paddingHorizontal: t.space3, paddingVertical: t.space1 }}>
      <Text style={{ color: fg, fontSize: t.typeXsSize, fontWeight: '700', letterSpacing: 0.3 }}>{children}</Text>
    </View>
  );
}

export function Row({ children }: PropsWithChildren) {
  return <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: t.space3 }}>{children}</View>;
}

export function EmergencyBanner({ reason }: { reason: string }) {
  const { c } = useTheme();
  return (
    <View accessibilityRole="alert" testID="emergency-banner" style={{ backgroundColor: c.high, borderRadius: t.radiusLg, padding: t.space5, gap: t.space1 }}>
      <Text style={{ color: '#FFFFFF', fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '700' }}>{EMERGENCY_MESSAGE}</Text>
      <Text style={{ color: '#FFFFFF', fontSize: t.typeMdSize, lineHeight: t.typeMdLine }}>{reason}. This reading goes straight to a person, not the assistant.</Text>
    </View>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  const { c } = useTheme();
  return (
    <View style={{ padding: t.space6, alignItems: 'center', borderRadius: t.radiusLg, borderWidth: 1, borderStyle: 'dashed', borderColor: c.line }}>
      <Text style={{ color: c.textMuted, fontSize: t.typeMdSize, textAlign: 'center' }}>{children}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  label: { fontSize: t.typeXsSize, lineHeight: t.typeXsLine, fontWeight: '700', letterSpacing: 0.6, textTransform: 'uppercase' },
});

export const fmtTime = (iso: string) => new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
export const fmtDate = (iso: string) => new Date(iso).toLocaleDateString([], { day: 'numeric', month: 'short' });
export const fmtClock = (hhmmss: string) => hhmmss.slice(0, 5);
export const showValue = (r: { kind: string; systolic?: number; diastolic?: number; value?: number }) =>
  r.kind === 'BloodPressure' ? `${r.systolic}/${r.diastolic}` : String(r.value);
