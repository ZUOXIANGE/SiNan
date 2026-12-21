import { useMemo, useState } from 'react';
import {
  AppstoreOutlined,
  AuditOutlined,
  BulbOutlined,
  ClusterOutlined,
  DashboardOutlined,
  GlobalOutlined,
  LineChartOutlined,
  LogoutOutlined,
  MenuFoldOutlined,
  MenuUnfoldOutlined,
  RobotOutlined,
  SafetyOutlined,
  SettingOutlined,
  UserOutlined
} from '@ant-design/icons';
import { Avatar, Button, Dropdown, Layout, Menu, Select, Space, Tooltip, Typography } from 'antd';
import type { MenuProps } from 'antd';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useI18n } from '../i18n';
import type { TranslationKey } from '../i18n';
import { useAuthStore } from '../stores/authStore';
import { useUiStore } from '../stores/uiStore';

const { Header, Sider, Content } = Layout;

interface NavItem {
  key: string;
  labelKey: TranslationKey;
  icon: React.ReactNode;
  anyOf?: string[];
}

const navItems: NavItem[] = [
  { key: '/overview', labelKey: 'nav.overview', icon: <DashboardOutlined /> },
  { key: '/configuration', labelKey: 'nav.configuration', icon: <AppstoreOutlined />, anyOf: ['config:view'] },
  { key: '/discovery', labelKey: 'nav.discovery', icon: <ClusterOutlined />, anyOf: ['registry:view'] },
  {
    key: '/governance',
    labelKey: 'nav.governance',
    icon: <SafetyOutlined />,
    anyOf: ['identity:view', 'governance:view']
  },
  { key: '/audit', labelKey: 'nav.audit', icon: <AuditOutlined />, anyOf: ['audit:view'] },
  { key: '/observability', labelKey: 'nav.observability', icon: <LineChartOutlined /> },
  {
    key: '/assistant',
    labelKey: 'nav.assistant',
    icon: <RobotOutlined />,
    anyOf: ['config:view', 'registry:view']
  },
  { key: '/settings', labelKey: 'nav.settings', icon: <SettingOutlined /> }
];

export function AppLayout() {
  const { t, locale } = useI18n();
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);

  const user = useAuthStore((state) => state.user);
  const hasPermission = useAuthStore((state) => state.hasPermission);
  const clear = useAuthStore((state) => state.clear);
  const theme = useUiStore((state) => state.theme);
  const setTheme = useUiStore((state) => state.setTheme);
  const setLocale = useUiStore((state) => state.setLocale);

  const items = useMemo<MenuProps['items']>(
    () =>
      navItems
        .filter((item) => !item.anyOf || item.anyOf.some((code) => hasPermission(code)))
        .map((item) => ({ key: item.key, icon: item.icon, label: t(item.labelKey) })),
    [hasPermission, t]
  );

  const selectedKey =
    navItems.find((item) => location.pathname.startsWith(item.key))?.key ?? '/overview';

  const userMenu: MenuProps['items'] = [
    {
      key: 'settings',
      icon: <SettingOutlined />,
      label: t('nav.settings'),
      onClick: () => navigate('/settings')
    },
    {
      key: 'logout',
      icon: <LogoutOutlined />,
      label: t('nav.logout'),
      onClick: () => {
        clear();
        navigate('/login', { replace: true });
      }
    }
  ];

  return (
    <Layout style={{ minHeight: '100vh' }}>
      <Sider
        theme={theme === 'dark' ? 'dark' : 'light'}
        collapsible
        collapsed={collapsed}
        onCollapse={setCollapsed}
        trigger={null}
        breakpoint="lg"
        collapsedWidth={0}
        width={220}
      >
        <div style={{ padding: '16px 20px' }}>
          <Typography.Text strong style={{ fontSize: 16 }}>
            {t('app.name')}
          </Typography.Text>
        </div>
        <Menu
          mode="inline"
          theme={theme === 'dark' ? 'dark' : 'light'}
          selectedKeys={[selectedKey]}
          items={items}
          onClick={({ key }) => navigate(key)}
        />
      </Sider>

      <Layout>
        <Header
          style={{
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
            paddingInline: 16,
            background: 'transparent'
          }}
        >
          <Space>
            <Button
              type="text"
              icon={collapsed ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />}
              onClick={() => setCollapsed((value) => !value)}
              aria-label="toggle navigation"
            />
            <Typography.Text type="secondary">{t('app.tagline')}</Typography.Text>
          </Space>

          <Space size="small">
            <Select
              size="small"
              value={locale}
              style={{ width: 110 }}
              suffixIcon={<GlobalOutlined />}
              onChange={(value: 'zh' | 'en') => setLocale(value)}
              options={[
                { value: 'zh', label: '中文' },
                { value: 'en', label: 'English' }
              ]}
            />
            <Tooltip title={theme === 'dark' ? t('settings.themeLight') : t('settings.themeDark')}>
              <Button
                type="text"
                icon={<BulbOutlined />}
                onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
                aria-label="toggle theme"
              />
            </Tooltip>
            <Dropdown menu={{ items: userMenu }} placement="bottomRight">
              <Button type="text">
                <Space>
                  <Avatar size="small" icon={<UserOutlined />} />
                  <span>{user?.username}</span>
                </Space>
              </Button>
            </Dropdown>
          </Space>
        </Header>

        <Content style={{ padding: 16 }}>
          <Outlet />
        </Content>
      </Layout>
    </Layout>
  );
}
