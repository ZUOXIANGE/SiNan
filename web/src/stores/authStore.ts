import { create } from 'zustand';
import { tokenStorage } from '../api/client';
import type { CurrentUser } from '../api/types';

export type AuthStatus = 'unknown' | 'authenticated' | 'anonymous';

interface AuthState {
  token: string | null;
  user: CurrentUser | null;
  status: AuthStatus;
  setSession: (token: string, user: CurrentUser) => void;
  setUser: (user: CurrentUser) => void;
  clear: () => void;
  hasPermission: (code: string) => boolean;
}

export const useAuthStore = create<AuthState>((set, get) => ({
  token: tokenStorage.get(),
  user: null,
  status: tokenStorage.get() ? 'unknown' : 'anonymous',
  setSession: (token, user) => {
    tokenStorage.set(token);
    set({ token, user, status: 'authenticated' });
  },
  setUser: (user) => set({ user, status: 'authenticated' }),
  clear: () => {
    tokenStorage.clear();
    set({ token: null, user: null, status: 'anonymous' });
  },
  hasPermission: (code) => {
    const user = get().user;
    return user !== null && (user.globalAdmin || user.permissions.includes(code));
  }
}));
