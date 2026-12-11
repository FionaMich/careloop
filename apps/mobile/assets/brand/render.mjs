// Renders the icon set from mark.svg. Run from apps/mobile: node assets/brand/render.mjs
import { chromium } from '../../../web/node_modules/playwright-core/index.mjs';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const here = new URL('.', import.meta.url).pathname;
const svg = readFileSync(resolve(here, 'mark.svg'), 'utf8');
const INK = '#1B2240', PAPER = '#FAFAF7', CORAL = '#F0795F';
// Android adaptive icons keep the mark inside the central 66%: scale the loop down and drop the square.
const scaled = (fill, dot, bg) => svg
  .replace(/<rect[^>]*\/>/, bg ? `<rect width="1024" height="1024" fill="${bg}"/>` : '')
  .replace('<path', `<g transform="translate(512 512) scale(0.62) translate(-512 -512)"><path`)
  .replace('stroke="#FAFAF7"', `stroke="${fill}"`)
  .replace(/<circle([^>]*)fill="#F0795F"\/>/, `<circle$1fill="${dot}"/></g>`);
const files = {
  '../icon.png': [svg, 1024],
  '../splash-icon.png': [scaled(PAPER, CORAL, null), 1024],
  '../android-icon-foreground.png': [scaled(PAPER, CORAL, null), 1024],
  '../android-icon-background.png': [`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024"><rect width="1024" height="1024" fill="${INK}"/></svg>`, 1024],
  '../android-icon-monochrome.png': [scaled('#FFFFFF', '#FFFFFF', null), 1024],
  // In-app tile for the loading and sign-in screens (Expo Go always shows its own launcher icon).
  'mark-tile.png': [svg.replace('<rect width="1024" height="1024"', '<rect width="1024" height="1024" rx="224"'), 288],
  '../favicon.png': [svg.replace('<rect width="1024" height="1024"', '<rect width="1024" height="1024" rx="200"'), 64],
  '../../../../.github/readme/brand/careloop-mark.png': [svg.replace('<rect width="1024" height="1024"', '<rect width="1024" height="1024" rx="224"'), 512],
};
const browser = await chromium.launch();
const page = await browser.newPage({ deviceScaleFactor: 1 });
for (const [out, [markup, size]] of Object.entries(files)) {
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(`<html><body style="margin:0;background:transparent">${markup.replace('<svg ', `<svg width="${size}" height="${size}" `)}</body></html>`);
  await page.screenshot({ path: resolve(here, out), omitBackground: true });
  console.log('wrote', out);
}
await browser.close();
