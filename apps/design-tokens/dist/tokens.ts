// Generated from tokens.json. Do not edit.
export const tokens = {
  "color": {
    "light": {
      "paper": "#FAFAF7",
      "card": "#F3F2ED",
      "line": "#DDDBD2",
      "lineStrong": "#C4C1B6",
      "text": "#1F2328",
      "textMuted": "#5A6072",
      "primary": "#1B2240",
      "primaryHover": "#2A3466",
      "onPrimary": "#FAFAF7",
      "accent": "#BD3F28",
      "accentHover": "#A5361F",
      "accentSoft": "#FBE9E4",
      "onAccent": "#FFFFFF",
      "high": "#B83E29",
      "highSoft": "#FBE9E4",
      "medium": "#8A5A00",
      "mediumSoft": "#FBEFD2",
      "low": "#46577F",
      "lowSoft": "#E6EAF4",
      "inRange": "#4E7A5C",
      "focus": "#2A3466"
    },
    "dark": {
      "paper": "#0F1324",
      "card": "#171C33",
      "line": "#262C4A",
      "lineStrong": "#3A4166",
      "text": "#F3F2EC",
      "textMuted": "#AEB3C7",
      "primary": "#E6E8F4",
      "primaryHover": "#FFFFFF",
      "onPrimary": "#0F1324",
      "accent": "#F0795F",
      "accentHover": "#FF8C72",
      "accentSoft": "#3A1F1C",
      "onAccent": "#1A0D0A",
      "high": "#FF8C72",
      "highSoft": "#3A1F1C",
      "medium": "#F2B544",
      "mediumSoft": "#3A2E12",
      "low": "#9FB0DE",
      "lowSoft": "#1F2746",
      "inRange": "#8FC4A0",
      "focus": "#F0795F"
    }
  },
  "font": {
    "sans": "'Inter Variable', 'Inter', system-ui, -apple-system, 'Segoe UI', sans-serif",
    "numeric": "'font-variant-numeric: tabular-nums lining-nums'"
  },
  "type": {
    "xs": {
      "size": "12px",
      "lineHeight": "16px"
    },
    "sm": {
      "size": "13px",
      "lineHeight": "18px"
    },
    "md": {
      "size": "15px",
      "lineHeight": "22px"
    },
    "lg": {
      "size": "18px",
      "lineHeight": "26px"
    },
    "xl": {
      "size": "24px",
      "lineHeight": "30px"
    },
    "reading": {
      "size": "32px",
      "lineHeight": "36px"
    }
  },
  "space": {
    "1": "4px",
    "2": "8px",
    "3": "12px",
    "4": "16px",
    "5": "20px",
    "6": "24px",
    "8": "32px",
    "10": "40px",
    "12": "48px"
  },
  "radius": {
    "sm": "10px",
    "md": "14px",
    "lg": "20px",
    "pill": "999px"
  },
  "shadow": {
    "card": "0 1px 2px rgba(27, 34, 64, 0.06), 0 4px 12px rgba(27, 34, 64, 0.05)",
    "raised": "0 2px 4px rgba(27, 34, 64, 0.08), 0 12px 28px rgba(27, 34, 64, 0.10)"
  },
  "motion": {
    "fast": "150ms",
    "base": "200ms",
    "slow": "220ms",
    "ease": "cubic-bezier(0.2, 0, 0, 1)"
  }
} as const;
export type Theme = keyof typeof tokens.color;
export type ColorName = keyof typeof tokens.color.light;
