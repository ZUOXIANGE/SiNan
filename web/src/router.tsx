import { Suspense, lazy, type ReactNode } from 'react';
import { Navigate, createBrowserRouter } from 'react-router-dom';
import { AppLayout } from './components/AppLayout';
import { ProtectedRoute } from './components/ProtectedRoute';
import { RequirePermission } from './components/RequirePermission';
import { LoadingState } from './components/StateViews';
import { LoginPage } from './pages/LoginPage';

// Every page is loaded on demand so that the shell stays small.
const OverviewPage = lazy(() =>
  import('./pages/OverviewPage').then((module) => ({ default: module.OverviewPage }))
);
const ConfigurationPage = lazy(() =>
  import('./pages/configuration/ConfigurationPage').then((module) => ({ default: module.ConfigurationPage }))
);
const ScopeDetailPage = lazy(() =>
  import('./pages/configuration/ScopeDetailPage').then((module) => ({ default: module.ScopeDetailPage }))
);
const DiscoveryPage = lazy(() =>
  import('./pages/discovery/DiscoveryPage').then((module) => ({ default: module.DiscoveryPage }))
);
const ServiceDetailPage = lazy(() =>
  import('./pages/discovery/ServiceDetailPage').then((module) => ({ default: module.ServiceDetailPage }))
);
const GovernancePage = lazy(() =>
  import('./pages/governance/GovernancePage').then((module) => ({ default: module.GovernancePage }))
);
const AuditPage = lazy(() =>
  import('./pages/AuditPage').then((module) => ({ default: module.AuditPage }))
);
const ObservabilityPage = lazy(() =>
  import('./pages/ObservabilityPage').then((module) => ({ default: module.ObservabilityPage }))
);
const SettingsPage = lazy(() =>
  import('./pages/SettingsPage').then((module) => ({ default: module.SettingsPage }))
);
const AssistantPage = lazy(() =>
  import('./pages/AssistantPage').then((module) => ({ default: module.AssistantPage }))
);

function page(node: ReactNode) {
  return <Suspense fallback={<LoadingState />}>{node}</Suspense>;
}

export const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  {
    path: '/',
    element: (
      <ProtectedRoute>
        <AppLayout />
      </ProtectedRoute>
    ),
    children: [
      { index: true, element: <Navigate to="/overview" replace /> },
      { path: 'overview', element: page(<OverviewPage />) },
      {
        path: 'configuration',
        element: page(
          <RequirePermission codes={['config:view']}>
            <ConfigurationPage />
          </RequirePermission>
        )
      },
      {
        path: 'configuration/:scopeId',
        element: page(
          <RequirePermission codes={['config:view']}>
            <ScopeDetailPage />
          </RequirePermission>
        )
      },
      {
        path: 'discovery',
        element: page(
          <RequirePermission codes={['registry:view']}>
            <DiscoveryPage />
          </RequirePermission>
        )
      },
      {
        path: 'discovery/:serviceId',
        element: page(
          <RequirePermission codes={['registry:view']}>
            <ServiceDetailPage />
          </RequirePermission>
        )
      },
      {
        path: 'governance',
        element: page(
          <RequirePermission codes={['identity:view', 'governance:view']}>
            <GovernancePage />
          </RequirePermission>
        )
      },
      {
        path: 'audit',
        element: page(
          <RequirePermission codes={['audit:view']}>
            <AuditPage />
          </RequirePermission>
        )
      },
      { path: 'observability', element: page(<ObservabilityPage />) },
      {
        path: 'assistant',
        element: page(
          <RequirePermission codes={['config:view', 'registry:view']}>
            <AssistantPage />
          </RequirePermission>
        )
      },
      { path: 'settings', element: page(<SettingsPage />) }
    ]
  },
  { path: '*', element: <Navigate to="/overview" replace /> }
]);
