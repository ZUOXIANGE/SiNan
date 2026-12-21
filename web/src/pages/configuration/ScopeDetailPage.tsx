import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  App,
  Button,
  Card,
  Descriptions,
  Drawer,
  Form,
  Input,
  Modal,
  Popconfirm,
  Select,
  Space,
  Table,
  Tabs,
  Tag,
  Typography
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ArrowLeftOutlined, DeleteOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { useNavigate, useParams } from 'react-router-dom';
import {
  abandonBranch,
  createBranch,
  deleteItem,
  fetchBranches,
  fetchHistory,
  fetchItems,
  fetchLatestRelease,
  fetchReleases,
  fetchScope,
  publish,
  rollback,
  setDraftContent,
  updateBranchRules,
  upsertItem
} from '../../api/configuration';
import { describeError } from '../../api/client';
import type {
  ConfigHistorySummary,
  ConfigItemSummary,
  ConfigItemType,
  ConfigReleaseSummary,
  GrayReleaseRuleItem,
  GrayRuleSummary
} from '../../api/types';
import { PageHeader } from '../../components/PageHeader';
import { ErrorState, LoadingState } from '../../components/StateViews';
import { useI18n } from '../../i18n';
import { useAuthStore } from '../../stores/authStore';
import { diffLines } from '../../utils/diff';
import { formatDateTime } from '../../utils/format';
import { describeScope } from './ConfigurationPage';

const itemTypes: ConfigItemType[] = ['String', 'Number', 'Boolean', 'Json'];

function toRuleItems(
  values: { clientAppId: string; clientIps?: string; clientLabels?: string }[]
): GrayReleaseRuleItem[] {
  return values.map((value) => ({
    clientAppId: value.clientAppId,
    clientIpList: (value.clientIps ?? '')
      .split(',')
      .map((entry) => entry.trim())
      .filter(Boolean),
    clientLabelList: (value.clientLabels ?? '')
      .split(',')
      .map((entry) => entry.trim())
      .filter(Boolean)
  }));
}

