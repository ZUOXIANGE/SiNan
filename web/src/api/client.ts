import axios, { AxiosError } from 'axios';
import type { ProblemDetails } from './types';

const tokenKey = 'sinan.portal.token';

export const tokenStorage = {
  get(): string | null {
    return window.localStorage.getItem(tokenKey);
  },
  set(token: string): void {
    window.localStorage.setItem(tokenKey, token);
  },
  clear(): void {
    window.localStorage.removeItem(tokenKey);
  }
};

export const apiClient = axios.create({
  baseURL: '/api/v1',
  timeout: 20000
});

apiClient.interceptors.request.use((config) => {
  const token = tokenStorage.get();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

apiClient.interceptors.response.use(
  (response) => response,
  (error: AxiosError<ProblemDetails>) => {
    // A rejected token must not leave the portal in a half authenticated state.
    if (error.response?.status === 401 && tokenStorage.get()) {
      tokenStorage.clear();
      if (window.location.pathname !== '/login') {
        window.location.assign('/login');
      }
    }
    return Promise.reject(error);
  }
);

/** Turns an API failure into a message that is safe to show to an operator. */
export function describeError(error: unknown): string {
  if (axios.isAxiosError<ProblemDetails>(error)) {
    const problem = error.response?.data;
    if (problem?.detail) {
      return problem.title ? `${problem.title}: ${problem.detail}` : problem.detail;
    }
    if (error.response?.status) {
      return `HTTP ${error.response.status}`;
    }
    return error.message;
  }

  return error instanceof Error ? error.message : 'Unknown error';
}
