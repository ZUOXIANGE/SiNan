import { useQuery } from '@tanstack/react-query';
import { Card, Col, Descriptions, Radio, Row, Segmented, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { fetchPlatformInfo } from '../api/overview';
import { describeError } from '../api/client';
import type { ModuleInfo } from '../api/types';
import { PageHeader } from '../components/PageHeader';
import { ErrorState, LoadingState } from '../components/StateViews';
import { useI18n } from '../i18n';
import { useAuthStore } from '../stores/authStore';
import { useUiStore } from '../stores/uiStore';

export function SettingsPage() {
  const { t } = useI18n();
  const user = useAuthStore((state) => state.user);
  const locale = useUiStore((state) => state.locale);
  const setLocale = useUiStore((state) => state.setLocale);
  const theme = useUiStore((state) => state.theme);
  const setTheme = useUiStore((state) => state.setTheme);

  const { data, isLoading, error } = useQuery({
    queryKey: ['platform'],
    queryFn: fetchPlatformInfo
  });

  const moduleColumns: ColumnsType<ModuleInfo> = [
    { title: t('settings.modules'), dataIndex: 'name', key: 'name', width: 220 },
    { title: t('governance.description'), dataIndex: 'description', key: 'description' },
    {
      title: t('settings.status'),
      dataIndex: 'status',
      key: 'status',
      width: 140,
      render: (value: string) => <Tag color={value === 'implemented' ? 'green' : 'default'}>{value}</Tag>
    }
  ];

  if (isLoading) {
    return <LoadingState />;
  }

  if (error || !data) {
    return <ErrorState message={describeError(error)} />;
  }

  return (
    <>
      <PageHeader title={t('nav.settings')} />

      <Row gutter={[16, 16]}>
        <Col xs={24} lg={12}>
          <Card size="small" title={t('settings.account')}>
            <Descriptions size="small" column={1}>
              <Descriptions.Item label={t('governance.username')}>{user?.username}</Descriptions.Item>
              <Descriptions.Item label={t('governance.roles')}>
                {user?.roles.map((role) => <Tag key={role}>{role}</Tag>)}
              </Descriptions.Item>
              <Descriptions.Item label={t('governance.permissions')}>
                {user?.globalAdmin
                  ? <Tag color="gold">global admin</Tag>
                  : user?.permissions.map((code) => <Tag key={code}>{code}</Tag>)}
              </Descriptions.Item>
            </Descriptions>
          </Card>
        </Col>

        <Col xs={24} lg={12}>
          <Card size="small" title={t('settings.appearance')}>
            <Descriptions size="small" column={1}>
              <Descriptions.Item label={t('settings.language')}>
                <Segmented
                  value={locale}
                  onChange={(value) => setLocale(value as 'zh' | 'en')}
                  options={[
                    { value: 'zh', label: '中文' },
                    { value: 'en', label: 'English' }
                  ]}
                />
              </Descriptions.Item>
              <Descriptions.Item label={t('settings.theme')}>
                <Radio.Group value={theme} onChange={(event) => setTheme(event.target.value)}>
                  <Radio.Button value="light">{t('settings.themeLight')}</Radio.Button>
                  <Radio.Button value="dark">{t('settings.themeDark')}</Radio.Button>
                </Radio.Group>
              </Descriptions.Item>
            </Descriptions>
          </Card>
        </Col>
      </Row>

      <Card size="small" title={t('settings.platform')} style={{ marginTop: 16 }}>
        <Descriptions size="small" column={{ xs: 1, md: 2 }} style={{ marginBottom: 12 }}>
          <Descriptions.Item label={t('app.name')}>{data.name}</Descriptions.Item>
          <Descriptions.Item label={t('settings.version')}>{data.version}</Descriptions.Item>
        </Descriptions>
        <Table rowKey="name" size="small" columns={moduleColumns} dataSource={data.modules} pagination={false} />
      </Card>
    </>
  );
}
