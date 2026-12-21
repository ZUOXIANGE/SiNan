import { apiClient } from './client';
import type { ObservabilitySummary, OverviewResponse, PermissionDescriptor, PlatformInfo } from './types';

export async function fetchOverview(): Promise<OverviewResponse> {
  const { data } = await apiClient.get<OverviewResponse>('/overview');
  return data;
}

export async function fetchObservability(): Promise<ObservabilitySummary> {
  const { data } = await apiClient.get<ObservabilitySummary>('/observability/summary');
  return data;
}

export async function fetchPermissionCatalog(): Promise<PermissionDescriptor[]> {
  const { data } = await apiClient.get<PermissionDescriptor[]>('/permissions');
  return data;
}

export async function fetchPlatformInfo(): Promise<PlatformInfo> {
  const { data } = await apiClient.get<PlatformInfo>('/platform/info');
  return data;
}
