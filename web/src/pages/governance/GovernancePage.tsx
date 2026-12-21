import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  App,
  Button,
  Card,
  Checkbox,
  Form,
  Input,
  Modal,
  Popconfirm,
  Select,
  Table,
  Tabs,
  Tag
} from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { DeleteOutlined, PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import {
  createGrant,
  createRole,
  createUser,
  fetchGrants,
  fetchRoles,
  fetchUsers,
  grantRolePermissions,
  revokeGrant,
  setUserRoles
} from '../../api/identity';
import { fetchPermissionCatalog } from '../../api/overview';
import { describeError } from '../../api/client';
import { GrantAction } from '../../api/types';
import type { GrantSubjectType, GrantSummary, ResourceType, RoleSummary, UserSummary } from '../../api/types';
import { PageHeader } from '../../components/PageHeader';
import { ErrorState, LoadingState } from '../../components/StateViews';
import { useI18n } from '../../i18n';
import { useAuthStore } from '../../stores/authStore';
import { formatDateTime } from '../../utils/format';

const actionFlags: { value: number; label: string }[] = [
  { value: GrantAction.View, label: 'View' },
  { value: GrantAction.Edit, label: 'Edit' },
  { value: GrantAction.Publish, label: 'Publish' },
  { value: GrantAction.Rollback, label: 'Rollback' },
  { value: GrantAction.Delete, label: 'Delete' },
  { value: GrantAction.Manage, label: 'Manage' }
];

const resourceTypes: ResourceType[] = ['Global', 'Namespace', 'Group', 'App', 'Service'];

function decodeActions(actions: number): string {
  return actionFlags
    .filter((flag) => (actions & flag.value) === flag.value)
    .map((flag) => flag.label)
    .join(', ');
}

export function GovernancePage() {
  const { t } = useI18n();
  const { message } = App.useApp();
  const queryClient = useQueryClient();

  const canManageIdentity = useAuthStore((state) => state.hasPermission('identity:manage'));
  const canViewIdentity = useAuthStore((state) => state.hasPermission('identity:view'));
  const canManageGovernance = useAuthStore((state) => state.hasPermission('governance:manage'));
  const canViewGovernance = useAuthStore((state) => state.hasPermission('governance:view'));

  const [userOpen, setUserOpen] = useState(false);
  const [userForm] = Form.useForm();
  const [roleTarget, setRoleTarget] = useState<UserSummary | null>(null);
  const [roleIds, setRoleIds] = useState<string[]>([]);

  const [roleOpen, setRoleOpen] = useState(false);
  const [roleForm] = Form.useForm();
  const [permissionTarget, setPermissionTarget] = useState<RoleSummary | null>(null);
  const [permissionCodes, setPermissionCodes] = useState<string[]>([]);

  const [grantOpen, setGrantOpen] = useState(false);
  const [grantForm] = Form.useForm();

  const users = useQuery({ queryKey: ['users'], queryFn: fetchUsers, enabled: canViewIdentity });
  const roles = useQuery({ queryKey: ['roles'], queryFn: fetchRoles, enabled: canViewIdentity });
  const grants = useQuery({ queryKey: ['grants'], queryFn: fetchGrants, enabled: canViewGovernance });
  const catalog = useQuery({ queryKey: ['permissions'], queryFn: fetchPermissionCatalog });

  const invalidate = async () => {
    await queryClient.invalidateQueries({ queryKey: ['users'] });
    await queryClient.invalidateQueries({ queryKey: ['roles'] });
    await queryClient.invalidateQueries({ queryKey: ['grants'] });
  };

  const createUserMutation = useMutation({
    mutationFn: createUser,
    onSuccess: async () => {
      message.success(t('action.create'));
      setUserOpen(false);
      userForm.resetFields();
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const assignRolesMutation = useMutation({
    mutationFn: (input: { userId: string; roleIds: string[] }) => setUserRoles(input.userId, input.roleIds),
    onSuccess: async () => {
      message.success(t('action.save'));
      setRoleTarget(null);
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const createRoleMutation = useMutation({
    mutationFn: createRole,
    onSuccess: async () => {
      message.success(t('action.create'));
      setRoleOpen(false);
      roleForm.resetFields();
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const grantPermissionsMutation = useMutation({
    mutationFn: (input: { roleId: string; permissions: string[] }) =>
      grantRolePermissions(input.roleId, input.permissions),
    onSuccess: async () => {
      message.success(t('action.save'));
      setPermissionTarget(null);
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const createGrantMutation = useMutation({
    mutationFn: createGrant,
    onSuccess: async () => {
      message.success(t('action.create'));
      setGrantOpen(false);
      grantForm.resetFields();
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const revokeMutation = useMutation({
    mutationFn: revokeGrant,
    onSuccess: async () => {
      message.success(t('governance.revoke'));
      await invalidate();
    },
    onError: (error) => message.error(describeError(error))
  });

  const userColumns: ColumnsType<UserSummary> = [
    { title: t('governance.username'), dataIndex: 'username', key: 'username' },
    { title: t('governance.displayName'), dataIndex: 'displayName', key: 'displayName' },
    { title: t('governance.email'), dataIndex: 'email', key: 'email' },
    {
      title: t('governance.enabled'),
      dataIndex: 'enabled',
      key: 'enabled',
      width: 100,
      render: (value: boolean) => <Tag color={value ? 'green' : 'red'}>{value ? t('common.yes') : t('common.no')}</Tag>
    },
    {
      title: t('governance.roles'),
      dataIndex: 'roles',
      key: 'roles',
      render: (value: string[]) => value.map((role) => <Tag key={role}>{role}</Tag>)
    },
    {
      title: '',
      key: 'actions',
      width: 130,
      render: (_, user) =>
        canManageIdentity ? (
          <Button
            size="small"
            onClick={() => {
              const assigned = (roles.data ?? [])
                .filter((role) => user.roles.includes(role.name))
                .map((role) => role.id);
              setRoleIds(assigned);
              setRoleTarget(user);
            }}
          >
            {t('governance.assignRoles')}
          </Button>
        ) : null
    }
  ];

  const roleColumns: ColumnsType<RoleSummary> = [
    { title: t('governance.roleName'), dataIndex: 'name', key: 'name', width: 160 },
    { title: t('governance.description'), dataIndex: 'description', key: 'description' },
    {
      title: t('governance.system'),
      dataIndex: 'isSystem',
      key: 'isSystem',
      width: 110,
      render: (value: boolean) => (value ? <Tag color="blue">{t('common.yes')}</Tag> : t('common.no'))
    },
    {
      title: t('governance.permissions'),
      dataIndex: 'permissions',
      key: 'permissions',
      render: (value: string[]) => value.map((code) => <Tag key={code}>{code}</Tag>)
    },
    {
      title: '',
      key: 'actions',
      width: 150,
      render: (_, role) =>
        canManageIdentity ? (
          <Button
            size="small"
            onClick={() => {
              setPermissionCodes(role.permissions);
              setPermissionTarget(role);
            }}
          >
            {t('governance.grantPermissions')}
          </Button>
        ) : null
    }
  ];

  const grantColumns: ColumnsType<GrantSummary> = [
    {
      title: t('governance.subjectType'),
      dataIndex: 'subjectType',
      key: 'subjectType',
      width: 120,
      render: (value: string) => <Tag>{value}</Tag>
    },
    {
      title: t('governance.subject'),
      dataIndex: 'subjectId',
      key: 'subjectId',
      render: (value: string) => {
        const user = (users.data ?? []).find((candidate) => candidate.id === value);
        const role = (roles.data ?? []).find((candidate) => candidate.id === value);
        return user?.username ?? role?.name ?? <span className="mono">{value}</span>;
      }
    },
    {
      title: t('governance.resourceType'),
      dataIndex: 'resourceType',
      key: 'resourceType',
      width: 130,
      render: (value: string) => <Tag>{value}</Tag>
    },
    { title: t('governance.resourceId'), dataIndex: 'resourceId', key: 'resourceId' },
    {
      title: t('governance.actions'),
      dataIndex: 'actions',
      key: 'actions',
      render: (value: number) => decodeActions(value)
    },
    { title: t('governance.createdBy'), dataIndex: 'createdBy', key: 'createdBy', width: 140 },
    {
      title: t('config.createdAt'),
      dataIndex: 'createdAt',
      key: 'createdAt',
      width: 180,
      render: (value: string) => formatDateTime(value)
    },
    {
      title: '',
      key: 'actionsColumn',
      width: 100,
      render: (_, grant) =>
        canManageGovernance ? (
          <Popconfirm
            title={t('governance.riskConfirm')}
            onConfirm={() => revokeMutation.mutate(grant.id)}
            okText={t('action.confirm')}
            cancelText={t('action.cancel')}
          >
            <Button size="small" danger icon={<DeleteOutlined />} aria-label={t('governance.revoke')} />
          </Popconfirm>
        ) : null
    }
  ];

  const permissionOptions = (catalog.data ?? []).map((entry) => ({
    value: entry.code,
    label: `${entry.code} — ${entry.description}`
  }));

  const subjectType = Form.useWatch('subjectType', grantForm) as GrantSubjectType | undefined;

  if (users.isLoading || roles.isLoading) {
    return <LoadingState />;
  }

  if (users.error || roles.error) {
    return <ErrorState message={describeError(users.error ?? roles.error)} />;
  }

  return (
    <>
      <PageHeader
        title={t('nav.governance')}
        extra={
          <Button
            icon={<ReloadOutlined />}
            onClick={() => {
              void invalidate();
            }}
          >
            {t('action.refresh')}
          </Button>
        }
      />

      <Card size="small">
        <Tabs
          items={[
            {
              key: 'users',
              label: t('governance.users'),
              children: (
                <>
                  {canManageIdentity ? (
                    <Button
                      icon={<PlusOutlined />}
                      style={{ marginBottom: 12 }}
                      onClick={() => {
                        userForm.resetFields();
                        setUserOpen(true);
                      }}
                    >
                      {t('governance.createUser')}
                    </Button>
                  ) : null}
                  <Table rowKey="id" size="small" columns={userColumns} dataSource={users.data} />
                </>
              )
            },
            {
              key: 'roles',
              label: t('governance.roles'),
              children: (
                <>
                  {canManageIdentity ? (
                    <Button
                      icon={<PlusOutlined />}
                      style={{ marginBottom: 12 }}
                      onClick={() => {
                        roleForm.resetFields();
                        roleForm.setFieldsValue({ permissions: [] });
                        setRoleOpen(true);
                      }}
                    >
                      {t('governance.createRole')}
                    </Button>
                  ) : null}
                  <Table rowKey="id" size="small" columns={roleColumns} dataSource={roles.data} />
                </>
              )
            },
            {
              key: 'grants',
              label: t('governance.grants'),
              children: (
                <>
                  {canManageGovernance ? (
                    <Button
                      icon={<PlusOutlined />}
                      style={{ marginBottom: 12 }}
                      onClick={() => {
                        grantForm.resetFields();
                        grantForm.setFieldsValue({
                          subjectType: 'User',
                          resourceType: 'Namespace',
                          resourceId: '*',
                          actions: [GrantAction.View]
                        });
                        setGrantOpen(true);
                      }}
                    >
                      {t('governance.createGrant')}
                    </Button>
                  ) : null}
                  <Table
                    rowKey="id"
                    size="small"
                    columns={grantColumns}
                    dataSource={grants.data}
                    loading={grants.isLoading}
                  />
                </>
              )
            }
          ]}
        />
      </Card>

      <Modal
        open={userOpen}
        title={t('governance.createUser')}
        onCancel={() => setUserOpen(false)}
        onOk={() => userForm.submit()}
        confirmLoading={createUserMutation.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form form={userForm} layout="vertical" onFinish={(values) => createUserMutation.mutate(values)}>
          <Form.Item name="username" label={t('governance.username')} rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          <Form.Item name="password" label={t('login.password')} rules={[{ required: true }]}>
            <Input.Password />
          </Form.Item>
          <Form.Item name="displayName" label={t('governance.displayName')}>
            <Input />
          </Form.Item>
          <Form.Item name="email" label={t('governance.email')}>
            <Input />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={roleTarget !== null}
        title={t('governance.assignRoles')}
        onCancel={() => setRoleTarget(null)}
        onOk={() => roleTarget && assignRolesMutation.mutate({ userId: roleTarget.id, roleIds })}
        confirmLoading={assignRolesMutation.isPending}
        okText={t('action.save')}
        cancelText={t('action.cancel')}
      >
        <Select
          mode="multiple"
          style={{ width: '100%' }}
          value={roleIds}
          onChange={setRoleIds}
          options={(roles.data ?? []).map((role) => ({ value: role.id, label: role.name }))}
        />
      </Modal>

      <Modal
        open={roleOpen}
        title={t('governance.createRole')}
        onCancel={() => setRoleOpen(false)}
        onOk={() => roleForm.submit()}
        confirmLoading={createRoleMutation.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form form={roleForm} layout="vertical" onFinish={(values) => createRoleMutation.mutate(values)}>
          <Form.Item name="name" label={t('governance.roleName')} rules={[{ required: true }]}>
            <Input />
          </Form.Item>
          <Form.Item name="description" label={t('governance.description')}>
            <Input />
          </Form.Item>
          <Form.Item name="permissions" label={t('governance.permissions')}>
            <Select mode="multiple" options={permissionOptions} />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={permissionTarget !== null}
        title={t('governance.grantPermissions')}
        onCancel={() => setPermissionTarget(null)}
        onOk={() =>
          permissionTarget &&
          grantPermissionsMutation.mutate({ roleId: permissionTarget.id, permissions: permissionCodes })
        }
        confirmLoading={grantPermissionsMutation.isPending}
        okText={t('action.save')}
        cancelText={t('action.cancel')}
      >
        <Select
          mode="multiple"
          style={{ width: '100%' }}
          value={permissionCodes}
          onChange={setPermissionCodes}
          options={permissionOptions}
        />
      </Modal>

      <Modal
        open={grantOpen}
        title={t('governance.createGrant')}
        onCancel={() => setGrantOpen(false)}
        onOk={() => grantForm.submit()}
        confirmLoading={createGrantMutation.isPending}
        okText={t('action.create')}
        cancelText={t('action.cancel')}
      >
        <Form
          form={grantForm}
          layout="vertical"
          onFinish={(values: { subjectType: GrantSubjectType; subjectId: string; resourceType: ResourceType; resourceId: string; actions: number[] }) =>
            createGrantMutation.mutate({
              subjectType: values.subjectType,
              subjectId: values.subjectId,
              resourceType: values.resourceType,
              resourceId: values.resourceId,
              actions: values.actions.reduce((total, value) => total | value, 0)
            })
          }
        >
          <Form.Item name="subjectType" label={t('governance.subjectType')} rules={[{ required: true }]}>
            <Select options={[{ value: 'User' }, { value: 'Role' }]} />
          </Form.Item>
          <Form.Item name="subjectId" label={t('governance.subject')} rules={[{ required: true }]}>
            <Select
              options={
                subjectType === 'Role'
                  ? (roles.data ?? []).map((role) => ({ value: role.id, label: role.name }))
                  : (users.data ?? []).map((user) => ({ value: user.id, label: user.username }))
              }
            />
          </Form.Item>
          <Form.Item name="resourceType" label={t('governance.resourceType')} rules={[{ required: true }]}>
            <Select options={resourceTypes.map((value) => ({ value, label: value }))} />
          </Form.Item>
          <Form.Item name="resourceId" label={t('governance.resourceId')} rules={[{ required: true }]}>
            <Input placeholder="*" />
          </Form.Item>
          <Form.Item name="actions" label={t('governance.actions')} rules={[{ required: true }]}>
            <Checkbox.Group options={actionFlags} />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
