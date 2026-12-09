import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const tokens = JSON.parse(readFileSync(new URL('./tokens.json', import.meta.url), 'utf8'));

// WCAG 2.1 relative luminance and contrast ratio, computed here so the test needs no dependency.
export const luminance = (hex) => {
  const [r, g, b] = [1, 3, 5].map((i) => Number.parseInt(hex.slice(i, i + 2), 16) / 255)
    .map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
export const contrast = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

for (const theme of Object.keys(tokens.color)) {
  for (const [fg, bg] of tokens.contrastPairs) {
    test(`${theme}: ${fg} on ${bg} meets AA 4.5:1`, () => {
      const ratio = contrast(tokens.color[theme][fg], tokens.color[theme][bg]);
      assert.ok(ratio >= 4.5, `${fg} ${tokens.color[theme][fg]} on ${bg} ${tokens.color[theme][bg]} is ${ratio.toFixed(2)}:1`);
    });
  }
}

test('every pair names colours that exist in both themes', () => {
  for (const theme of Object.keys(tokens.color)) for (const pair of tokens.contrastPairs) for (const name of pair) assert.ok(tokens.color[theme][name], `${theme}.${name}`);
});

if (process.argv.includes('--table')) {
  for (const theme of Object.keys(tokens.color)) for (const [fg, bg] of tokens.contrastPairs) {
    console.log(`| ${theme} | ${fg} ${tokens.color[theme][fg]} | ${bg} ${tokens.color[theme][bg]} | ${contrast(tokens.color[theme][fg], tokens.color[theme][bg]).toFixed(2)}:1 |`);
  }
}
