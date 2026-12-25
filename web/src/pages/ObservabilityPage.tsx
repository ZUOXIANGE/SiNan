import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, Descriptions, List, Row, Space, Statistic, Table, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ReloadOutlined, LinkOutlined } from '@ant-design/icons';
import { fetchObservability } from '../api/overview';
import { fetchSubscriptions } from '../api/registry';
import { describeError } from '../api/client';
import type { SubscriptionSnapshot } from '../api/types';
import { PageHeader } from '../components/PageHeader';
import { ErrorState, LoadingState } from '../components/StateViews';
import { useI18n } from '../i18n';
import { useAuthStore } from '../stores/authStore';
import { formatBytes, formatDateTime, formatDuration } from '../utils/format';

export function ObservabilityPage() {
  const { t } = useI18n();
  const canViewSubscriptions = useAuthStore((state) => state.hasPermission('registry:view'));
  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: ['observability'],
    queryFn: fetchObservability,
    refetchInterval: 15000
  });
  const subscriptions = useQuery({
    queryKey: ['subscriptions'],
    queryFn: fetchSubscriptions,
    refetchInterval: 15000,
    enabled: canViewSubscriptions
  });

  const subscriptionColumns: ColumnsType<SubscriptionSnapshot> = [
    {
      title: t('observability.connectionId'),
      dataIndex: 'connectionId',
      key: 'connectionId',
      render: (value: string) => (
        <Typography.Text className="mono" copyable={{ text: value }}>
          {value.length > 18 ? `${value.slice(0, 18)}...` : value}
        </Typography.Text>
      )
    },
    {
      title: t('observability.pushStream'),
      dataIndex: 'hasPushStream',
      key: 'hasPushStream',
      width: 110,
      render: (value: boolean) => <Tag color={value ? 'green' : 'default'}>{value ? t('common.yes') : t('common.no')}</Tag>
    },
    {
      title: t('observability.configListeners'),
      dataIndex: 'configListeners',
      key: 'configListeners',
      render: (values: string[]) =>
        values.length ? (
          <Space size={[4, 4]} wrap>
            {values.map((value) => (
              <Tag key={value}>{value}</Tag>
            ))}
          </Space>
        ) : (
          t('common.empty')
        )
    },
    {
      title: t('observability.serviceSubscriptions'),
      dataIndex: 'serviceSubscriptions',
      key: 'serviceSubscriptions',
      render: (values: string[]) =>
        values.length ? (
          <Space size={[4, 4]} wrap>
            {values.map((value) => (
              <Tag key={value} color="blue">
                {value}
              </Tag>
            ))}
          </Space>
        ) : (
          t('common.empty')
        )
    },
    {
      title: t('observability.registeredInstances'),
      dataIndex: 'registeredInstances',
      key: 'registeredInstances',
      width: 140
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
      <PageHeader
        title={t('nav.observability')}
        extra={
          <Button icon={<ReloadOutlined />} loading={isFetching} onClick={() => refetch()}>
            {t('action.refresh')}
          </Button>
        }
      />

      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        message={t('observability.openObserve')}
        description={
          data.openObserve.url ? (
            <Space>
              <span className="mono">{data.openObserve.url}</span>
              <Button
                size="small"
                icon={<LinkOutlined />}
                href={data.openObserve.url}
                target="_blank"
                rel="noreferrer"
              >
                {t('observability.open')}
              </Button>
            </Space>
          ) : (
            t('observability.notConfigured')
          )
        }
      />

      <Row gutter={[16, 16]}>
        <Col xs={24} lg={12}>
          <Card size="small" title={t('observability.node')}>
            <Descriptions size="small" column={1}>
              <Descriptions.Item label={t('observability.machineName')}>
                {data.node.machineName}
              </Descriptions.Item>
              <Descriptions.Item label={t('observability.processId')}>{data.node.processId}</Descriptions.Item>
              <Descriptions.Item label={t('observability.environment')}>
                {data.node.environment}
              </Descriptions.Item>
              <Descriptions.Item label={t('observability.uptime')}>
                {formatDuration(data.node.uptimeSeconds)}
              </Descriptions.Item>
              <Descriptions.Item label={t('observability.startedAt')}>
                {formatDateTime(data.node.startedAt)}
              </Descriptions.Item>
            </Descriptions>
          </Card>
        </Col>

        <Col xs={24} lg={12}>
          <Card size="small" title={t('observability.runtime')}>
            <Row gutter={16}>
              <Col span={8}>
                <Statistic title={t('observability.workingSet')} value={formatBytes(data.runtime.workingSetBytes)} />
              </Col>
              <Col span={8}>
                <Statistic title={t('observability.gcHeap')} value={formatBytes(data.runtime.gcHeapBytes)} />
              </Col>
              <Col span={8}>
                <Statistic title={t('observability.threadPool')} value={data.runtime.threadPoolThreads} />
              </Col>
            </Row>
            <Space style={{ marginTop: 12 }} wrap>
              <Tag>Gen0 {data.runtime.gen0Collections}</Tag>
              <Tag>Gen1 {data.runtime.gen1Collections}</Tag>
              <Tag>Gen2 {data.runtime.gen2Collections}</Tag>
            </Space>
          </Card>
        </Col>

        <Col xs={24} lg={12}>
          <Card size="small" title={t('overview.health')}>
            <Space direction="vertical" style={{ width: '100%' }}>
              <Tag color={data.health.status === 'Healthy' ? 'green' : 'red'}>{data.health.status}</Tag>
              <List
                size="small"
                dataSource={data.health.checks}
                renderItem={(check) => (
                  <List.Item>
                    <span>{check.name}</span>
                    <Space>
                      <span>{check.description}</span>
                      <Tag color={check.status === 'Healthy' ? 'green' : 'red'}>{check.status}</Tag>
                    </Space>
                  </List.Item>
                )}
              />
            </Space>
          </Card>
        </Col>

        <Col xs={24} lg={12}>
          <Card size="small" title={t('observability.nacos')}>
            <Row gutter={16}>
              <Col span={8}>
                <Statistic title={t('observability.connections')} value={data.nacos.connections} />
              </Col>
              <Col span={8}>
                <Statistic title={t('observability.activeStreams')} value={data.nacos.activeStreams} />
              </Col>
              <Col span={8}>
                <Statistic title={t('observability.configListeners')} value={data.nacos.configListeners} />
              </Col>
              <Col span={8}>
                <Statistic
                  title={t('observability.serviceSubscriptions')}
                  value={data.nacos.serviceSubscriptions}
                />
              </Col>
              <Col span={8}>
                <Statistic
                  title={t('observability.ephemeralInstances')}
                  value={data.nacos.ephemeralInstances}
                />
              </Col>
            </Row>
          </Card>
        </Col>
      </Row>

      {canViewSubscriptions ? (
        <Card
          size="small"
          title={t('observability.subscriptions')}
          style={{ marginTop: 16 }}
          extra={
            <Button icon={<ReloadOutlined />} loading={subscriptions.isFetching} onClick={() => subscriptions.refetch()}>
              {t('action.refresh')}
            </Button>
          }
        >
          <Alert type="info" showIcon style={{ marginBottom: 12 }} message={t('observability.subscriptionNote')} />
          {subscriptions.error ? (
            <Alert type="error" showIcon message={describeError(subscriptions.error)} />
          ) : (
            <>
              <Row gutter={16} style={{ marginBottom: 12 }}>
                <Col span={8}>
                  <Statistic title={t('observability.connections')} value={subscriptions.data?.connections ?? 0} />
                </Col>
                <Col span={8}>
                  <Statistic
                    title={t('observability.configListeners')}
                    value={subscriptions.data?.configListenerCount ?? 0}
                  />
                </Col>
                <Col span={8}>
                  <Statistic
                    title={t('observability.serviceSubscriptions')}
                    value={subscriptions.data?.serviceSubscriptionCount ?? 0}
                  />
                </Col>
              </Row>
              <Table
                rowKey="connectionId"
                size="small"
                loading={subscriptions.isLoading}
                columns={subscriptionColumns}
                dataSource={subscriptions.data?.items ?? []}
                pagination={{ pageSize: 10, showSizeChanger: true }}
              />
            </>
          )}
        </Card>
      ) : null}
    </>
  );
}
