import { Card, Statistic } from 'antd';
import type { ReactNode } from 'react';

interface StatCardProps {
  title: string;
  value: number | string;
  suffix?: ReactNode;
  icon?: ReactNode;
}

export function StatCard({ title, value, suffix, icon }: StatCardProps) {
  return (
    <Card size="small" style={{ height: '100%' }}>
      <Statistic title={title} value={value} suffix={suffix} prefix={icon} />
    </Card>
  );
}