export function ScopeDetailPage() {
  const { scopeId = '' } = useParams();
  const { t } = useI18n();
  const navigate = useNavigate();
  const { message } = App.useApp();
  const queryClient = useQueryClient();

  const canEdit = useAuthStore((state) => state.hasPermission('config:edit'));
  const canPublish = useAuthStore((state) => state.hasPermission('config:publish'));
  const canRollback = useAuthStore((state) => state.hasPermission('config:rollback'));
  const canDelete = useAuthStore((state) => state.hasPermission('config:delete'));

  const [itemModalOpen, setItemModalOpen] = useState(false);
  const [editingKey, setEditingKey] = useState<string | null>(null);
  const [itemForm] = Form.useForm();

  const [content, setContent] = useState('');
  const [contentTouched, setContentTouched] = useState(false);

  const [publishOpen, setPublishOpen] = useState(false);
  const [publishForm] = Form.useForm();

  const [viewing, setViewing] = useState<ConfigReleaseSummary | null>(null);
  const [compareOpen, setCompareOpen] = useState(false);
  const [leftVersion, setLeftVersion] = useState<number | null>(null);
  const [rightVersion, setRightVersion] = useState<number | null>(null);

  const [branchOpen, setBranchOpen] = useState(false);
  const [editingBranch, setEditingBranch] = useState<string | null>(null);
  const [branchForm] = Form.useForm();

  const scope = useQuery({ queryKey: ['config-scope', scopeId], queryFn: () => fetchScope(scopeId) });
  const items = useQuery({ queryKey: ['config-items', scopeId], queryFn: () => fetchItems(scopeId) });
  const releases = useQuery({ queryKey: ['config-releases', scopeId], queryFn: () => fetchReleases(scopeId) });
  const history = useQuery({ queryKey: ['config-history', scopeId], queryFn: () => fetchHistory(scopeId) });
  const branches = useQuery({ queryKey: ['config-branches', scopeId], queryFn: () => fetchBranches(scopeId) });
  const latest = useQuery({
    queryKey: ['config-latest', scopeId],
    queryFn: () => fetchLatestRelease(scopeId),
    retry: false
  });

  useEffect(() => {
    if (!contentTouched) {
      setContent(latest.data?.content ?? '');
    }
  }, [latest.data, contentTouched]);

  const invalidateAll = async () => {
    await queryClient.invalidateQueries({ queryKey: ['config-scope', scopeId] });
    await queryClient.invalidateQueries({ queryKey: ['config-items', scopeId] });
    await queryClient.invalidateQueries({ queryKey: ['config-releases', scopeId] });
    await queryClient.invalidateQueries({ queryKey: ['config-history', scopeId] });
    await queryClient.invalidateQueries({ queryKey: ['config-branches', scopeId] });
    await queryClient.invalidateQueries({ queryKey: ['config-latest', scopeId] });
  };

  const saveItem = useMutation({
    mutationFn: (values: { key: string; value: string; type: ConfigItemType; comment?: string }) =>
      upsertItem(scopeId, values.key, { value: values.value, type: values.type, comment: values.comment }),
    onSuccess: async () => {
      message.success(t('action.save'));
      setItemModalOpen(false);
      itemForm.resetFields();
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const removeItem = useMutation({
    mutationFn: (key: string) => deleteItem(scopeId, key),
    onSuccess: async () => {
      message.success(t('action.delete'));
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const saveContent = useMutation({
    mutationFn: () => setDraftContent(scopeId, content),
    onSuccess: async () => {
      message.success(t('action.save'));
      setContentTouched(false);
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const publishMutation = useMutation({
    mutationFn: (values: { name?: string; comment?: string }) => publish(scopeId, values),
    onSuccess: async () => {
      message.success(t('config.publish'));
      setPublishOpen(false);
      publishForm.resetFields();
      setContentTouched(false);
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const rollbackMutation = useMutation({
    mutationFn: (version: number) => rollback(scopeId, { targetVersion: version }),
    onSuccess: async () => {
      message.success(t('config.rollback'));
      setContentTouched(false);
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const createBranchMutation = useMutation({
    mutationFn: (values: {
      branchName: string;
      rules: { clientAppId: string; clientIps?: string; clientLabels?: string }[];
    }) => createBranch(scopeId, { branchName: values.branchName, rules: toRuleItems(values.rules) }),
    onSuccess: async () => {
      message.success(t('action.create'));
      setBranchOpen(false);
      branchForm.resetFields();
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const updateRulesMutation = useMutation({
    mutationFn: (input: { branchName: string; rules: GrayReleaseRuleItem[] }) =>
      updateBranchRules(scopeId, input.branchName, input.rules),
    onSuccess: async () => {
      message.success(t('action.save'));
      setBranchOpen(false);
      setEditingBranch(null);
      branchForm.resetFields();
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const abandonMutation = useMutation({
    mutationFn: (branchName: string) => abandonBranch(scopeId, branchName),
    onSuccess: async () => {
      message.success(t('config.abandon'));
      await invalidateAll();
    },
    onError: (error) => message.error(describeError(error))
  });

  const itemColumns: ColumnsType<ConfigItemSummary> = [
    { title: t('config.key'), dataIndex: 'key', key: 'key', width: 220 },
    {
      title: t('config.value'),
      dataIndex: 'value',
      key: 'value',
      render: (value: string) => <span className="mono">{value}</span>
    },
    { title: t('config.type'), dataIndex: 'type', key: 'type', width: 100 },
    { title: t('config.comment'), dataIndex: 'comment', key: 'comment' },
    { title: t('config.updatedBy'), dataIndex: 'updatedBy', key: 'updatedBy', width: 140 },
    {
      title: t('config.updatedAt'),
      dataIndex: 'updatedAt',
      key: 'updatedAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    },
    {
      title: '',
      key: 'actions',
      width: 130,
      render: (_, item) => (
        <Space>
          {canEdit ? (
            <Button
              size="small"
              onClick={() => {
                setEditingKey(item.key);
                itemForm.setFieldsValue({
                  key: item.key,
                  value: item.value,
                  type: item.type,
                  comment: item.comment
                });
                setItemModalOpen(true);
              }}
            >
              {t('action.save')}
            </Button>
          ) : null}
          {canDelete ? (
            <Popconfirm
              title={t('common.confirmDelete')}
              onConfirm={() => removeItem.mutate(item.key)}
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

  const releaseColumns: ColumnsType<ConfigReleaseSummary> = [
    { title: t('config.version'), dataIndex: 'version', key: 'version', width: 90 },
    { title: t('config.releaseName'), dataIndex: 'name', key: 'name' },
    {
      title: t('config.branchName'),
      dataIndex: 'branchName',
      key: 'branchName',
      width: 130,
      render: (value: string | null) => (value ? <Tag>{value}</Tag> : '-')
    },
    { title: t('config.publishedBy'), dataIndex: 'publishedBy', key: 'publishedBy', width: 140 },
    {
      title: t('config.publishedAt'),
      dataIndex: 'publishedAt',
      key: 'publishedAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    },
    {
      title: '',
      key: 'actions',
      width: 170,
      render: (_, release) => (
        <Space>
          <Button size="small" onClick={() => setViewing(release)}>
            {t('action.detail')}
          </Button>
          {canRollback && !release.isAbandoned ? (
            <Popconfirm
              title={t('governance.riskConfirm')}
              onConfirm={() => rollbackMutation.mutate(release.version)}
              okText={t('action.confirm')}
              cancelText={t('action.cancel')}
            >
              <Button size="small" danger>
                {t('config.rollback')}
              </Button>
            </Popconfirm>
          ) : null}
        </Space>
      )
    }
  ];

  const historyColumns: ColumnsType<ConfigHistorySummary> = [
    {
      title: t('config.operation'),
      dataIndex: 'operation',
      key: 'operation',
      width: 160,
      render: (value: string) => <Tag>{value}</Tag>
    },
    { title: t('config.operator'), dataIndex: 'operator', key: 'operator', width: 150 },
    { title: t('config.comment'), dataIndex: 'operationContext', key: 'operationContext' },
    {
      title: t('audit.occurredAt'),
      dataIndex: 'occurredAt',
      key: 'occurredAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    }
  ];

  const branchColumns: ColumnsType<GrayRuleSummary> = [
    { title: t('config.branchName'), dataIndex: 'branchName', key: 'branchName', width: 160 },
    {
      title: t('config.branchStatus'),
      dataIndex: 'branchStatus',
      key: 'branchStatus',
      width: 120,
      render: (value: string) => <Tag color={value === 'Active' ? 'green' : 'default'}>{value}</Tag>
    },
    {
      title: t('config.rules'),
      key: 'rules',
      render: (_, branch) =>
        branch.rules
          .map(
            (rule) =>
              `${rule.clientAppId} [${rule.clientIpList.join(', ')}] [${rule.clientLabelList.join(', ')}]`
          )
          .join(' ; ') || '-'
    },
    { title: t('config.updatedBy'), dataIndex: 'updatedBy', key: 'updatedBy', width: 140 },
    {
      title: '',
      key: 'actions',
      width: 120,
      render: (_, branch) =>
        branch.branchStatus === 'Active' ? (
          <Space>
            {canEdit ? (
              <Button
                size="small"
                onClick={() => {
                  setEditingBranch(branch.branchName);
                  branchForm.setFieldsValue({
                    branchName: branch.branchName,
                    rules: branch.rules.map((rule) => ({
                      clientAppId: rule.clientAppId,
                      clientIps: rule.clientIpList.join(', '),
                      clientLabels: rule.clientLabelList.join(', ')
                    }))
                  });
                  setBranchOpen(true);
                }}
              >
                {t('config.rules')}
              </Button>
            ) : null}
            {canDelete ? (
              <Popconfirm
                title={t('governance.riskConfirm')}
                onConfirm={() => abandonMutation.mutate(branch.branchName)}
                okText={t('action.confirm')}
                cancelText={t('action.cancel')}
              >
                <Button size="small" danger>
                  {t('config.abandon')}
                </Button>
              </Popconfirm>
            ) : null}
          </Space>
        ) : null
    }
  ];

  const releaseOptions = (releases.data ?? []).map((release) => ({
    value: release.version,
    label: `v${release.version} · ${release.name || '-'} · ${formatDateTime(release.publishedAt)}`
  }));

  const compareResult = useMemo(() => {
    if (leftVersion === null || rightVersion === null) {
      return [];
    }

    const left = releases.data?.find((release) => release.version === leftVersion)?.content ?? '';
    const right = releases.data?.find((release) => release.version === rightVersion)?.content ?? '';
    return diffLines(left, right);
  }, [leftVersion, rightVersion, releases.data]);

  if (scope.isLoading) {
    return <LoadingState />;
  }

  if (scope.error || !scope.data) {
    return <ErrorState message={describeError(scope.error)} />;
  }

  return (
    <>
      <PageHeader
        title={describeScope(scope.data)}
        subtitle={`${scope.data.protocol} · ${scope.data.format} · v${scope.data.latestVersion}`}
        extra={
          <>
            <Button icon={<ArrowLeftOutlined />} onClick={() => navigate('/configuration')}>
              {t('action.back')}
            </Button>
            <Button
              icon={<ReloadOutlined />}
              loading={scope.isFetching}
              onClick={() => {
                void invalidateAll();
              }}
            >
              {t('action.refresh')}
            </Button>
            {canPublish ? (
              <Button type="primary" onClick={() => setPublishOpen(true)}>
                {t('config.publish')}
              </Button>
            ) : null}
          </>
        }
      />

      <Card size="small" className="page-card">
        <Descriptions size="small" column={{ xs: 1, md: 3 }}>
          <Descriptions.Item label={t('config.protocol')}>{scope.data.protocol}</Descriptions.Item>
          <Descriptions.Item label={t('config.format')}>{scope.data.format}</Descriptions.Item>
          <Descriptions.Item label={t('config.version')}>{scope.data.latestVersion}</Descriptions.Item>
          <Descriptions.Item label={t('config.createdAt')}>
            {formatDateTime(scope.data.createdAt)}
          </Descriptions.Item>
          <Descriptions.Item label="NotificationKey" span={2}>
            <span className="mono">{scope.data.notificationKey}</span>
          </Descriptions.Item>
        </Descriptions>
      </Card>

      <Card size="small">
        <Tabs
          items={[
            {
              key: 'items',
              label: t('config.items'),
              children: (
                <>
                  {canEdit ? (
                    <Button
                      icon={<PlusOutlined />}
                      style={{ marginBottom: 12 }}
                      onClick={() => {
                        setEditingKey(null);
                        itemForm.resetFields();
                        itemForm.setFieldsValue({ type: 'String' });
                        setItemModalOpen(true);
                      }}
                    >
                      {t('action.create')}
                    </Button>
                  ) : null}
                  <Table
                    rowKey="id"
                    size="small"
                    columns={itemColumns}
                    dataSource={items.data}
                    loading={items.isLoading}
                    pagination={{ pageSize: 20 }}
                  />
                </>
              )
            },
            {
              key: 'content',
              label: t('config.content'),
              children: (
                <>
                  <Input.TextArea
                    value={content}
                    onChange={(event) => {
                      setContent(event.target.value);
                      setContentTouched(true);
                    }}
                    rows={18}
                    spellCheck={false}
                    className="mono"
                    disabled={!canEdit}
                  />
                  {canEdit ? (
                    <Button
                      type="primary"
                      style={{ marginTop: 12 }}
                      loading={saveContent.isPending}
                      onClick={() => saveContent.mutate()}
                    >
                      {t('action.save')}
                    </Button>
                  ) : null}
                </>
              )
            },
            {
              key: 'releases',
              label: t('config.releases'),
              children: (
                <>
                  <Button style={{ marginBottom: 12 }} onClick={() => setCompareOpen(true)}>
                    {t('config.compare')}
                  </Button>
                  <Table
                    rowKey="id"
                    size="small"
                    columns={releaseColumns}
                    dataSource={releases.data}
                    loading={releases.isLoading}
                    pagination={{ pageSize: 10 }}
                  />
                </>
              )
            },
            {
              key: 'history',
              label: t('config.history'),
              children: (
                <Table
                  rowKey="id"
                  size="small"
                  columns={historyColumns}
                  dataSource={history.data}
                  loading={history.isLoading}
                  pagination={{ pageSize: 20 }}
                />
              )
            },
            {
              key: 'branches',
              label: t('config.branches'),
              children: (
                <>
                  {canEdit ? (
                    <Button
                      icon={<PlusOutlined />}
                      style={{ marginBottom: 12 }}
                      onClick={() => {
                        setEditingBranch(null);
                        branchForm.resetFields();
                        branchForm.setFieldsValue({ rules: [{ clientAppId: '' }] });
                        setBranchOpen(true);
                      }}
                    >
                      {t('action.create')}
                    </Button>
                  ) : null}
                  <Table
                    rowKey="id"
                    size="small"
                    columns={branchColumns}
                    dataSource={branches.data}
                    loading={branches.isLoading}
                    pagination={false}
                  />
                </>
              )
            }
          ]}
        />
      </Card>

      <Modal
        open={itemModalOpen}
        title={editingKey ? t('action.save') : t('action.create')}
        onCancel={() => setItemModalOpen(false)}
        onOk={() => itemForm.submit()}
        confirmLoading={saveItem.isPending}
        okText={t('action.save')}
        cancelText={t('action.cancel')}
      >
        <Form form={itemForm} layout="vertical" onFinish={(values) => saveItem.mutate(values)}>
          <Form.Item name="key" label={t('config.key')} rules={[{ required: true }]}>
            <Input disabled={editingKey !== null} />
          </Form.Item>
          <Form.Item name="value" label={t('config.value')} rules={[{ required: true }]}>
            <Input.TextArea rows={4} className="mono" />
          </Form.Item>
          <Form.Item name="type" label={t('config.type')} rules={[{ required: true }]}>
            <Select options={itemTypes.map((value) => ({ value, label: value }))} />
          </Form.Item>
          <Form.Item name="comment" label={t('config.comment')}>
            <Input />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={publishOpen}
        title={t('config.publish')}
        onCancel={() => setPublishOpen(false)}
        onOk={() => publishForm.submit()}
        confirmLoading={publishMutation.isPending}
        okText={t('config.publish')}
        cancelText={t('action.cancel')}
      >
        <Form form={publishForm} layout="vertical" onFinish={(values) => publishMutation.mutate(values)}>
          <Form.Item name="name" label={t('config.releaseName')}>
            <Input />
          </Form.Item>
          <Form.Item name="comment" label={t('config.comment')}>
            <Input.TextArea rows={3} />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={branchOpen}
        title={t('config.branches')}
        width={640}
        onCancel={() => {
          setBranchOpen(false);
          setEditingBranch(null);
        }}
        onOk={() => branchForm.submit()}
        confirmLoading={createBranchMutation.isPending || updateRulesMutation.isPending}
        okText={editingBranch ? t('action.save') : t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form
          form={branchForm}
          layout="vertical"
          onFinish={(values) => {
            if (editingBranch) {
              updateRulesMutation.mutate({ branchName: editingBranch, rules: toRuleItems(values.rules) });
              return;
            }

            createBranchMutation.mutate(values);
          }}
        >
          <Form.Item name="branchName" label={t('config.branchName')} rules={[{ required: true }]}>
            <Input placeholder="gray-1" disabled={editingBranch !== null} />
          </Form.Item>
          <Form.List name="rules">
            {(fields, { add, remove }) => (
              <>
                {fields.map((field) => (
                  <Card size="small" key={field.key} style={{ marginBottom: 8 }}>
                    <Form.Item
                      name={[field.name, 'clientAppId']}
                      label={t('config.clientAppId')}
                      rules={[{ required: true }]}
                    >
                      <Input />
                    </Form.Item>
                    <Form.Item name={[field.name, 'clientIps']} label={t('config.clientIps')}>
                      <Input placeholder="10.0.0.1, 10.0.0.2" />
                    </Form.Item>
                    <Form.Item name={[field.name, 'clientLabels']} label={t('config.clientLabels')}>
                      <Input placeholder="canary, beta" />
                    </Form.Item>
                    <Button danger size="small" onClick={() => remove(field.name)}>
                      {t('action.delete')}
                    </Button>
                  </Card>
                ))}
                <Button icon={<PlusOutlined />} onClick={() => add({ clientAppId: '' })}>
                  {t('config.rules')}
                </Button>
              </>
            )}
          </Form.List>
        </Form>
      </Modal>

      <Drawer
        open={viewing !== null}
        title={viewing ? `v${viewing.version} · ${viewing.name}` : ''}
        width={640}
        onClose={() => setViewing(null)}
      >
        {viewing ? (
          <>
            <Descriptions size="small" column={1} style={{ marginBottom: 12 }}>
              <Descriptions.Item label={t('config.publishedBy')}>{viewing.publishedBy}</Descriptions.Item>
              <Descriptions.Item label={t('config.publishedAt')}>
                {formatDateTime(viewing.publishedAt)}
              </Descriptions.Item>
              <Descriptions.Item label="md5">
                <span className="mono">{viewing.md5 ?? '-'}</span>
              </Descriptions.Item>
            </Descriptions>
            <pre className="code-block mono">{viewing.content ?? ''}</pre>
          </>
        ) : null}
      </Drawer>

      <Modal
        open={compareOpen}
        title={t('config.compare')}
        width={820}
        onCancel={() => setCompareOpen(false)}
        footer={null}
      >
        <Space style={{ marginBottom: 12 }} wrap>
          <Select
            style={{ width: 280 }}
            placeholder={t('config.targetVersion')}
            options={releaseOptions}
            onChange={(value: number) => setLeftVersion(value)}
          />
          <Select
            style={{ width: 280 }}
            placeholder={t('config.targetVersion')}
            options={releaseOptions}
            onChange={(value: number) => setRightVersion(value)}
          />
        </Space>
        <div className="code-block mono">
          {compareResult.length === 0 ? (
            <Typography.Text type="secondary">{t('common.empty')}</Typography.Text>
          ) : (
            compareResult.map((line, index) => (
              <div
                key={index}
                style={{
                  background:
                    line.type === 'added'
                      ? 'rgba(82, 196, 26, 0.18)'
                      : line.type === 'removed'
                        ? 'rgba(255, 77, 79, 0.18)'
                        : 'transparent'
                }}
              >
                {line.type === 'added' ? '+' : line.type === 'removed' ? '-' : ' '} {line.text}
              </div>
            ))
          )}
        </div>
      </Modal>
    </>
  );
}
