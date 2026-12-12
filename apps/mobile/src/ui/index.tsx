import type { LucideIcon } from 'lucide-react-native';
import { CloudCheck, CloudOff, CloudUpload, TriangleAlert, X } from 'lucide-react-native';
import type { PropsWithChildren, ReactNode } from 'react';
import { Modal, Pressable, RefreshControl, ScrollView, Text, TextInput, View, type TextInputProps, type ViewStyle } from 'react-native';
import { SafeAreaView, useSafeAreaInsets } from 'react-native-safe-area-context';
import { EMERGENCY_MESSAGE } from '../domain/redFlags';
import { tokens as t, useTheme } from '../theme';
import { tap } from './haptics';

export { tap } from './haptics';

const DISPLAY = { fontSize: 30, lineHeight: 36 };

/** A tab screen: date line, large title, optional subtitle, and a slot on the right for the profile button. */
export function Screen({
  title, eyebrow, subtitle, right, children, onRefresh, refreshing = false,
}: PropsWithChildren<{ title: string; eyebrow?: string; subtitle?: string; right?: ReactNode; onRefresh?: () => void; refreshing?: boolean }>) {
  const { c } = useTheme();
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.paper }} edges={['top', 'left', 'right']}>
      <ScrollView
        contentContainerStyle={{ paddingHorizontal: t.space5, paddingTop: t.space4, paddingBottom: t.space10, gap: t.space4 }}
        keyboardShouldPersistTaps="handled"
        refreshControl={onRefresh ? <RefreshControl refreshing={refreshing} onRefresh={onRefresh} tintColor={c.accent} /> : undefined}
      >
        <View style={{ flexDirection: 'row', alignItems: 'flex-start', gap: t.space3, marginBottom: t.space1 }}>
          <View style={{ flex: 1, gap: t.space1 }}>
            <Text style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, color: c.textMuted, fontWeight: '500' }}>
              {eyebrow ? `${eyebrow}  ·  ` : ''}<Text style={{ color: c.accent, fontWeight: '700' }}>Synthetic data</Text>
            </Text>
            <Text accessibilityRole="header" style={{ ...DISPLAY, fontWeight: '800', color: c.primary, letterSpacing: -0.6 }}>{title}</Text>
            {subtitle ? <Text style={{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, color: c.textMuted, marginTop: t.space1 }}>{subtitle}</Text> : null}
          </View>
          {right}
        </View>
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

/** plain sits on the page; raised lifts a primary task; ink is the one dark hero card per screen. */
export function Card({ children, style, tone = 'plain', onPress, accessibilityLabel }: PropsWithChildren<{ style?: ViewStyle; tone?: 'plain' | 'raised' | 'ink'; onPress?: () => void; accessibilityLabel?: string }>) {
  const { c, dark } = useTheme();
  const surface: ViewStyle =
    tone === 'ink'
      ? { backgroundColor: dark ? c.card : c.primary, borderColor: dark ? c.lineStrong : c.primary }
      : tone === 'raised'
        ? { backgroundColor: dark ? c.card : '#FFFFFF', borderColor: c.line, shadowColor: '#1B2240', shadowOpacity: dark ? 0 : 0.06, shadowRadius: 16, shadowOffset: { width: 0, height: 6 }, elevation: 2 }
        : { backgroundColor: c.card, borderColor: c.line };
  const base: ViewStyle = { borderWidth: 1, borderRadius: t.radiusLg, padding: t.space4, gap: t.space3, ...surface };
  if (!onPress) return <View style={[base, style]}>{children}</View>;
  return (
    <Pressable accessibilityRole="button" accessibilityLabel={accessibilityLabel} onPress={() => { tap(); onPress(); }} style={({ pressed }) => [base, style, pressed && { opacity: 0.85, transform: [{ scale: 0.99 }] }]}>
      {children}
    </Pressable>
  );
}

export function SectionTitle({ children, action }: { children: ReactNode; action?: { label: string; onPress: () => void } }) {
  const { c } = useTheme();
  return (
    <View style={{ flexDirection: 'row', alignItems: 'baseline', justifyContent: 'space-between', marginTop: t.space3 }}>
      <Text accessibilityRole="header" style={{ fontSize: t.typeLgSize, lineHeight: t.typeLgLine, fontWeight: '700', color: c.text, letterSpacing: -0.2 }}>{children}</Text>
      {action ? (
        <Pressable accessibilityRole="link" hitSlop={12} onPress={() => { tap(); action.onPress(); }}>
          <Text style={{ fontSize: t.typeSmSize, fontWeight: '600', color: c.accent }}>{action.label}</Text>
        </Pressable>
      ) : null}
    </View>
  );
}

