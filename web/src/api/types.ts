// Mirrors the management API contracts of the SiNan host. Enum values are
// serialized as strings by the host, except GrantAction which is a flags enum
// and travels as a number.

export type ConfigProtocol = 'Apollo' | 'Nacos';
export type ConfigFormat = 'Properties' | 'Json' | 'Yaml' | 'Xml' | 'Text' | 'Toml';
export type ConfigItemType = 'String' | 'Number' | 'Boolean' | 'Json';
export type ReleaseOperation =
  | 'Publish'
  | 'Rollback'
  | 'GrayPublish'
  | 'GrayRuleUpdate'
  | 'GrayMerge'
  | 'Abandon';
export type NamespaceBranchStatus = 'Active' | 'Deleted';
export type GrantSubjectType = 'User' | 'Role';
export type ResourceType = 'Global' | 'Namespace' | 'Group' | 'App' | 'Service';
export type AuditResult = 'Success' | 'Failure' | 'Denied';

export const GrantAction = {
  None: 0,
  View: 1,
  Edit: 2,
  Publish: 4,
  Rollback: 8,
  Delete: 16,
  Manage: 32
} as const;

export interface LoginResponse {
  accessToken: string;
  tokenTtl: number;
  globalAdmin: boolean;
  username: string;
}

export interface CurrentUser {
  userId: string;
  username: string;
  globalAdmin: boolean;
  roles: string[];
  permissions: string[];
}

export interface PermissionDescriptor {
  code: string;
  description: string;
  domain: string;
  action: string;
}

export interface ModuleInfo {
  name: string;
  description: string;
  status: string;
}

export interface PlatformInfo {
  name: string;
  version: string;
  modules: ModuleInfo[];
}

export interface HealthCheckEntry {
  name: string;
  status: string;
  description: string | null;
}

export interface HealthSummary {
  status: string;
  checks: HealthCheckEntry[];
}

export interface OverviewResponse {
  sections: { configuration: boolean; registry: boolean };
  counts: {
    configScopes: number;
    configItems: number;
    services: number;
    instancesOnline: number;
    instancesOffline: number;
  };
  recentConfigChanges: RecentConfigChange[];
  recentServiceChanges: InstanceActivityEntry[];
  health: HealthSummary;
}

export interface RecentConfigChange {
  scopeId: string;
  protocol: ConfigProtocol;
  displayName: string;
  version: number;
  releaseName: string;
  branchName: string | null;
  publishedBy: string;
  publishedAt: string;
}

export interface InstanceActivityEntry {
  serviceKey: string;
  changeType: string;
  instanceId: string | null;
  occurredAt: string;
}

export interface ObservabilitySummary {
  node: {
    machineName: string;
    processId: number;
    environment: string;
    startedAt: string;
    uptimeSeconds: number;
  };
  runtime: {
    workingSetBytes: number;
    gcHeapBytes: number;
    gen0Collections: number;
    gen1Collections: number;
    gen2Collections: number;
    threadPoolThreads: number;
  };
  health: HealthSummary;
  nacos: {
    connections: number;
    activeStreams: number;
    configListeners: number;
    serviceSubscriptions: number;
    ephemeralInstances: number;
  };
  openObserve: {
    url: string | null;
    organization: string | null;
    otlpEndpoint: string | null;
  };
}

export interface ConfigScopeSummary {
  id: string;
  protocol: ConfigProtocol;
  appId: string | null;
  environment: string | null;
  cluster: string | null;
  namespaceName: string | null;
  namespaceId: string | null;
  group: string | null;
  dataId: string | null;
  format: ConfigFormat;
  notificationKey: string;
  latestVersion: number;
  createdAt: string;
}

export interface ConfigItemSummary {
  id: string;
  key: string;
  value: string;
  type: ConfigItemType;
  comment: string;
  lineNumber: number;
  updatedBy: string;
  updatedAt: string;
}

export interface ConfigReleaseSummary {
  id: string;
  scopeId: string;
  version: number;
  releaseKey: string;
  name: string;
  comment: string;
  configurationsJson: string | null;
  content: string | null;
  md5: string | null;
  isAbandoned: boolean;
  publishedBy: string;
  publishedAt: string;
}

export interface ConfigHistorySummary {
  id: string;
  releaseId: string;
  previousReleaseId: string | null;
  operation: ReleaseOperation;
  operationContext: string;
  operator: string;
  occurredAt: string;
}

export interface GrayReleaseRuleItem {
  clientAppId: string;
  clientIpList: string[];
  clientLabelList: string[];
}

export interface GrayRuleSummary {
  id: string;
  scopeId: string;
  branchName: string;
  branchStatus: NamespaceBranchStatus;
  rules: GrayReleaseRuleItem[];
  releaseId: string | null;
  updatedBy: string;
  updatedAt: string;
}

export interface ServiceSummary {
  id: string;
  namespaceId: string;
  groupName: string;
  serviceName: string;
  isEphemeral: boolean;
  protectionThreshold: number;
  serviceKey: string;
  createdAt: string;
}

export interface InstanceSummary {
  id: string;
  instanceId: string;
  ip: string;
  port: number;
  weight: number;
  healthy: boolean;
  enabled: boolean;
  ephemeral: boolean;
  clusterName: string;
  metadata: Record<string, string>;
}

export interface ServiceInfoView {
  namespaceId: string;
  groupName: string;
  serviceName: string;
  serviceKey: string;
  instances: InstanceSummary[];
  protectionTriggered: boolean;
}

export interface SubscriptionSnapshot {
  connectionId: string;
  userId: string | null;
  hasPushStream: boolean;
  configListeners: string[];
  serviceSubscriptions: string[];
  registeredInstances: number;
}

export interface SubscriptionOverview {
  connections: number;
  configListenerCount: number;
  serviceSubscriptionCount: number;
  items: SubscriptionSnapshot[];
}

export interface UserSummary {
  id: string;
  username: string;
  displayName: string;
  email: string;
  enabled: boolean;
  roles: string[];
}

export interface RoleSummary {
  id: string;
  name: string;
  description: string;
  isSystem: boolean;
  permissions: string[];
}

export interface GrantSummary {
  id: string;
  subjectType: GrantSubjectType;
  subjectId: string;
  resourceType: ResourceType;
  resourceId: string;
  actions: number;
  createdBy: string;
  createdAt: string;
}

export interface AuditEntry {
  id: string;
  occurredAt: string;
  actorId: string | null;
  actorName: string;
  operationType: string;
  resourceType: string;
  resourceId: string;
  beforeJson: string | null;
  afterJson: string | null;
  source: string;
  traceId: string | null;
  result: AuditResult;
  failureReason: string | null;
  requestMethod: string | null;
  requestPath: string | null;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
}
