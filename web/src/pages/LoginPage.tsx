import { useState } from 'react';
import { App, Button, Card, Form, Input, Segmented, Typography } from 'antd';
import { useNavigate } from 'react-router-dom';
import { bootstrap, fetchCurrentUser, login } from '../api/auth';
import { describeError, tokenStorage } from '../api/client';
import { useI18n } from '../i18n';
import { useAuthStore } from '../stores/authStore';

type Mode = 'login' | 'bootstrap';

export function LoginPage() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { message } = App.useApp();
  const setSession = useAuthStore((state) => state.setSession);
  const [mode, setMode] = useState<Mode>('login');
  const [submitting, setSubmitting] = useState(false);
  const [form] = Form.useForm();

  const signIn = async (username: string, password: string) => {
    const response = await login(username, password);
    tokenStorage.set(response.accessToken);
    const user = await fetchCurrentUser();
    setSession(response.accessToken, user);
    navigate('/overview', { replace: true });
  };

  const onFinish = async (values: {
    username: string;
    password: string;
    displayName?: string;
    email?: string;
  }) => {
    setSubmitting(true);
    try {
      if (mode === 'bootstrap') {
        await bootstrap(values.username, values.password, values.displayName, values.email);
      }
      await signIn(values.username, values.password);
    } catch (error) {
      message.error(`${t('login.failed')}: ${describeError(error)}`);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div
      style={{
        minHeight: '100vh',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        padding: 16
      }}
    >
      <Card style={{ width: 380 }}>
        <Typography.Title level={4} style={{ marginTop: 0 }}>
          {t('app.name')}
        </Typography.Title>
        <Typography.Paragraph type="secondary">{t('app.tagline')}</Typography.Paragraph>

        <Segmented
          block
          value={mode}
          onChange={(value) => {
            setMode(value as Mode);
            form.resetFields();
          }}
          options={[
            { value: 'login', label: t('login.title') },
            { value: 'bootstrap', label: t('login.bootstrap') }
          ]}
          style={{ marginBottom: 16 }}
        />

        <Form form={form} layout="vertical" onFinish={onFinish} requiredMark={false}>
          <Form.Item
            name="username"
            label={t('login.username')}
            rules={[{ required: true, message: t('login.username') }]}
          >
            <Input autoComplete="username" />
          </Form.Item>

          <Form.Item
            name="password"
            label={t('login.password')}
            rules={[{ required: true, message: t('login.password') }]}
          >
            <Input.Password autoComplete="current-password" />
          </Form.Item>

          {mode === 'bootstrap' ? (
            <>
              <Typography.Paragraph type="secondary" style={{ marginTop: -4 }}>
                {t('login.bootstrapHint')}
              </Typography.Paragraph>
              <Form.Item name="displayName" label={t('governance.displayName')}>
                <Input />
              </Form.Item>
              <Form.Item name="email" label={t('governance.email')}>
                <Input />
              </Form.Item>
            </>
          ) : null}

          <Button type="primary" htmlType="submit" block loading={submitting}>
            {mode === 'bootstrap' ? t('login.bootstrap') : t('login.submit')}
          </Button>
        </Form>
      </Card>
    </div>
  );
}
