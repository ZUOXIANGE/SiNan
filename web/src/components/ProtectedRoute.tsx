import { useEffect, type ReactNode } from 'react';
import { Navigate } from 'react-router-dom';
import { fetchCurrentUser } from '../api/auth';
import { useAuthStore } from '../stores/authStore';
import { LoadingState } from './StateViews';

/// Restores the session from a stored token before the shell renders, and sends
/// anonymous visitors to the sign in page.
export function ProtectedRoute({ children }: { children: ReactNode }) {
  const status = useAuthStore((state) => state.status);
  const token = useAuthStore((state) => state.token);
  const setUser = useAuthStore((state) => state.setUser);
  const clear = useAuthStore((state) => state.clear);

  useEffect(() => {
    if (status !== 'unknown' || !token) {
      return;
    }

    let cancelled = false;

    fetchCurrentUser()
      .then((user) => {
        if (!cancelled) {
          setUser(user);
        }
      })
      .catch(() => {
        if (!cancelled) {
          clear();
        }
      });

    return () => {
      cancelled = true;
    };
  }, [status, token, setUser, clear]);

  if (status === 'unknown') {
    return <LoadingState />;
  }

  if (status === 'anonymous') {
    return <Navigate to="/login" replace />;
  }

  return <>{children}</>;
}
