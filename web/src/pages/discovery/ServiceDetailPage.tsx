import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  App,
  Button,
  Card,
  Descriptions,
  Form,
  Input,
  InputNumber,
  Modal,
  Popconfirm,
  Space,
  Switch,
  Table,
  Tag
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ArrowLeftOutlined, DeleteOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { useNavigate, useParams } from 'react-router-dom';
import {
  deregisterInstance,
  fetchDiscovery,
  fetchInstances,
  fetchService,
  heartbeat,
  registerInstance,
  updateInstance
} from '../../api/registry';
import { describeError } from '../../api/client';
import type { InstanceSummary } from '../../api/types';
import { PageHeader } from '../../components/PageHeader';
import { ErrorState, LoadingState } from '../../components/StateViews';
import { useI18n } from '../../i18n';
import { useAuthStore } from '../../stores/authStore';
import { formatDateTime } from '../../utils/format';

function parseMetadata(text: string): Record<string, string> {
  const metadata: Record<string, string> = {};

  for (const line of text.split('\n')) {
    const trimmed = line.trim();
    if (!trimmed) {
      continue;
    }

    const separator = trimmed.indexOf('=');
    if (separator > 0) {
      metadata[trimmed.slice(0, separator).trim()] = trimmed.slice(separator + 1).trim();
    }
  }

  return metadata;
}

function formatMetadata(metadata: Record<string, string>): string {
  return Object.entries(metadata)
    .map(([key, value]) => `${key}=${value}`)
    .join('\n');
}

