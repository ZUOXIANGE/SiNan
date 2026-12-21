import { apiClient } from './client';
import type { AuditEntry } from './types';

export interface AuditFilters {
  operationType?: string;
  resourceType?: string;
  resourceId?: string;
  actorId?: string;
  from?: string;
  to?: string;
  skip?: number;
  take?: number;
}

export async function fetchAudit(filters: AuditFilters): Promise<AuditEntry[]> {
  const params: Record<string, string | number> = {};

  if (filters.operationType) params.operationType = filters.operationType;
  if (filters.resourceType) params.resourceType = filters.resourceType;
  if (filters.resourceId) params.resourceId = filters.resourceId;
  if (filters.actorId) params.actorId = filters.actorId;
  if (filters.from) params.from = filters.from;
  if (filters.to) params.to = filters.to;
  params.skip = filters.skip ?? 0;
  params.take = filters.take ?? 100;

  const { data } = await apiClient.get<AuditEntry[]>('/audit', { params });
  return data;
}
