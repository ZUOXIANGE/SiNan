import { apiClient } from './client';
import type { InstanceSummary, ServiceInfoView, ServiceSummary, SubscriptionOverview } from './types';

export async function fetchServices(namespaceId?: string): Promise<ServiceSummary[]> {
  const { data } = await apiClient.get<ServiceSummary[]>('/registry/services', {
    params: namespaceId ? { namespaceId } : undefined
  });
  return data;
}

export async function fetchService(id: string): Promise<ServiceSummary> {
  const { data } = await apiClient.get<ServiceSummary>(`/registry/services/${id}`);
  return data;
}

export async function createService(input: {
  namespaceId?: string;
  groupName?: string;
  serviceName: string;
  isEphemeral?: boolean;
}): Promise<ServiceSummary> {
  const { data } = await apiClient.post<ServiceSummary>('/registry/services', input);
  return data;
}

export async function deleteService(id: string): Promise<void> {
  await apiClient.delete(`/registry/services/${id}`);
}

export async function fetchInstances(serviceId: string): Promise<InstanceSummary[]> {
  const { data } = await apiClient.get<InstanceSummary[]>(`/registry/services/${serviceId}/instances`);
  return data;
}

export async function registerInstance(
  serviceId: string,
  input: {
    ip: string;
    port: number;
    weight?: number;
    enabled?: boolean;
    ephemeral?: boolean;
    clusterName?: string;
    metadata?: Record<string, string>;
  }
): Promise<InstanceSummary> {
  const { data } = await apiClient.post<InstanceSummary>(`/registry/services/${serviceId}/instances`, input);
  return data;
}

export async function deregisterInstance(
  serviceId: string,
  params: { ip: string; port: number; cluster?: string }
): Promise<void> {
  await apiClient.delete(`/registry/services/${serviceId}/instances`, { params });
}

export async function heartbeat(
  serviceId: string,
  params: { ip: string; port: number; cluster?: string }
): Promise<{ alive: boolean }> {
  const { data } = await apiClient.post<{ alive: boolean }>(
    `/registry/services/${serviceId}/instances/heartbeat`,
    undefined,
    { params }
  );
  return data;
}

export async function updateInstance(
  serviceId: string,
  input: {
    ip: string;
    port: number;
    clusterName?: string;
    weight: number;
    enabled: boolean;
    metadata?: Record<string, string>;
  }
): Promise<InstanceSummary> {
  const { data } = await apiClient.put<InstanceSummary>(`/registry/services/${serviceId}/instances`, input);
  return data;
}

export async function fetchDiscovery(
  serviceId: string,
  params: { healthyOnly?: boolean; clusters?: string }
): Promise<ServiceInfoView> {
  const { data } = await apiClient.get<ServiceInfoView>(`/registry/services/${serviceId}/discovery`, { params });
  return data;
}

/** Live connection-bound subscription snapshot of the queried node. */
export async function fetchSubscriptions(): Promise<SubscriptionOverview> {
  const { data } = await apiClient.get<SubscriptionOverview>('/registry/subscriptions');
  return data;
}