export function Body({ children, muted, style, onInk }: { children: ReactNode; muted?: boolean; style?: object; onInk?: boolean }) {
  const { c, dark } = useTheme();
  const colour = onInk && !dark ? (muted ? 'rgba(250,250,247,0.72)' : c.onPrimary) : muted ? c.textMuted : c.text;
  return <Text style={[{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, color: colour }, style]}>{children}</Text>;
}

export function Small({ children, muted = true, style }: { children: ReactNode; muted?: boolean; style?: object }) {
  const { c } = useTheme();
  return <Text style={[{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, color: muted ? c.textMuted : c.text }, style]}>{children}</Text>;
}

export function Big({ children, unit, size = t.typeReadingSize }: { children: ReactNode; unit?: string; size?: number }) {
  const { c } = useTheme();
  return (
    <View style={{ flexDirection: 'row', alignItems: 'baseline', gap: t.space1 }}>
      <Text style={{ fontSize: size, lineHeight: size * 1.12, fontWeight: '800', color: c.primary, fontVariant: ['tabular-nums'], letterSpacing: -0.5 }}>{children}</Text>
      {unit ? <Text style={{ fontSize: t.typeSmSize, color: c.textMuted, fontWeight: '500' }}>{unit}</Text> : null}
    </View>
  );
}

export function Button({
  title, onPress, kind = 'primary', disabled, testID, icon: Icon, busy,
}: { title: string; onPress: () => void; kind?: 'primary' | 'secondary' | 'quiet' | 'danger'; disabled?: boolean; testID?: string; icon?: LucideIcon; busy?: boolean }) {
  const { c } = useTheme();
  const bg = kind === 'primary' ? c.accent : kind === 'danger' ? c.high : kind === 'secondary' ? 'transparent' : 'transparent';
  const fg = kind === 'primary' ? c.onAccent : kind === 'danger' ? '#FFFFFF' : c.primary;
  return (
    <Pressable
      testID={testID}
      accessibilityRole="button"
      accessibilityState={{ disabled: !!disabled || !!busy, busy: !!busy }}
      onPress={() => { tap(); onPress(); }}
      disabled={disabled || busy}
      style={({ pressed }) => ({
        backgroundColor: pressed && kind === 'primary' ? c.accentHover : bg,
        borderColor: kind === 'secondary' ? c.lineStrong : 'transparent',
        borderWidth: 1,
        borderRadius: t.radiusMd,
        minHeight: 50,
        paddingHorizontal: t.space5,
        flexDirection: 'row',
        alignItems: 'center',
        justifyContent: 'center',
        gap: t.space2,
        opacity: disabled ? 0.45 : pressed && kind !== 'primary' ? 0.7 : 1,
        transform: [{ scale: pressed ? 0.985 : 1 }],
      })}
    >
      {Icon ? <Icon size={18} color={fg} strokeWidth={2.25} /> : null}
      <Text style={{ color: fg, fontSize: t.typeMdSize, fontWeight: '700' }}>{busy ? 'Working…' : title}</Text>
    </Pressable>
  );
}

export function IconButton({ icon: Icon, label, onPress, tone = 'plain' }: { icon: LucideIcon; label: string; onPress: () => void; tone?: 'plain' | 'soft' }) {
  const { c } = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      hitSlop={8}
      onPress={() => { tap(); onPress(); }}
      style={({ pressed }) => ({
        width: 44, height: 44, borderRadius: 22, alignItems: 'center', justifyContent: 'center',
        backgroundColor: tone === 'soft' ? c.card : 'transparent', borderWidth: 1, borderColor: c.line, opacity: pressed ? 0.6 : 1,
      })}
    >
      <Icon size={22} color={c.primary} strokeWidth={1.9} />
    </Pressable>
  );
}

export function Field({ label, hint, error, ...props }: TextInputProps & { label: string; hint?: string; error?: string | null }) {
  const { c } = useTheme();
  return (
    <View style={{ gap: t.space1 }}>
      <Text style={{ fontSize: t.typeSmSize, lineHeight: t.typeSmLine, fontWeight: '500', color: c.textMuted }}>{label}</Text>
      <TextInput
        accessibilityLabel={label}
        placeholderTextColor={c.textMuted}
        {...props}
        style={{
          borderWidth: 1.5, borderColor: error ? c.high : c.lineStrong, borderRadius: t.radiusMd, paddingHorizontal: t.space4, paddingVertical: t.space3,
          fontSize: t.typeLgSize, color: c.text, backgroundColor: c.paper, fontVariant: ['tabular-nums'],
        }}
      />
      {error ? <Text style={{ fontSize: t.typeSmSize, color: c.high }}>{error}</Text> : hint ? <Text style={{ fontSize: t.typeXsSize, color: c.textMuted }}>{hint}</Text> : null}
    </View>
  );
}

