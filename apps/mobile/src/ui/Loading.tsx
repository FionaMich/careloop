import { Image } from 'expo-image';
import { useEffect, useRef } from 'react';
import { Animated, Easing, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { tokens as t, useTheme } from '../theme';

/** First paint while the encrypted database and the session open. Paper, the wordmark, and one coral hairline that breathes. */
export function Loading({ line = 'Opening your care plan on this phone.' }: { line?: string }) {
  const { c } = useTheme();
  const sweep = useRef(new Animated.Value(0)).current;

  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(sweep, { toValue: 1, duration: 1400, easing: Easing.inOut(Easing.cubic), useNativeDriver: true }),
        Animated.timing(sweep, { toValue: 0, duration: 1400, easing: Easing.inOut(Easing.cubic), useNativeDriver: true }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [sweep]);

  const translateX = sweep.interpolate({ inputRange: [0, 1], outputRange: [-48, 48] });

  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: c.paper, padding: t.space6, justifyContent: 'space-between' }} testID="loading">
      <View />
      <View style={{ gap: t.space4 }}>
        <Wordmark />
        <View style={{ height: 2, width: 96, backgroundColor: c.line, borderRadius: 1, overflow: 'hidden' }}>
          <Animated.View style={{ height: 2, width: 48, backgroundColor: c.accent, transform: [{ translateX }] }} />
        </View>
        <Text style={{ fontSize: t.typeMdSize, lineHeight: t.typeMdLine, color: c.textMuted, maxWidth: 280 }}>{line}</Text>
      </View>
      <Text style={{ fontSize: t.typeXsSize, color: c.textMuted }}>Nothing leaves this phone until you are signed in.</Text>
    </SafeAreaView>
  );
}

const MARK = require('../../assets/brand/mark-tile.png');

/** The loop mark (assets/brand/mark.svg) beside "CareLoop" in ink with the coral full stop, shared by the app, the web worklist and the video. */
export function Wordmark({ size = 40, color }: { size?: number; color?: string }) {
  const { c } = useTheme();
  const tile = Math.round(size * 1.15);
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', gap: Math.round(size * 0.3) }} accessibilityRole="header" accessibilityLabel="CareLoop">
      <Image source={MARK} style={{ width: tile, height: tile, borderRadius: Math.round(tile * 0.22) }} />
      <Text style={{ fontSize: size, lineHeight: size * 1.1, fontWeight: '800', letterSpacing: -size * 0.03, color: color ?? c.primary }}>
        CareLoop<Text style={{ color: c.accent }}>.</Text>
      </Text>
    </View>
  );
}
