export type Theme = 'light' | 'dark';
const KEY = 'careloop-theme';

export const currentTheme = (): Theme => (document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light');

export function applyTheme(theme: Theme) {
  document.documentElement.dataset.theme = theme;
  localStorage.setItem(KEY, theme);
}

// Runs before React mounts so the first paint is already in the saved theme.
export function initTheme() {
  const saved = localStorage.getItem(KEY) as Theme | null;
  const system: Theme = matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  document.documentElement.dataset.theme = saved ?? system;
}
