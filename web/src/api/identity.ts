import { apiClient } from './client';
import type { GrantSubjectType, GrantSummary, ResourceType, RoleSummary, UserSummary } from './types';

export async function fetchUsers(): Promise<UserSummary[]> {
  const { data } = await apiClient.get<UserSummary[]>('/users');
  return data;
}

export async function createUser(input: {
  username: string;
  password: string;
  displayName?: string;
  email?: string;
}): Promise<{ userId: string }> {
  const { data } = await apiClient.post<{ userId: string }>('/users', input);
  return data;
}

export async function setUserRoles(userId: string, roleIds: string[]): Promise<void> {
  await apiClient.put(`/users/${userId}/roles`, { roleIds });
}

export async function createAccessKey(
  userId: string,
  description: string
): Promise<{ id: string; key: string; secret: string; description: string }> {
  const { data } = await apiClient.post<{ id: string; key: string; secret: string; description: string }>(
    `/users/${userId}/access-keys`,
    { description }
  );
  return data;
}

export async function fetchRoles(): Promise<RoleSummary[]> {
  const { data } = await apiClient.get<RoleSummary[]>('/roles');
  return data;
}

export async function createRole(input: {
  name: string;
  description: string;
  permissions: string[];
}): Promise<{ roleId: string }> {
  const { data } = await apiClient.post<{ roleId: string }>('/roles', input);
  return data;
}

export async function grantRolePermissions(roleId: string, permissions: string[]): Promise<void> {
  await apiClient.post(`/roles/${roleId}/permissions`, { permissions });
}

export async function fetchGrants(): Promise<GrantSummary[]> {
  const { data } = await apiClient.get<GrantSummary[]>('/grants');
  return data;
}

export async function createGrant(input: {
  subjectType: GrantSubjectType;
  subjectId: string;
  resourceType: ResourceType;
  resourceId: string;
  actions: number;
}): Promise<{ grantId: string }> {
  const { data } = await apiClient.post<{ grantId: string }>('/grants', input);
  return data;
}

export async function revokeGrant(id: string): Promise<void> {
  await apiClient.delete(`/grants/${id}`);
}