export function ServiceDetailPage() {
  const { serviceId = '' } = useParams();
  const { t } = useI18n();
  const navigate = useNavigate();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const canManage = useAuthStore((state) => state.hasPermission('registry:manage'));

  const [registerOpen, setRegisterOpen] = useState(false);
  const [registerForm] = Form.useForm();

  const [editing, setEditing] = useState<InstanceSummary | null>(null);
  const [editForm] = Form.useForm();

  const [healthyOnly, setHealthyOnly] = useState(false);
  const [clusters, setClusters] = useState('');

  const service = useQuery({ queryKey: ['service', serviceId], queryFn: () => fetchService(serviceId) });
  const instances = useQuery({
    queryKey: ['instances', serviceId],
    queryFn: () => fetchInstances(serviceId)
  });
  const discovery = useQuery({
    queryKey: ['discovery', serviceId, healthyOnly, clusters],
    queryFn: () => fetchDiscovery(serviceId, { healthyOnly, clusters: clusters || undefined })
  });

  const invalidate = async () => {
    await queryClient.invalidateQueries({ queryKey: ['instances', serviceId] });
    await queryClient.invalidateQueries({ queryKey: ['discovery', serviceId] });
  };

  const register = useMutation({
    mutationFn: (values: {
      ip: string;
      port: number;
      weight: number;
      enabled: boolean;
      ephemeral: boolean;
      clusterName?: string;
      metadata?: string;
    }) =>
      registerInstance(serviceId, {
        ip: values.ip,
        port: values.port,
        weight: values.weight,
        enabled: values.enabled,
        ephemeral: values.ephemeral,
        clusterName: values.clusterName,
        metadata: parseMetadata(values.metadata ?? '')
      }),
    onSuccess: async () => {
      message.success(t('registry.register'));
      setRegisterOpen(false);
      registerForm.resetFields();
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const update = useMutation({
    mutationFn: (values: {
      ip: string;
      port: number;
      clusterName?: string;
      weight: number;
      enabled: boolean;
      metadata?: string;
    }) =>
      updateInstance(serviceId, {
        ip: values.ip,
        port: values.port,
        clusterName: values.clusterName,
        weight: values.weight,
        enabled: values.enabled,
        metadata: parseMetadata(values.metadata ?? '')
      }),
    onSuccess: async () => {
      message.success(t('action.save'));
      setEditing(null);
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const deregister = useMutation({
    mutationFn: (instance: InstanceSummary) =>
      deregisterInstance(serviceId, { ip: instance.ip, port: instance.port, cluster: instance.clusterName }),
    onSuccess: async () => {
      message.success(t('registry.deregister'));
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const beat = useMutation({
    mutationFn: (instance: InstanceSummary) =>
      heartbeat(serviceId, { ip: instance.ip, port: instance.port, cluster: instance.clusterName }),
    onSuccess: async (result) => {
      message.info(`${t('registry.heartbeat')}: ${result.alive ? t('common.yes') : t('common.no')}`);
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const instanceColumns: ColumnsType<InstanceSummary> = [
    {
      title: t('registry.instanceId'),
      dataIndex: 'instanceId',
      key: 'instanceId',
      render: (value: string) => <span className="mono">{value}</span>
    },
    { title: t('registry.ip'), dataIndex: 'ip', key: 'ip', width: 130 },
    { title: t('registry.port'), dataIndex: 'port', key: 'port', width: 90 },
    { title: t('registry.cluster'), dataIndex: 'clusterName', key: 'clusterName', width: 120 },
    { title: t('registry.weight'), dataIndex: 'weight', key: 'weight', width: 90 },
    {
      title: t('registry.healthy'),
      dataIndex: 'healthy',
      key: 'healthy',
      width: 100,
      render: (value: boolean) => <Tag color={value ? 'green' : 'red'}>{value ? t('common.yes') : t('common.no')}</Tag>
    },
    {
      title: t('registry.enabled'),
      dataIndex: 'enabled',
      key: 'enabled',
      width: 100,
      render: (value: boolean) => <Tag color={value ? 'blue' : 'default'}>{value ? t('common.yes') : t('common.no')}</Tag>
    },
    {
      title: t('registry.ephemeral'),
      dataIndex: 'ephemeral',
      key: 'ephemeral',
      width: 110,
      render: (value: boolean) => (value ? t('common.yes') : t('common.no'))
    },
    {
      title: t('registry.metadata'),
      dataIndex: 'metadata',
      key: 'metadata',
      render: (value: Record<string, string>) => <span className="mono">{formatMetadata(value) || '-'}</span>
    },
    {
      title: '',
      key: 'actions',
      width: 220,
      render: (_, instance) =>
        canManage ? (
          <Space>
            <Button size="small" onClick={() => beat.mutate(instance)}>
              {t('registry.heartbeat')}
            </Button>
            <Button
              size="small"
              onClick={() => {
                setEditing(instance);
                editForm.setFieldsValue({
                  ip: instance.ip,
                  port: instance.port,
                  clusterName: instance.clusterName,
                  weight: instance.weight,
                  enabled: instance.enabled,
                  metadata: formatMetadata(instance.metadata)
                });
              }}
            >
              {t('action.save')}
            </Button>
            <Popconfirm
              title={t('governance.riskConfirm')}
              onConfirm={() => deregister.mutate(instance)}
              okText={t('action.confirm')}
              cancelText={t('action.cancel')}
            >
              <Button size="small" danger icon={<DeleteOutlined />} aria-label={t('registry.deregister')} />
            </Popconfirm>
          </Space>
        ) : null
    }
  ];

  if (service.isLoading) {
    return <LoadingState />;
  }

  if (service.error || !service.data) {
    return <ErrorState message={describeError(service.error)} />;
  }

  return (
    <>
      <PageHeader
        title={service.data.serviceName}
        subtitle={`${service.data.namespaceId} / ${service.data.groupName}`}
        extra={
          <>
            <Button icon={<ArrowLeftOutlined />} onClick={() => navigate('/discovery')}>
              {t('action.back')}
            </Button>
            <Button
              icon={<ReloadOutlined />}
              loading={instances.isFetching}
              onClick={() => {
                void invalidate();
              }}
            >
              {t('action.refresh')}
            </Button>
            {canManage ? (
              <Button
                type="primary"
                icon={<PlusOutlined />}
                onClick={() => {
                  registerForm.resetFields();
                  registerForm.setFieldsValue({
                    weight: 1,
                    enabled: true,
                    ephemeral: service.data?.isEphemeral ?? true,
                    clusterName: 'DEFAULT'
                  });
                  setRegisterOpen(true);
                }}
              >
                {t('registry.register')}
              </Button>
            ) : null}
          </>
        }
      />

      <Card size="small" className="page-card">
        <Descriptions size="small" column={{ xs: 1, md: 3 }}>
          <Descriptions.Item label={t('registry.ephemeral')}>
            {service.data.isEphemeral ? t('common.yes') : t('common.no')}
          </Descriptions.Item>
          <Descriptions.Item label={t('registry.protection')}>
            {service.data.protectionThreshold}
          </Descriptions.Item>
          <Descriptions.Item label={t('config.createdAt')}>
            {formatDateTime(service.data.createdAt)}
          </Descriptions.Item>
          <Descriptions.Item label="ServiceKey" span={3}>
            <span className="mono">{service.data.serviceKey}</span>
          </Descriptions.Item>
        </Descriptions>
      </Card>

      <Card size="small" title={t('registry.instances')} className="page-card">
        <Table
          rowKey="instanceId"
          size="small"
          columns={instanceColumns}
          dataSource={instances.data}
          loading={instances.isLoading}
          pagination={{ pageSize: 20 }}
          scroll={{ x: 1200 }}
        />
      </Card>

      <Card size="small" title={t('registry.discovery')}>
        <Space style={{ marginBottom: 12 }} wrap>
          <Space>
            <span>{t('registry.healthyOnly')}</span>
            <Switch checked={healthyOnly} onChange={setHealthyOnly} />
          </Space>
          <Input
            style={{ width: 220 }}
            placeholder={t('registry.clusters')}
            value={clusters}
            onChange={(event) => setClusters(event.target.value)}
          />
        </Space>

        {discovery.data?.protectionTriggered ? (
          <Alert type="warning" showIcon message={t('registry.protectionTriggered')} style={{ marginBottom: 12 }} />
        ) : null}

        <Table
          rowKey="instanceId"
          size="small"
          columns={instanceColumns.filter((column) => column.key !== 'actions')}
          dataSource={discovery.data?.instances}
          loading={discovery.isLoading}
          pagination={false}
          scroll={{ x: 1100 }}
        />
      </Card>

      <Modal
        open={registerOpen}
        title={t('registry.register')}
        onCancel={() => setRegisterOpen(false)}
        onOk={() => registerForm.submit()}
        confirmLoading={register.isPending}
        okText={t('registry.register')}
        cancelText={t('action.cancel')}
      >
        <Form form={registerForm} layout="vertical" onFinish={(values) => register.mutate(values)}>
          <Form.Item name="ip" label={t('registry.ip')} rules={[{ required: true }]}>
            <Input placeholder="127.0.0.1" />
          </Form.Item>
          <Form.Item name="port" label={t('registry.port')} rules={[{ required: true }]}>
            <InputNumber min={1} max={65535} style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="clusterName" label={t('registry.cluster')}>
            <Input />
          </Form.Item>
          <Form.Item name="weight" label={t('registry.weight')}>
            <InputNumber min={0} step={0.1} style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="enabled" label={t('registry.enabled')} valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item name="ephemeral" label={t('registry.ephemeral')} valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item name="metadata" label={t('registry.metadata')} extra="key=value per line">
            <Input.TextArea rows={4} className="mono" />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={editing !== null}
        title={t('action.save')}
        onCancel={() => setEditing(null)}
        onOk={() => editForm.submit()}
        confirmLoading={update.isPending}
        okText={t('action.save')}
        cancelText={t('action.cancel')}
      >
        <Form form={editForm} layout="vertical" onFinish={(values) => update.mutate(values)}>
          <Form.Item name="ip" label={t('registry.ip')} rules={[{ required: true }]}>
            <Input disabled />
          </Form.Item>
          <Form.Item name="port" label={t('registry.port')} rules={[{ required: true }]}>
            <InputNumber disabled style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="clusterName" label={t('registry.cluster')}>
            <Input disabled />
          </Form.Item>
          <Form.Item name="weight" label={t('registry.weight')}>
            <InputNumber min={0} step={0.1} style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item name="enabled" label={t('registry.enabled')} valuePropName="checked">
            <Switch />
          </Form.Item>
          <Form.Item name="metadata" label={t('registry.metadata')} extra="key=value per line">
            <Input.TextArea rows={4} className="mono" />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
