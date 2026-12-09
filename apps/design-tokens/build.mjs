import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const tokens = JSON.parse(readFileSync(join(here, 'tokens.json'), 'utf8'));
const dist = join(here, 'dist');
mkdirSync(dist, { recursive: true });

const kebab = (s) => s.replace(/[A-Z]/g, (c) => '-' + c.toLowerCase());
const vars = (prefix, obj) =>
  Object.entries(obj).map(([k, v]) => `  --cl-${prefix}-${kebab(k)}: ${v};`).join('\n');

const css = `/* Generated from tokens.json. Do not edit. */
:root {
${vars('color', tokens.color.light)}
  --cl-font-sans: ${tokens.font.sans};
${Object.entries(tokens.type).map(([k, v]) => `  --cl-type-${k}-size: ${v.size};\n  --cl-type-${k}-line: ${v.lineHeight};`).join('\n')}
${vars('space', tokens.space)}
${vars('radius', tokens.radius)}
${vars('shadow', tokens.shadow)}
${vars('motion', tokens.motion)}
  color-scheme: light;
}
[data-theme="dark"] {
${vars('color', tokens.color.dark)}
  --cl-shadow-card: 0 1px 2px rgba(0, 0, 0, 0.4), 0 4px 12px rgba(0, 0, 0, 0.35);
  --cl-shadow-raised: 0 2px 4px rgba(0, 0, 0, 0.5), 0 12px 28px rgba(0, 0, 0, 0.45);
  color-scheme: dark;
}
@media (prefers-reduced-motion: reduce) {
  :root { --cl-motion-fast: 0ms; --cl-motion-base: 0ms; --cl-motion-slow: 0ms; }
}
`;
writeFileSync(join(dist, 'tokens.css'), css);

const { $comment, contrastPairs, ...typed } = tokens;
writeFileSync(join(dist, 'tokens.ts'), `// Generated from tokens.json. Do not edit.\nexport const tokens = ${JSON.stringify(typed, null, 2)} as const;\nexport type Theme = keyof typeof tokens.color;\nexport type ColorName = keyof typeof tokens.color.light;\n`);

const flat = {};
const px = (v) => (typeof v === 'string' && /^\d+px$/.test(v) ? Number.parseInt(v, 10) : v);
for (const [theme, colors] of Object.entries(tokens.color)) for (const [k, v] of Object.entries(colors)) flat[`${theme}${k[0].toUpperCase()}${k.slice(1)}`] = v;
for (const [k, v] of Object.entries(tokens.space)) flat[`space${k}`] = px(v);
for (const [k, v] of Object.entries(tokens.radius)) flat[`radius${k[0].toUpperCase()}${k.slice(1)}`] = px(v);
for (const [k, v] of Object.entries(tokens.type)) { flat[`type${k[0].toUpperCase()}${k.slice(1)}Size`] = px(v.size); flat[`type${k[0].toUpperCase()}${k.slice(1)}Line`] = px(v.lineHeight); }
for (const [k, v] of Object.entries(tokens.motion)) flat[`motion${k[0].toUpperCase()}${k.slice(1)}`] = /ms$/.test(v) ? Number.parseInt(v, 10) : v;
writeFileSync(join(dist, 'tokens.native.ts'), `// Generated from tokens.json for React Native. Numbers are density-independent pixels.\nexport const native = ${JSON.stringify(flat, null, 2)} as const;\n`);

console.log('wrote dist/tokens.css, dist/tokens.ts, dist/tokens.native.ts');
