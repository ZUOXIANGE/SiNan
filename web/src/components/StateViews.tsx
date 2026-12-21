import { Alert, Empty, Skeleton } from 'antd';
import { useI18n } from '../i18n';

export function LoadingState() {
  const { t } = useI18n();
  return <Skeleton active aria-label={t('common.loading')} />;
}

export function ErrorState({ message }: { message: string }) {
  const { t } = useI18n();
  return <Alert type="error" showIcon message={t('common.error')} description={message} />;
}

export function EmptyState() {
  const { t } = useI18n();
  return <Empty description={t('common.empty')} />;
}
