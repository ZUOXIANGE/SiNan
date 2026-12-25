import { Suspense, lazy, useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, List, Row, Space, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ReloadOutlined } from '@ant-design/icons';
import { fetchOverview } from '../api/overview';
import { describeError } from '../api/client';
import type { InstanceActivityEntry, RecentConfigChange } from '../api/types';
import { PageHeader } from '../components/PageHeader';
import { StatCard } from '../components/StatCard';
import { ErrorState, LoadingState } from '../components/StateViews';
import { useI18n } from '../i18n';
import { formatDateTime } from '../utils/format';

// ECharts is ~180 KB gzipped; load it after the first paint so the shell and
// overview data become interactive before charts hydrate (debt 33).
const EChart = lazy(() =>
  import('../components/EChart').then((module) => ({ default: module.EChart }))
);

export function OverviewPage() {
  const { t } = useI18n();
  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: ['overview'],
    queryFn: fetchOverview,
    refetchInterval: 15000
  });

  const configColumns: ColumnsType<RecentConfigChange> = [
    { title: t('config.coordinates'), dataIndex: 'displayName', key: 'displayName' },
    {
      title: t('config.protocol'),
      dataIndex: 'protocol',
      key: 'protocol',
      width: 100,
      render: (value: string) => <Tag>{value}</Tag>
    },
    { title: t('config.version'), dataIndex: 'version', key: 'version', width: 90 },
    { title: t('config.publishedBy'), dataIndex: 'publishedBy', key: 'publishedBy', width: 140 },
    {
      title: t('config.publishedAt'),
      dataIndex: 'publishedAt',
      key: 'publishedAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    }
  ];

  const serviceColumns: ColumnsType<InstanceActivityEntry> = [
    { title: t('registry.services'), dataIndex: 'serviceKey', key: 'serviceKey' },
    {
      title: t('config.operation'),
      dataIndex: 'changeType',
      key: 'changeType',
      width: 140,
      render: (value: string) => <Tag>{value}</Tag>
    },
    {
      title: t('registry.instanceId'),
      dataIndex: 'instanceId',
      key: 'instanceId',
      render: (value: string | null) => value ?? '-'
    },
    {
      title: t('audit.occurredAt'),
      dataIndex: 'occurredAt',
      key: 'occurredAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    }
  ];

  const instanceChart = useMemo(
    () => ({
      tooltip: { trigger: 'item' as const },
      legend: { bottom: 0 },
      series: [
        {
          type: 'pie' as const,
          radius: ['45%', '70%'],
          label: { show: false },
          data: [
            { name: t('overview.instancesOnline'), value: data?.counts.instancesOnline ?? 0 },
            { name: t('overview.instancesOffline'), value: data?.counts.instancesOffline ?? 0 }
          ]
        }
      ]
    }),
    [data, t]
  );

  const resourceChart = useMemo(
    () => ({
      tooltip: { trigger: 'axis' as const },
      grid: { left: 48, right: 16, top: 24, bottom: 32 },
      xAxis: {
        type: 'category' as const,
        data: [
          t('overview.configScopes'),
          t('overview.configItems'),
          t('overview.services')
        ]
      },
      yAxis: { type: 'value' as const },
      series: [
        {
          type: 'bar' as const,
          data: [
            data?.counts.configScopes ?? 0,
            data?.counts.configItems ?? 0,
            data?.counts.services ?? 0
          ]
        }
      ]
    }),
    [data, t]
  );

  if (isLoading) {
    return <LoadingState />;
  }

  if (error || !data) {
    return <ErrorState message={describeError(error)} />;
  }

  return (
    <>
      <PageHeader
        title={t('nav.overview')}
        extra={
          <Button icon={<ReloadOutlined />} loading={isFetching} onClick={() => refetch()}>
            {t('action.refresh')}
          </Button>
        }
      />

      {!data.sections.configuration || !data.sections.registry ? (
        <Alert
          type="info"
          showIcon
          message={t('overview.restricted')}
          style={{ marginBottom: 16 }}
        />
      ) : null}

      <Row gutter={[16, 16]}>
        <Col xs={12} md={8} lg={4}>
          <StatCard title={t('overview.configScopes')} value={data.counts.configScopes} />
        </Col>
        <Col xs={12} md={8} lg={4}>
          <StatCard title={t('overview.configItems')} value={data.counts.configItems} />
        </Col>
        <Col xs={12} md={8} lg={4}>
          <StatCard title={t('overview.services')} value={data.counts.services} />
        </Col>
        <Col xs={12} md={8} lg={6}>
          <StatCard title={t('overview.instancesOnline')} value={data.counts.instancesOnline} />
        </Col>
        <Col xs={12} md={8} lg={6}>
          <StatCard title={t('overview.instancesOffline')} value={data.counts.instancesOffline} />
        </Col>
      </Row>

      <Row gutter={[16, 16]} style={{ marginTop: 16 }}>
        <Col xs={24} lg={8}>
          <Card size="small" title={t('overview.health')}>
            <Space direction="vertical" style={{ width: '100%' }}>
              <Tag color={data.health.status === 'Healthy' ? 'green' : 'red'}>{data.health.status}</Tag>
              <List
                size="small"
                dataSource={data.health.checks}
                renderItem={(check) => (
                  <List.Item>
                    <span>{check.name}</span>
                    <Tag color={check.status === 'Healthy' ? 'green' : 'red'}>{check.status}</Tag>
                  </List.Item>
                )}
              />
            </Space>
          </Card>
        </Col>
        <Suspense fallback={null}>
          <Col xs={24} lg={8}>
            <Card size="small" title={t('registry.instances')}>
              <EChart option={instanceChart} height={220} />
            </Card>
          </Col>
          <Col xs={24} lg={8}>
            <Card size="small" title={t('overview.resources')}>
              <EChart option={resourceChart} height={220} />
            </Card>
          </Col>
        </Suspense>
      </Row>

      <Card size="small" title={t('overview.recentConfig')} style={{ marginTop: 16 }}>
        <Table
          rowKey={(row) => `${row.scopeId}-${row.version}-${row.publishedAt}`}
          size="small"
          pagination={false}
          columns={configColumns}
          dataSource={data.recentConfigChanges}
        />
      </Card>

      <Card size="small" title={t('overview.recentService')} style={{ marginTop: 16 }}>
        <Table
          rowKey={(row) => `${row.serviceKey}-${row.occurredAt}-${row.instanceId ?? ''}`}
          size="small"
          pagination={false}
          columns={serviceColumns}
          dataSource={data.recentServiceChanges}
        />
      </Card>
    </>
  );
}
