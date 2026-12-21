import { apiClient } from './client';
import type { CurrentUser, LoginResponse } from './types';

export async function login(username: string, password: string): Promise<LoginResponse> {
  const { data } = await apiClient.post<LoginResponse>('/auth/login', { username, password });
  return data;
}

export async function fetchCurrentUser(): Promise<CurrentUser> {
  const { data } = await apiClient.get<CurrentUser>('/auth/me');
  return data;
}

export async function bootstrap(
  username: string,
  password: string,
  displayName?: string,
  email?: string
): Promise<{ userId: string }> {
  const { data } = await apiClient.post<{ userId: string }>('/auth/bootstrap', {
    username,
    password,
    displayName,
    email
  });
  return data;
}
