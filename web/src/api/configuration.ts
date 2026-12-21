import { apiClient } from './client';
import type {
  ConfigFormat,
  ConfigItemSummary,
  ConfigItemType,
  ConfigReleaseSummary,
  ConfigScopeSummary,
  ConfigHistorySummary,
  GrayReleaseRuleItem,
  GrayRuleSummary
} from './types';

export async function fetchScopes(): Promise<ConfigScopeSummary[]> {
  const { data } = await apiClient.get<ConfigScopeSummary[]>('/config/scopes');
  return data;
}

export async function fetchScope(id: string): Promise<ConfigScopeSummary> {
  const { data } = await apiClient.get<ConfigScopeSummary>(`/config/scopes/${id}`);
  return data;
}

export async function deleteScope(id: string): Promise<void> {
  await apiClient.delete(`/config/scopes/${id}`);
}

export async function createApolloScope(input: {
  appId: string;
  environment: string;
  cluster?: string;
  namespace: string;
  format: ConfigFormat;
  isPublic?: boolean;
}): Promise<{ scopeId: string }> {
  const { data } = await apiClient.post<{ scopeId: string }>('/config/scopes/apollo', input);
  return data;
}

export async function createNacosScope(input: {
  namespaceId?: string;
  group?: string;
  dataId: string;
  format: ConfigFormat;
}): Promise<{ scopeId: string }> {
  const { data } = await apiClient.post<{ scopeId: string }>('/config/scopes/nacos', input);
  return data;
}

export async function fetchItems(scopeId: string): Promise<ConfigItemSummary[]> {
  const { data } = await apiClient.get<ConfigItemSummary[]>(`/config/scopes/${scopeId}/items`);
  return data;
}

export async function upsertItem(
  scopeId: string,
  key: string,
  input: { value: string; type: ConfigItemType; comment?: string }
): Promise<ConfigItemSummary> {
  const { data } = await apiClient.put<ConfigItemSummary>(
    `/config/scopes/${scopeId}/items/${encodeURIComponent(key)}`,
    input
  );
  return data;
}

export async function deleteItem(scopeId: string, key: string): Promise<void> {
  await apiClient.delete(`/config/scopes/${scopeId}/items/${encodeURIComponent(key)}`);
}

export async function setDraftContent(scopeId: string, content: string): Promise<void> {
  await apiClient.put(`/config/scopes/${scopeId}/content`, { content });
}

export async function publish(
  scopeId: string,
  input: { name?: string; comment?: string; branchName?: string }
): Promise<ConfigReleaseSummary> {
  const { data } = await apiClient.post<ConfigReleaseSummary>(`/config/scopes/${scopeId}/publish`, input);
  return data;
}

export async function rollback(
  scopeId: string,
  input: { targetVersion: number; comment?: string }
): Promise<ConfigReleaseSummary> {
  const { data } = await apiClient.post<ConfigReleaseSummary>(`/config/scopes/${scopeId}/rollback`, input);
  return data;
}

export async function fetchReleases(scopeId: string): Promise<ConfigReleaseSummary[]> {
  const { data } = await apiClient.get<ConfigReleaseSummary[]>(`/config/scopes/${scopeId}/releases`);
  return data;
}

export async function fetchLatestRelease(scopeId: string): Promise<ConfigReleaseSummary> {
  const { data } = await apiClient.get<ConfigReleaseSummary>(`/config/scopes/${scopeId}/releases/latest`);
  return data;
}

export async function fetchHistory(scopeId: string): Promise<ConfigHistorySummary[]> {
  const { data } = await apiClient.get<ConfigHistorySummary[]>(`/config/scopes/${scopeId}/history`);
  return data;
}

export async function fetchBranches(scopeId: string): Promise<GrayRuleSummary[]> {
  const { data } = await apiClient.get<GrayRuleSummary[]>(`/config/scopes/${scopeId}/branches`);
  return data;
}

export async function createBranch(
  scopeId: string,
  input: { branchName: string; rules: GrayReleaseRuleItem[] }
): Promise<{ branchId: string }> {
  const { data } = await apiClient.post<{ branchId: string }>(`/config/scopes/${scopeId}/branches`, input);
  return data;
}

export async function updateBranchRules(
  scopeId: string,
  branchName: string,
  rules: GrayReleaseRuleItem[]
): Promise<void> {
  await apiClient.put(`/config/scopes/${scopeId}/branches/${encodeURIComponent(branchName)}/rules`, { rules });
}

export async function abandonBranch(scopeId: string, branchName: string): Promise<void> {
  await apiClient.delete(`/config/scopes/${scopeId}/branches/${encodeURIComponent(branchName)}`);
}
