import { useColorScheme } from 'react-native';
import { native as t } from '../../design-tokens/dist/tokens.native';

export const tokens = t;

export type Colours = Record<
  | 'paper' | 'card' | 'line' | 'lineStrong' | 'text' | 'textMuted' | 'primary' | 'onPrimary' | 'accent' | 'accentHover' | 'accentSoft' | 'onAccent'
  | 'high' | 'highSoft' | 'medium' | 'mediumSoft' | 'low' | 'lowSoft' | 'inRange',
  string
>;

const light: Colours = {
  paper: t.lightPaper, card: t.lightCard, line: t.lightLine, lineStrong: t.lightLineStrong, text: t.lightText, textMuted: t.lightTextMuted,
  primary: t.lightPrimary, onPrimary: t.lightOnPrimary, accent: t.lightAccent, accentHover: t.lightAccentHover, accentSoft: t.lightAccentSoft, onAccent: t.lightOnAccent,
  high: t.lightHigh, highSoft: t.lightHighSoft, medium: t.lightMedium, mediumSoft: t.lightMediumSoft, low: t.lightLow, lowSoft: t.lightLowSoft, inRange: t.lightInRange,
};
const dark: Colours = {
  paper: t.darkPaper, card: t.darkCard, line: t.darkLine, lineStrong: t.darkLineStrong, text: t.darkText, textMuted: t.darkTextMuted,
  primary: t.darkPrimary, onPrimary: t.darkOnPrimary, accent: t.darkAccent, accentHover: t.darkAccentHover, accentSoft: t.darkAccentSoft, onAccent: t.darkOnAccent,
  high: t.darkHigh, highSoft: t.darkHighSoft, medium: t.darkMedium, mediumSoft: t.darkMediumSoft, low: t.darkLow, lowSoft: t.darkLowSoft, inRange: t.darkInRange,
};

export function useTheme() {
  const scheme = useColorScheme();
  return { c: scheme === 'dark' ? dark : light, dark: scheme === 'dark' };
}
