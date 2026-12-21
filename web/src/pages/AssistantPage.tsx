import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Input, Space, Table, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ReloadOutlined, SendOutlined } from '@ant-design/icons';
import { askAssistant, fetchAnalysis } from '../api/assistant';
import type { AnalysisFinding } from '../api/assistant';
import { describeError } from '../api/client';
import { PageHeader } from '../components/PageHeader';
import { ErrorState, LoadingState } from '../components/StateViews';
import { useI18n } from '../i18n';
import type { TranslationKey } from '../i18n';

const severityColor: Record<string, string> = {
  Critical: 'red',
  Warning: 'orange',
  Info: 'blue'
};

export function AssistantPage() {
  const { t } = useI18n();
  const [question, setQuestion] = useState('');

  const analysis = useQuery({ queryKey: ['assistant-analysis'], queryFn: fetchAnalysis });

  const ask = useMutation({
    mutationFn: askAssistant,
    onError: (error) => describeError(error)
  });

  const columns: ColumnsType<AnalysisFinding> = [
    {
      title: t('assistant.severity'),
      dataIndex: 'severity',
      key: 'severity',
      width: 110,
      render: (value: string) => <Tag color={severityColor[value] ?? 'default'}>{value}</Tag>
    },
    { title: t('assistant.code'), dataIndex: 'code', key: 'code', width: 220 },
    { title: t('assistant.finding'), dataIndex: 'title', key: 'title', width: 260 },
    { title: t('governance.description'), dataIndex: 'detail', key: 'detail' }
  ];

  if (analysis.isLoading) {
    return <LoadingState />;
  }

  if (analysis.error || !analysis.data) {
    return <ErrorState message={describeError(analysis.error)} />;
  }

  const reports = [
    { key: 'configuration', labelKey: 'assistant.report.configuration' as TranslationKey, report: analysis.data.configuration },
    { key: 'services', labelKey: 'assistant.report.services' as TranslationKey, report: analysis.data.services },
    { key: 'risks', labelKey: 'assistant.report.risks' as TranslationKey, report: analysis.data.risks }
  ];

  return (
    <>
      <PageHeader
        title={t('nav.assistant')}
        extra={
          <Button
            icon={<ReloadOutlined />}
            loading={analysis.isFetching}
            onClick={() => analysis.refetch()}
          >
            {t('action.refresh')}
          </Button>
        }
      />

      <Card size="small" className="page-card">
        <Space.Compact style={{ width: '100%' }}>
          <Input
            value={question}
            onChange={(event) => setQuestion(event.target.value)}
            placeholder={t('assistant.question')}
            onPressEnter={() => question.trim() && ask.mutate(question)}
          />
          <Button
            type="primary"
            icon={<SendOutlined />}
            loading={ask.isPending}
            disabled={!question.trim()}
            onClick={() => ask.mutate(question)}
          >
            {t('assistant.ask')}
          </Button>
        </Space.Compact>

        {ask.data ? (
          <div style={{ marginTop: 12 }}>
            {ask.data.answer ? (
              <Typography.Paragraph>{ask.data.answer}</Typography.Paragraph>
            ) : (
              <Alert type="info" showIcon message={ask.data.note ?? t('assistant.noModel')} />
            )}
          </div>
        ) : null}
      </Card>

      {reports.map(({ key, labelKey, report }) => (
        <Card
          key={key}
          size="small"
          title={
            <Space>
              <span>{t(labelKey)}</span>
              <Tag color="red">{report.criticalCount}</Tag>
              <Tag color="orange">{report.warningCount}</Tag>
            </Space>
          }
          style={{ marginBottom: 16 }}
        >
          <Table
            rowKey={(row) => `${row.code}-${row.resourceId ?? ''}-${row.detail}`}
            size="small"
            columns={columns}
            dataSource={report.findings}
            pagination={false}
          />
        </Card>
      ))}
    </>
  );
}
