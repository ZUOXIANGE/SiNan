import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { App, Button, Card, Form, Input, Modal, Popconfirm, Select, Space, Switch, Table, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { DeleteOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { useNavigate } from 'react-router-dom';
import { createApolloScope, createNacosScope, deleteScope, fetchScopes } from '../../api/configuration';
import { describeError } from '../../api/client';
import type { ConfigFormat, ConfigScopeSummary } from '../../api/types';
import { PageHeader } from '../../components/PageHeader';
import { ErrorState, LoadingState } from '../../components/StateViews';
import { useI18n } from '../../i18n';
import { useAuthStore } from '../../stores/authStore';
import { formatDateTime } from '../../utils/format';

const formats: ConfigFormat[] = ['Properties', 'Json', 'Yaml', 'Xml', 'Text', 'Toml'];

export function describeScope(scope: ConfigScopeSummary): string {
  return scope.protocol === 'Apollo'
    ? `${scope.appId} / ${scope.environment} / ${scope.cluster} / ${scope.namespaceName}`
    : `${scope.namespaceId} / ${scope.group} / ${scope.dataId}`;
}

export function ConfigurationPage() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const canEdit = useAuthStore((state) => state.hasPermission('config:edit'));
  const canDelete = useAuthStore((state) => state.hasPermission('config:delete'));

  const [apolloOpen, setApolloOpen] = useState(false);
  const [nacosOpen, setNacosOpen] = useState(false);
  const [apolloForm] = Form.useForm();
  const [nacosForm] = Form.useForm();

  const { data, isLoading, error, refetch, isFetching } = useQuery({
    queryKey: ['config-scopes'],
    queryFn: fetchScopes
  });

  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['config-scopes'] });

  const createApollo = useMutation({
    mutationFn: createApolloScope,
    onSuccess: async () => {
      message.success(t('action.create'));
      setApolloOpen(false);
      apolloForm.resetFields();
      await invalidate();
    },
    onError: (mutationError) => message.error(describeError(mutationError))
  });

  const createNacos = useMutation({
    mutationFn: createNacosScope,
    onSuccess: async () => {
      message.success(t('action.create'));
      setNacosOpen(false);
      nacosForm.resetFields();
      await invalidate();
    },
    onError: (mutationError) => message.error(describeError(mutationError))
  });

  const remove = useMutation({
    mutationFn: deleteScope,
    onSuccess: async () => {
      message.success(t('action.delete'));
      await invalidate();
    },
    onError: (mutationError) => message.error(describeError(mutationError))
  });

  const columns: ColumnsType<ConfigScopeSummary> = [
    {
      title: t('config.protocol'),
      dataIndex: 'protocol',
      key: 'protocol',
      width: 100,
      render: (value: string) => <Tag color={value === 'Apollo' ? 'blue' : 'green'}>{value}</Tag>
    },
    {
      title: t('config.coordinates'),
      key: 'coordinates',
      render: (_, scope) => (
        <a onClick={() => navigate(`/configuration/${scope.id}`)}>{describeScope(scope)}</a>
      )
    },
    { title: t('config.format'), dataIndex: 'format', key: 'format', width: 110 },
    { title: t('config.version'), dataIndex: 'latestVersion', key: 'latestVersion', width: 90 },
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
      render: (_, scope) => (
        <Space>
          <Button size="small" onClick={() => navigate(`/configuration/${scope.id}`)}>
            {t('action.detail')}
          </Button>
          {canDelete ? (
            <Popconfirm
              title={t('common.confirmDelete')}
              onConfirm={() => remove.mutate(scope.id)}
              okText={t('action.confirm')}
              cancelText={t('action.cancel')}
            >
              <Button size="small" danger icon={<DeleteOutlined />} aria-label={t('config.deleteScope')} />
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
        title={t('nav.configuration')}
        extra={
          <>
            <Button icon={<ReloadOutlined />} loading={isFetching} onClick={() => refetch()}>
              {t('action.refresh')}
            </Button>
            {canEdit ? (
              <>
                <Button icon={<PlusOutlined />} onClick={() => setApolloOpen(true)}>
                  {t('config.createApollo')}
                </Button>
                <Button type="primary" icon={<PlusOutlined />} onClick={() => setNacosOpen(true)}>
                  {t('config.createNacos')}
                </Button>
              </>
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
        open={apolloOpen}
        title={t('config.createApollo')}
        onCancel={() => setApolloOpen(false)}
        onOk={() => apolloForm.submit()}
        confirmLoading={createApollo.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form
          form={apolloForm}
          layout="vertical"
          initialValues={{ format: 'Properties', environment: 'DEV', isPublic: false }}
          onFinish={(values) => createApollo.mutate(values)}
        >
          <Form.Item name="appId" label={t('config.appId')} rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          <Form.Item name="environment" label={t('config.environment')} rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          <Form.Item name="cluster" label={t('config.cluster')}>
            <Input placeholder="default" />
          </Form.Item>
          <Form.Item name="namespace" label={t('config.namespace')} rules={[{ required: true }]}>
            <Input placeholder="application" />
          </Form.Item>
          <Form.Item name="format" label={t('config.format')} rules={[{ required: true }]}>
            <Select options={formats.map((value) => ({ value, label: value }))} />
          </Form.Item>
          <Form.Item name="isPublic" label={t('config.isPublic')} valuePropName="checked">
            <Switch />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={nacosOpen}
        title={t('config.createNacos')}
        onCancel={() => setNacosOpen(false)}
        onOk={() => nacosForm.submit()}
        confirmLoading={createNacos.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form
          form={nacosForm}
          layout="vertical"
          initialValues={{ format: 'Yaml', namespaceId: 'public', group: 'DEFAULT_GROUP' }}
          onFinish={(values) => createNacos.mutate(values)}
        >
          <Form.Item name="namespaceId" label={t('config.namespaceId')}>
            <Input />
          </Form.Item>
          <Form.Item name="group" label={t('config.group')}>
            <Input />
          </Form.Item>
          <Form.Item name="dataId" label={t('config.dataId')} rules={[{ required: true }]}>
            <Input placeholder="application.yaml" />
          </Form.Item>
          <Form.Item name="format" label={t('config.format')} rules={[{ required: true }]}>
            <Select options={formats.map((value) => ({ value, label: value }))} />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
