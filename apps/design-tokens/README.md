# @careloop/design-tokens

One file, `tokens.json`, holds CareLoop's visual language. `npm run build` writes three outputs from it; nothing else in the repository defines a colour, a size or a timing.

| Output | For | Shape |
| --- | --- | --- |
| `dist/tokens.css` | The web app | CSS custom properties on `:root`, overridden under `[data-theme="dark"]`; motion variables collapse to `0ms` under `prefers-reduced-motion` |
| `dist/tokens.ts` | TypeScript code that needs a value | The JSON as a typed `as const` object |
| `dist/tokens.native.ts` | React Native | A flat object; sizes and timings as numbers, colours prefixed `light` or `dark` |

## Palette: ink and coral

The primary is a deep indigo-navy (ink). The accent is a warm coral used only for primary actions and risk emphasis, never for large fills. Surfaces are paper white with a warm light grey for cards. Dark mode inverts to ink surfaces with paper text.

| Role | Light | Dark | Use |
| --- | --- | --- | --- |
| paper | `#FAFAF7` | `#0F1324` | Page background |
| card | `#F3F2ED` | `#171C33` | Panels and rows |
| line, lineStrong | `#DDDBD2`, `#C4C1B6` | `#262C4A`, `#3A4166` | Borders; elevation is a border plus a soft shadow |
| text, textMuted | `#1F2328`, `#5A6072` | `#F3F2EC`, `#AEB3C7` | Body and secondary text |
| primary, primaryHover | `#1B2240`, `#2A3466` | `#E6E8F4`, `#FFFFFF` | Headings, links, selected state |
| accent, accentHover | `#BD3F28`, `#A5361F` | `#F0795F`, `#FF8C72` | Primary buttons, focus of attention |
| high | `#B83E29` on `#FBE9E4` | `#FF8C72` on `#3A1F1C` | Urgent and high priority, open alerts |
| medium | `#8A5A00` on `#FBEFD2` | `#F2B544` on `#3A2E12` | Medium priority |
| low | `#46577F` on `#E6EAF4` | `#9FB0DE` on `#1F2746` | Low priority, acknowledged |
| inRange | `#4E7A5C` | `#8FC4A0` | A muted sage, for "within range" status dots only. Green is never a brand colour |

Clinical state uses coral, amber and slate blue in that order of urgency, so a clinician reads priority from colour the same way on every screen.

## Contrast, measured

`npm test` computes the WCAG 2.1 contrast ratio of every pair below from `tokens.json` (no dependency) and fails under 4.5:1. `npm run table` prints the table.

| Theme | Foreground | Background | Ratio |
| --- | --- | --- | --- |
| light | text #1F2328 | paper #FAFAF7 | 15.11:1 |
| light | text #1F2328 | card #F3F2ED | 14.09:1 |
| light | textMuted #5A6072 | paper #FAFAF7 | 5.99:1 |
| light | textMuted #5A6072 | card #F3F2ED | 5.59:1 |
| light | onPrimary #FAFAF7 | primary #1B2240 | 14.88:1 |
| light | onAccent #FFFFFF | accent #BD3F28 | 5.38:1 |
| light | onAccent #FFFFFF | accentHover #A5361F | 6.67:1 |
| light | accent #BD3F28 | paper #FAFAF7 | 5.14:1 |
| light | accent #BD3F28 | card #F3F2ED | 4.80:1 |
| light | high #B83E29 | paper #FAFAF7 | 5.34:1 |
| light | high #B83E29 | highSoft #FBE9E4 | 4.76:1 |
| light | medium #8A5A00 | paper #FAFAF7 | 5.67:1 |
| light | medium #8A5A00 | mediumSoft #FBEFD2 | 5.19:1 |
| light | low #46577F | paper #FAFAF7 | 6.85:1 |
| light | low #46577F | lowSoft #E6EAF4 | 5.95:1 |
| light | inRange #4E7A5C | paper #FAFAF7 | 4.71:1 |
| dark | text #F3F2EC | paper #0F1324 | 16.44:1 |
| dark | text #F3F2EC | card #171C33 | 14.97:1 |
| dark | textMuted #AEB3C7 | paper #0F1324 | 8.84:1 |
| dark | textMuted #AEB3C7 | card #171C33 | 8.06:1 |
| dark | onPrimary #0F1324 | primary #E6E8F4 | 15.11:1 |
| dark | onAccent #1A0D0A | accent #F0795F | 6.88:1 |
| dark | onAccent #1A0D0A | accentHover #FF8C72 | 8.36:1 |
| dark | accent #F0795F | paper #0F1324 | 6.68:1 |
| dark | accent #F0795F | card #171C33 | 6.08:1 |
| dark | high #FF8C72 | paper #0F1324 | 8.12:1 |
| dark | high #FF8C72 | highSoft #3A1F1C | 6.64:1 |
| dark | medium #F2B544 | paper #0F1324 | 10.07:1 |
| dark | medium #F2B544 | mediumSoft #3A2E12 | 7.26:1 |
| dark | low #9FB0DE | paper #0F1324 | 8.55:1 |
| dark | low #9FB0DE | lowSoft #1F2746 | 6.78:1 |
| dark | inRange #8FC4A0 | paper #0F1324 | 9.28:1 |

## Type, space, shape, motion

- Inter Variable, self-hosted through `@fontsource-variable/inter`. Readings and any number a clinician compares use `font-variant-numeric: tabular-nums` so columns line up.
- Type scale: 12/16, 13/18, 15/22, 18/26, 24/30 and a 32/36 reading size.
- Spacing on a 4 px scale (4, 8, 12, 16, 20, 24, 32, 40, 48). Radius 10, 14, 20 and a pill.
- Motion 150 to 220 ms, one ease-out curve, only for state changes; never for decoration.

## Consuming the tokens

Web (Vite): add `"@careloop/design-tokens": "file:../design-tokens"` and `import '@careloop/design-tokens/tokens.css'` once, then write `var(--cl-color-accent)`, `var(--cl-space-4)`, `var(--cl-radius-md)`. Toggle dark mode by setting `data-theme="dark"` on `<html>`.

React Native: `import { native } from '@careloop/design-tokens/native'` and use `native.lightPaper`, `native.space4`, `native.radiusMd`; pick `light` or `dark` keys from the system colour scheme.

Changing a token: edit `tokens.json`, run `npm test && npm run build`, commit `dist/` with it.
