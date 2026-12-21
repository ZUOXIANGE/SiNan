import { useUiStore } from '../stores/uiStore';
import { en } from './en';
import { zh } from './zh';
import type { TranslationKey } from './zh';

const dictionaries = { zh, en };

export type { TranslationKey };

export function translate(
  locale: 'zh' | 'en',
  key: TranslationKey,
  params?: Record<string, string | number>
): string {
  let text = dictionaries[locale][key] ?? zh[key] ?? key;

  if (params) {
    for (const [name, value] of Object.entries(params)) {
      text = text.replace(`{${name}}`, String(value));
    }
  }

  return text;
}

export function useI18n() {
  const locale = useUiStore((state) => state.locale);

  return {
    locale,
    t: (key: TranslationKey, params?: Record<string, string | number>) => translate(locale, key, params)
  };
}
