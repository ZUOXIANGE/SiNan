import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Button,
  Card,
  DatePicker,
  Descriptions,
  Drawer,
  Form,
  Input,
  Space,
  Table,
  Tag
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import { fetchAudit } from '../api/audit';
import { describeError } from '../api/client';
import type { AuditEntry } from '../api/types';
import { PageHeader } from '../components/PageHeader';
import { ErrorState } from '../components/StateViews';
import { useI18n } from '../i18n';
import { formatDateTime } from '../utils/format';

interface AuditFilterValues {
  operationType?: string;
  resourceType?: string;
  resourceId?: string;
  range?: [dayjs.Dayjs, dayjs.Dayjs];
}

export function AuditPage() {
  const { t } = useI18n();
  const [form] = Form.useForm<AuditFilterValues>();
  const [filters, setFilters] = useState<AuditFilterValues>({});
  const [viewing, setViewing] = useState<AuditEntry | null>(null);

  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: ['audit', filters],
    queryFn: () =>
      fetchAudit({
        operationType: filters.operationType,
        resourceType: filters.resourceType,
        resourceId: filters.resourceId,
        from: filters.range?.[0]?.toISOString(),
        to: filters.range?.[1]?.toISOString(),
        take: 200
      })
  });

  const columns: ColumnsType<AuditEntry> = [
    {
      title: t('audit.occurredAt'),
      dataIndex: 'occurredAt',
      key: 'occurredAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    },
    { title: t('audit.actor'), dataIndex: 'actorName', key: 'actorName', width: 140 },
    { title: t('audit.operationType'), dataIndex: 'operationType', key: 'operationType' },
    { title: t('audit.resourceType'), dataIndex: 'resourceType', key: 'resourceType', width: 150 },
    {
      title: t('audit.resourceId'),
      dataIndex: 'resourceId',
      key: 'resourceId',
      render: (value: string) => <span className="mono">{value}</span>
    },
    {
      title: t('audit.result'),
      dataIndex: 'result',
      key: 'result',
      width: 110,
      render: (value: string) => (
        <Tag color={value === 'Success' ? 'green' : value === 'Denied' ? 'orange' : 'red'}>{value}</Tag>
      )
    },
    {
      title: '',
      key: 'actions',
      width: 100,
      render: (_, entry) => (
        <Button size="small" onClick={() => setViewing(entry)}>
          {t('action.detail')}
        </Button>
      )
    }
  ];

  return (
    <>
      <PageHeader
        title={t('nav.audit')}
        extra={
          <Button icon={<ReloadOutlined />} loading={isFetching} onClick={() => refetch()}>
            {t('action.refresh')}
          </Button>
        }
      />

      <Card size="small" className="page-card">
        <Form
          form={form}
          layout="inline"
          onFinish={(values) => setFilters(values)}
          style={{ rowGap: 8 }}
        >
          <Form.Item name="operationType" label={t('audit.operationType')}>
            <Input allowClear style={{ width: 200 }} />
          </Form.Item>
          <Form.Item name="resourceType" label={t('audit.resourceType')}>
            <Input allowClear style={{ width: 160 }} />
          </Form.Item>
          <Form.Item name="resourceId" label={t('audit.resourceId')}>
            <Input allowClear style={{ width: 200 }} />
          </Form.Item>
          <Form.Item name="range" label={t('audit.from')}>
            <DatePicker.RangePicker showTime />
          </Form.Item>
          <Form.Item>
            <Space>
              <Button type="primary" htmlType="submit" icon={<SearchOutlined />}>
                {t('action.search')}
              </Button>
              <Button
                onClick={() => {
                  form.resetFields();
                  setFilters({});
                }}
              >
                {t('action.reset')}
              </Button>
            </Space>
          </Form.Item>
        </Form>
      </Card>

      {error ? <ErrorState message={describeError(error)} /> : null}

      <Card size="small">
        <Table
          rowKey="id"
          size="small"
          columns={columns}
          dataSource={data}
          loading={isLoading}
          pagination={{ pageSize: 20, showSizeChanger: true }}
        />
      </Card>

      <Drawer
        open={viewing !== null}
        title={viewing?.operationType ?? ''}
        width={640}
        onClose={() => setViewing(null)}
      >
        {viewing ? (
          <>
            <Descriptions size="small" column={1} style={{ marginBottom: 12 }}>
              <Descriptions.Item label={t('audit.occurredAt')}>
                {formatDateTime(viewing.occurredAt)}
              </Descriptions.Item>
              <Descriptions.Item label={t('audit.actor')}>{viewing.actorName}</Descriptions.Item>
              <Descriptions.Item label={t('audit.resourceType')}>{viewing.resourceType}</Descriptions.Item>
              <Descriptions.Item label={t('audit.resourceId')}>
                <span className="mono">{viewing.resourceId}</span>
              </Descriptions.Item>
              <Descriptions.Item label={t('audit.result')}>{viewing.result}</Descriptions.Item>
              <Descriptions.Item label={t('audit.source')}>{viewing.source}</Descriptions.Item>
              <Descriptions.Item label={t('audit.traceId')}>
                <span className="mono">{viewing.traceId ?? '-'}</span>
              </Descriptions.Item>
              <Descriptions.Item label={t('audit.failureReason')}>
                {viewing.failureReason ?? '-'}
              </Descriptions.Item>
              <Descriptions.Item label="HTTP">
                {viewing.requestMethod} {viewing.requestPath}
              </Descriptions.Item>
            </Descriptions>

            <div style={{ marginBottom: 8 }}>{t('audit.before')}</div>
            <pre className="code-block mono">{viewing.beforeJson ?? '-'}</pre>
            <div style={{ margin: '12px 0 8px' }}>{t('audit.after')}</div>
            <pre className="code-block mono">{viewing.afterJson ?? '-'}</pre>
          </>
        ) : null}
      </Drawer>
    </>
  );
}
