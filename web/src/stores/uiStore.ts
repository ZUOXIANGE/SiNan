import { create } from 'zustand';

export type Locale = 'zh' | 'en';
export type ThemeMode = 'light' | 'dark';

interface UiState {
  locale: Locale;
  theme: ThemeMode;
  setLocale: (locale: Locale) => void;
  setTheme: (theme: ThemeMode) => void;
}

const localeKey = 'sinan.portal.locale';
const themeKey = 'sinan.portal.theme';

function readLocale(): Locale {
  const stored = window.localStorage.getItem(localeKey);
  return stored === 'en' ? 'en' : 'zh';
}

function readTheme(): ThemeMode {
  const stored = window.localStorage.getItem(themeKey);
  return stored === 'dark' ? 'dark' : 'light';
}

export const useUiStore = create<UiState>((set) => ({
  locale: readLocale(),
  theme: readTheme(),
  setLocale: (locale) => {
    window.localStorage.setItem(localeKey, locale);
    set({ locale });
  },
  setTheme: (theme) => {
    window.localStorage.setItem(themeKey, theme);
    set({ theme });
  }
}));
