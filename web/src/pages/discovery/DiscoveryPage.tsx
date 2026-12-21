import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { App, Button, Card, Form, Input, Modal, Popconfirm, Space, Switch, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { DeleteOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { createService, deleteService, fetchServices } from '../../api/registry';
import { describeError } from '../../api/client';
import type { ServiceSummary } from '../../api/types';
import { PageHeader } from '../../components/PageHeader';
import { ErrorState, LoadingState } from '../../components/StateViews';
import { useI18n } from '../../i18n';
import { useAuthStore } from '../../stores/authStore';
import { formatDateTime } from '../../utils/format';

export function DiscoveryPage() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const canManage = useAuthStore((state) => state.hasPermission('registry:manage'));

  const [namespaceFilter, setNamespaceFilter] = useState('');
  const [createOpen, setCreateOpen] = useState(false);
  const [form] = Form.useForm();

  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: ['services', namespaceFilter],
    queryFn: () => fetchServices(namespaceFilter || undefined)
  });

  const create = useMutation({
    mutationFn: createService,
    onSuccess: async () => {
      message.success(t('action.create'));
      setCreateOpen(false);
      form.resetFields();
      await queryClient.invalidateQueries({ queryKey: ['services'] });
    },
    onError: (mutationError) => message.error(describeError(mutationError))
  });

  const remove = useMutation({
    mutationFn: deleteService,
    onSuccess: async () => {
      message.success(t('action.delete'));
      await queryClient.invalidateQueries({ queryKey: ['services'] });
    },
    onError: (mutationError) => message.error(describeError(mutationError))
  });

  const columns: ColumnsType<ServiceSummary> = [
    { title: t('registry.namespace'), dataIndex: 'namespaceId', key: 'namespaceId', width: 150 },
    { title: t('registry.group'), dataIndex: 'groupName', key: 'groupName', width: 160 },
    {
      title: t('registry.serviceName'),
      dataIndex: 'serviceName',
      key: 'serviceName',
      render: (value: string, service) => (
        <a onClick={() => navigate(`/discovery/${service.id}`)}>{value}</a>
      )
    },
    {
      title: t('registry.ephemeral'),
      dataIndex: 'isEphemeral',
      key: 'isEphemeral',
      width: 110,
      render: (value: boolean) => <Tag color={value ? 'blue' : 'purple'}>{value ? t('common.yes') : t('common.no')}</Tag>
    },
    {
      title: t('registry.protection'),
      dataIndex: 'protectionThreshold',
      key: 'protectionThreshold',
      width: 130
    },
    {
      title: t('config.createdAt'),
      dataIndex: 'createdAt',
      key: 'createdAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    },
    {
      title: '',
      key: 'actions',
      width: 120,
      render: (_, service) => (
        <Space>
          <Button size="small" onClick={() => navigate(`/discovery/${service.id}`)}>
            {t('action.detail')}
          </Button>
          {canManage ? (
            <Popconfirm
              title={t('common.confirmDelete')}
              onConfirm={() => remove.mutate(service.id)}
              okText={t('action.confirm')}
              cancelText={t('action.cancel')}
            >
              <Button size="small" danger icon={<DeleteOutlined />} aria-label={t('action.delete')} />
            </Popconfirm>
          ) : null}
        </Space>
      )
    }
  ];

  if (isLoading) {
    return <LoadingState />;
  }

  if (error) {
    return <ErrorState message={describeError(error)} />;
  }

  return (
    <>
      <PageHeader
        title={t('nav.discovery')}
        extra={
          <>
            <Input.Search
              allowClear
              placeholder={t('registry.namespace')}
              style={{ width: 220 }}
              onSearch={(value) => setNamespaceFilter(value)}
            />
            <Button icon={<ReloadOutlined />} loading={isFetching} onClick={() => refetch()}>
              {t('action.refresh')}
            </Button>
            {canManage ? (
              <Button
                type="primary"
                icon={<PlusOutlined />}
                onClick={() => {
                  form.resetFields();
                  form.setFieldsValue({ namespaceId: 'public', groupName: 'DEFAULT_GROUP', isEphemeral: true });
                  setCreateOpen(true);
                }}
              >
                {t('registry.createService')}
              </Button>
            ) : null}
          </>
        }
      />

      <Card size="small">
        <Table
          rowKey="id"
          size="small"
          columns={columns}
          dataSource={data}
          pagination={{ pageSize: 20, showSizeChanger: true }}
        />
      </Card>

      <Modal
        open={createOpen}
        title={t('registry.createService')}
        onCancel={() => setCreateOpen(false)}
        onOk={() => form.submit()}
        confirmLoading={create.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form form={form} layout="vertical" onFinish={(values) => create.mutate(values)}>
          <Form.Item name="namespaceId" label={t('registry.namespace')}>
            <Input />
          </Form.Item>
          <Form.Item name="groupName" label={t('registry.group')}>
            <Input />
          </Form.Item>
          <Form.Item name="serviceName" label={t('registry.serviceName')} rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          <Form.Item name="isEphemeral" label={t('registry.ephemeral')} valuePropName="checked">
            <Switch />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
