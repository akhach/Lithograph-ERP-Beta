import { apiRequest } from '../api/client';

export const administerUsersPermission = 'access.administer_users';
export const administerRolesPermission = 'access.administer_roles';

export type AccessUserSummary = {
  id: string;
  username: string;
  isActive: boolean;
  roles: string[];
};

export type AccessUserRole = {
  id: string;
  name: string;
  isSystem: boolean;
};

export type AccessUserDetail = {
  id: string;
  username: string;
  isActive: boolean;
  roles: AccessUserRole[];
  effectivePermissions: string[];
};

export type AccessRoleSummary = {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  userCount: number;
};

export type AccessRoleDetail = AccessRoleSummary & {
  permissionIds: string[];
};

export type AccessPermission = {
  id: string;
  code: string;
  name: string;
  module: string;
  sensitivityClass: string | null;
  enforced: boolean;
  description: string | null;
};

export type AccessChange = {
  id: string;
  occurredAt: string;
  actorUsername: string | null;
  subjectType: string;
  subjectId: string;
  subjectName: string | null;
  action: string;
  summary: string;
};

export type UserWriteBody = {
  username: string;
  password?: string;
  isActive: boolean;
  roleIds: string[];
};

export type RoleWriteBody = {
  name: string;
  description: string | null;
  permissionIds: string[];
};

export type AccessClient = {
  listUsers: () => Promise<AccessUserSummary[]>;
  getUser: (id: string) => Promise<AccessUserDetail>;
  createUser: (body: UserWriteBody) => Promise<AccessUserDetail>;
  updateUser: (id: string, body: UserWriteBody) => Promise<AccessUserDetail>;
  resetPassword: (id: string, password: string) => Promise<void>;
  listRoles: () => Promise<AccessRoleSummary[]>;
  getRole: (id: string) => Promise<AccessRoleDetail>;
  createRole: (body: RoleWriteBody) => Promise<AccessRoleDetail>;
  updateRole: (id: string, body: RoleWriteBody) => Promise<AccessRoleDetail>;
  deleteRole: (id: string) => Promise<void>;
  listPermissions: () => Promise<AccessPermission[]>;
  listChanges: () => Promise<AccessChange[]>;
};

export const accessClient: AccessClient = {
  listUsers: () => apiRequest('/api/access/users', 'GET'),
  getUser: (id) => apiRequest(`/api/access/users/${id}`, 'GET'),
  createUser: (body) => apiRequest('/api/access/users', 'POST', body),
  updateUser: (id, body) => apiRequest(`/api/access/users/${id}`, 'PUT', body),
  resetPassword: (id, password) => apiRequest(`/api/access/users/${id}/password`, 'POST', { password }),
  listRoles: () => apiRequest('/api/access/roles', 'GET'),
  getRole: (id) => apiRequest(`/api/access/roles/${id}`, 'GET'),
  createRole: (body) => apiRequest('/api/access/roles', 'POST', body),
  updateRole: (id, body) => apiRequest(`/api/access/roles/${id}`, 'PUT', body),
  deleteRole: (id) => apiRequest(`/api/access/roles/${id}`, 'DELETE'),
  listPermissions: () => apiRequest('/api/access/permissions', 'GET'),
  listChanges: () => apiRequest('/api/access/changes', 'GET'),
};
