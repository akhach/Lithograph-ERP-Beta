import { apiRequest } from '../api/client';

export const viewEmployeesPermission = 'people.view_employees';
export const createEmployeesPermission = 'people.create_employees';
export const editEmployeesPermission = 'people.edit_employees';
export const deactivateEmployeesPermission = 'people.deactivate_employees';
export const linkLoginPermission = 'people.link_login';

export type Employee = {
  id: string;
  fullName: string;
  initials: string;
  avatarColor: string;
  isActive: boolean;
  userId: string | null;
  username: string | null;
  userIsActive: boolean | null;
};

export type LoginAccountChoice = {
  id: string;
  username: string;
  isActive: boolean;
  linked: boolean;
};

export type EmployeeWrite = {
  fullName: string;
  initials: string;
  avatarColor: string;
  isActive: boolean;
  userId: string | null;
};

export type EmployeeQuery = {
  search: string;
  status: 'active' | 'inactive' | 'all';
};

export type EmployeesClient = {
  list: (query: EmployeeQuery) => Promise<Employee[]>;
  create: (body: EmployeeWrite) => Promise<Employee>;
  update: (id: string, body: EmployeeWrite) => Promise<Employee>;
  listLoginAccounts: () => Promise<LoginAccountChoice[]>;
};

function queryString({ search, status }: EmployeeQuery): string {
  const params = new URLSearchParams();
  if (search.trim().length > 0) {
    params.set('search', search.trim());
  }
  params.set('status', status);
  return `/api/people/employees?${params.toString()}`;
}

export const employeesClient: EmployeesClient = {
  list: (query) => apiRequest<Employee[]>(queryString(query), 'GET'),
  create: (body) => apiRequest<Employee>('/api/people/employees', 'POST', body),
  update: (id, body) => apiRequest<Employee>(`/api/people/employees/${id}`, 'PUT', body),
  listLoginAccounts: () => apiRequest<LoginAccountChoice[]>('/api/people/employees/login-accounts', 'GET'),
};
