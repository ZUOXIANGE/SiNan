import type { ReactNode } from 'react';
import { Result } from 'antd';
import { useAuthStore } from '../stores/authStore';
import { useI18n } from '../i18n';

/// Hides a page from callers that lack the permission. The server enforces the
/// same rule, so this only keeps the navigation honest.
export function RequirePermission({ codes, children }: { codes: string[]; children: ReactNode }) {
  const { t } = useI18n();
  const allowed = useAuthStore((state) => codes.some((code) => state.hasPermission(code)));

  if (!allowed) {
    return <Result status="403" title="403" subTitle={t('common.permissionDenied')} />;
  }

  return <>{children}</>;
}
