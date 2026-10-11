import { apiFormRequest, apiRequest } from '../api/client';

export const viewCompanySettingsPermission = 'company.view_settings';
export const editCompanySettingsPermission = 'company.edit_settings';
export const uploadFilesPermission = 'files.upload';

export type Branding = {
  name: string;
  primaryColor: string;
  accentColor: string;
  logoFileId: string | null;
};

export type CompanyProfile = Branding & {
  id: string;
  timeZone: string;
  defaultDeadline: string;
  version: number;
  updatedAt: string;
};

export type CompanyProfileWrite = {
  name: string;
  primaryColor: string;
  accentColor: string;
  timeZone: string;
  defaultDeadline: string;
  logoFileId: string | null;
  version: number;
};

export const defaultBranding: Branding = {
  name: 'Lithograph',
  primaryColor: '#000032',
  accentColor: '#FF3700',
  logoFileId: null,
};

export type CompanyClient = {
  branding: () => Promise<Branding>;
  get: () => Promise<CompanyProfile>;
  save: (body: CompanyProfileWrite) => Promise<CompanyProfile>;
  upload: (file: File) => Promise<{ id: string }>;
};

export const companyClient: CompanyClient = {
  branding: () => apiRequest<Branding>('/api/company/branding', 'GET'),
  get: () => apiRequest<CompanyProfile>('/api/company/profile', 'GET'),
  save: (body) => apiRequest<CompanyProfile>('/api/company/profile', 'PUT', body),
  upload: (file) => {
    const form = new FormData();
    form.append('file', file);
    return apiFormRequest<{ id: string }>('/api/files', form);
  },
};

export function toBranding(profile: CompanyProfile): Branding {
  return {
    name: profile.name,
    primaryColor: profile.primaryColor,
    accentColor: profile.accentColor,
    logoFileId: profile.logoFileId,
  };
}