/** A segmented control: one track, the chosen option lifts out of it. */
export function Choice<T extends string>({ options, value, onChange, wrap }: { options: { value: T; label: string; icon?: LucideIcon }[]; value: T; onChange: (v: T) => void; wrap?: boolean }) {
  const { c, dark } = useTheme();
  return (
    <View accessibilityRole="radiogroup" style={{ flexDirection: 'row', flexWrap: wrap ? 'wrap' : 'nowrap', backgroundColor: c.card, borderRadius: t.radiusMd, padding: 4, gap: 4, borderWidth: 1, borderColor: c.line }}>
      {options.map((o) => {
        const on = o.value === value;
        const Icon = o.icon;
        return (
          <Pressable
            key={o.value}
            accessibilityRole="radio"
            accessibilityState={{ selected: on }}
            accessibilityLabel={o.label}
            onPress={() => { tap(); onChange(o.value); }}
            style={{
              flexGrow: 1, flexBasis: wrap ? '45%' : 0, minHeight: 40, paddingHorizontal: t.space2, borderRadius: t.radiusSm, alignItems: 'center', justifyContent: 'center', flexDirection: 'row', gap: 6,
              backgroundColor: on ? (dark ? c.lineStrong : '#FFFFFF') : 'transparent',
              shadowColor: '#1B2240', shadowOpacity: on && !dark ? 0.08 : 0, shadowRadius: 6, shadowOffset: { width: 0, height: 2 }, elevation: on ? 1 : 0,
            }}
          >
            {Icon ? <Icon size={16} color={on ? c.accent : c.textMuted} strokeWidth={2.1} /> : null}
            <Text numberOfLines={1} style={{ color: on ? c.primary : c.textMuted, fontSize: t.typeSmSize, fontWeight: on ? '700' : '600' }}>{o.label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

export type Tone = 'high' | 'medium' | 'low' | 'inRange' | 'neutral';

export function Pill({ children, tone, icon: Icon }: { children: ReactNode; tone: Tone; icon?: LucideIcon }) {
  const { c } = useTheme();
  const fg = tone === 'neutral' ? c.textMuted : c[tone];
  const bg = tone === 'neutral' ? c.card : tone === 'inRange' ? `${c.inRange}1F` : c[`${tone}Soft`];
  return (
    <View style={{ alignSelf: 'flex-start', flexDirection: 'row', alignItems: 'center', gap: 4, backgroundColor: bg, borderRadius: t.radiusPill, paddingHorizontal: 10, paddingVertical: 4 }}>
      {Icon ? <Icon size={12} color={fg} strokeWidth={2.5} /> : null}
      <Text style={{ color: fg, fontSize: t.typeXsSize, lineHeight: t.typeXsLine, fontWeight: '700' }}>{children}</Text>
    </View>
  );
}

export function Row({ children, style }: PropsWithChildren<{ style?: ViewStyle }>) {
  return <View style={[{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: t.space3 }, style]}>{children}</View>;
}

export function Divider() {
  const { c } = useTheme();
  return <View style={{ height: 1, backgroundColor: c.line }} />;
}

/** A round icon tile that labels a card or a list row. */
export function Glyph({ icon: Icon, tone = 'neutral', size = 40 }: { icon: LucideIcon; tone?: Tone | 'accent'; size?: number }) {
  const { c } = useTheme();
  const fg = tone === 'accent' ? c.accent : tone === 'neutral' ? c.primary : c[tone];
  const bg = tone === 'accent' ? c.accentSoft : tone === 'neutral' ? c.paper : tone === 'inRange' ? `${c.inRange}1F` : c[`${tone}Soft`];
  return (
    <View style={{ width: size, height: size, borderRadius: size * 0.32, backgroundColor: bg, alignItems: 'center', justifyContent: 'center', borderWidth: tone === 'neutral' ? 1 : 0, borderColor: c.line }}>
      <Icon size={size * 0.5} color={fg} strokeWidth={2} />
    </View>
  );
}

export function EmergencyBanner({ reason }: { reason: string }) {
  const { c } = useTheme();
  return (
    <View accessibilityRole="alert" testID="emergency-banner" style={{ backgroundColor: c.high, borderRadius: t.radiusLg, padding: t.space5, gap: t.space2 }}>
      <View style={{ flexDirection: 'row', alignItems: 'center', gap: t.space2 }}>
        <TriangleAlert size={22} color="#FFFFFF" strokeWidth={2.4} />
        <Text style={{ color: '#FFFFFF', fontSize: t.typeLgSize, lineHeight: t.typeLgLine, fontWeight: '800', flex: 1 }}>{EMERGENCY_MESSAGE}</Text>
      </View>
      <Text style={{ color: '#FFFFFF', fontSize: t.typeMdSize, lineHeight: t.typeMdLine }}>{reason}. This reading goes straight to a person, not the assistant.</Text>
    </View>
  );
}

export function Empty({ children, icon: Icon }: { children: ReactNode; icon?: LucideIcon }) {
  const { c } = useTheme();
  return (
    <View style={{ paddingVertical: t.space6, paddingHorizontal: t.space5, alignItems: 'center', gap: t.space2, borderRadius: t.radiusLg, backgroundColor: c.card, borderWidth: 1, borderColor: c.line }}>
      {Icon ? <Icon size={24} color={c.textMuted} strokeWidth={1.75} /> : null}
      <Text style={{ color: c.textMuted, fontSize: t.typeMdSize, lineHeight: t.typeMdLine, textAlign: 'center' }}>{children}</Text>
    </View>
  );
}

/** Where the phone's data stands: sent, waiting to send, or offline. Never green-washes an offline state. */
export function SyncChip({ online, pending }: { online: boolean | null; pending: number }) {
  if (online === false) return <Pill tone="medium" icon={CloudOff}>Offline{pending ? `, ${pending} to send` : ''}</Pill>;
  if (pending > 0) return <Pill tone="low" icon={CloudUpload}>{pending} waiting to send</Pill>;
  return <Pill tone="inRange" icon={CloudCheck}>{online === null ? 'Checking' : 'Up to date'}</Pill>;
}

/** A bottom sheet over a scrim. Used for missed-dose help and the extra-dose route to a person. */
export function Sheet({ visible, onClose, title, children }: PropsWithChildren<{ visible: boolean; onClose: () => void; title: string }>) {
  const { c } = useTheme();
  const insets = useSafeAreaInsets();
  return (
    <Modal visible={visible} transparent animationType="slide" onRequestClose={onClose} statusBarTranslucent>
      <View style={{ flex: 1, justifyContent: 'flex-end' }}>
        <Pressable accessibilityLabel="Close" onPress={onClose} style={{ position: 'absolute', top: 0, bottom: 0, left: 0, right: 0, backgroundColor: 'rgba(15,19,36,0.45)' }} />
        <View accessibilityViewIsModal style={{ backgroundColor: c.paper, borderTopLeftRadius: 28, borderTopRightRadius: 28, paddingHorizontal: t.space5, paddingTop: t.space3, paddingBottom: Math.max(insets.bottom, t.space5) + t.space2, gap: t.space4, maxHeight: '88%' }}>
          <View style={{ alignSelf: 'center', width: 40, height: 5, borderRadius: 3, backgroundColor: c.lineStrong }} />
          <Row>
            <Text accessibilityRole="header" style={{ flex: 1, fontSize: t.typeXlSize, lineHeight: t.typeXlLine, fontWeight: '800', color: c.primary, letterSpacing: -0.4 }}>{title}</Text>
            <IconButton icon={X} label="Close" onPress={onClose} />
          </Row>
          <ScrollView contentContainerStyle={{ gap: t.space4 }}>{children}</ScrollView>
        </View>
      </View>
    </Modal>
  );
}

const WEEKDAY = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const MONTH = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
export const fmtLongDate = (d = new Date()) => `${WEEKDAY[d.getDay()]} ${d.getDate()} ${MONTH[d.getMonth()]}`;
export const fmtTime = (iso: string | Date) => new Date(iso).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
// Same day-month order as the header date, so a screen never mixes "Friday 11 December" with "Dec 10".
export const fmtDate = (iso: string) => { const d = new Date(iso); return `${d.getDate()} ${MONTH[d.getMonth()].slice(0, 3)}`; };
export const fmtClock = (hhmmss: string) => hhmmss.slice(0, 5);
export const fmtIn = (at: Date, now = new Date()) => {
  const mins = Math.round((at.getTime() - now.getTime()) / 60000);
  if (mins < 60) return `in ${Math.max(mins, 1)} min`;
  const h = Math.floor(mins / 60);
  const m = mins % 60;
  return `in ${h} h${m ? ` ${m} min` : ''}`;
};
export const showValue = (r: { kind: string; systolic?: number | null; diastolic?: number | null; value?: number | null }) =>
  r.kind === 'BloodPressure' ? `${r.systolic}/${r.diastolic}` : String(r.value);

// react-native-web paints a Switch's "on" thumb teal unless given activeThumbColor, a prop the native typings lack.
export const WEB_THUMB = { activeThumbColor: '#FFFFFF' } as object;
