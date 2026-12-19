import { useMemo } from 'react';
import { Route, Routes } from 'react-router';
import CssBaseline from '@mui/material/CssBaseline';
import { ThemeProvider } from '@mui/material/styles';
import type { CurrentUser } from './api/client';
import { UsersPermissionsPage } from './access/UsersPermissionsPage';
import { CompanyPage } from './company/CompanyPage';
import { defaultBranding, type Branding } from './company/companyClient';
import { PartnerHistoryPage } from './partners/PartnerHistoryPage';
import { PartnersPage } from './partners/PartnersPage';
import { EmployeesPage } from './people/EmployeesPage';
import { ParametersPage } from './catalog/ParametersPage';
import { CalculatorDesignerPage } from './calculation/CalculatorDesignerPage';
import { PurchasingPage } from './catalog/MaterialsPage';
import { SettingsFrame } from './settings/SettingsFrame';
import { canOpen } from './settings/openingAccess';
import { BusinessInitialization } from './settings/BusinessInitialization';
import { SystemStatusPage } from './settings/SystemStatusPage';
import { ComponentGalleryPage } from './gallery/ComponentGalleryPage';
import { CashBankPage } from './finance/CashBankPage';
import { SalaryWorkspace } from './finance/SalaryWorkspace';
import { PlaceholderPage } from './pages/PlaceholderPage';
import { PilotReportsPage } from './reports/PilotReportsPage';
import { PilotDesignerPage } from './reports/PilotDesignerPage';
import { NewOrderPage } from './work/NewOrderPage';
import { NewProjectPage } from './work/NewProjectPage';
import { OrderDetailsPage } from './work/OrderDetailsPage';
import { OrderTypesPage } from './work/OrderTypesPage';
import { OrdersPage } from './work/OrdersPage';
import { ProjectDetailsPage } from './work/ProjectDetailsPage';
import { ProjectsPage } from './work/ProjectsPage';
import { AppShell } from './shell/AppShell';
import { createAppTheme } from '../theme/theme';

type AppRoutesProps = {
  user: CurrentUser;
  branding?: Branding;
  onLogout: () => Promise<void>;
  onChangePassword: (currentPassword: string, newPassword: string) => Promise<void>;
  onAccessChanged?: () => Promise<void>;
  onBrandingChange?: (branding: Branding) => void;
};

export function AppRoutes({
  user,
  branding = defaultBranding,
  onLogout,
  onChangePassword,
  onAccessChanged,
  onBrandingChange,
}: AppRoutesProps) {
  const shellTheme = useMemo(
    () => createAppTheme(branding.primaryColor, branding.accentColor),
    [branding.primaryColor, branding.accentColor],
  );
  return (
    <ThemeProvider theme={shellTheme}>
      <CssBaseline />
      <Routes>
      <Route element={<AppShell user={user} branding={branding} onLogout={onLogout} onChangePassword={onChangePassword} />}>
        <Route index element={<OrdersPage user={user} />} />
        <Route path="orders/new" element={<NewOrderPage user={user} />} />
        <Route path="orders/:orderId" element={<OrderDetailsPage user={user} />} />
        <Route path="projects/new" element={<NewProjectPage user={user} />} />
        <Route path="projects/:projectId" element={<ProjectDetailsPage user={user} />} />
        <Route path="projects" element={<ProjectsPage user={user} />} />
        <Route path="partners/companies/:companyId" element={<PartnerHistoryPage user={user} subject="company" />} />
        <Route path="partners/contacts/:contactId" element={<PartnerHistoryPage user={user} subject="contact" />} />
        <Route path="partners" element={<PartnersPage user={user} />} />
        <Route path="purchasing" element={<PurchasingPage user={user} />} />
        <Route path="cash" element={<CashBankPage user={user} />} />
        <Route path="salaries" element={<SalaryWorkspace user={user} />} />
        <Route path="reports" element={import.meta.env.DEV && import.meta.env.VITE_R2_SYNTHETIC_TESTING === 'true'
          ? <PilotReportsPage /> : <PlaceholderPage title="Reports" />} />
        {import.meta.env.DEV && import.meta.env.VITE_R2_SYNTHETIC_TESTING === 'true'
          ? <Route path="reports/pilot-designer" element={<PilotDesignerPage />} /> : null}
        <Route path="settings" element={<SettingsFrame showStatus={user.officeView === 'director'} showOpening={canOpen(user)} />}>
          {canOpen(user) && <Route path="business-initialization"
            element={<BusinessInitialization key={JSON.stringify([user.id, user.permissions])} permissions={user.permissions} />} />}
          {user.officeView === 'director' && <Route path="system-status" element={<SystemStatusPage key={user.id} />} />}
          <Route index element={<UsersPermissionsPage user={user} onAccessChanged={onAccessChanged} />} />
          <Route path="employees" element={<EmployeesPage user={user} onAccessChanged={onAccessChanged} />} />
          <Route path="company" element={<CompanyPage user={user} onSaved={onBrandingChange} />} />
          <Route path="order-types" element={<OrderTypesPage user={user} />} />
          <Route path="parameters" element={<ParametersPage user={user} />} />
          <Route path="calculator" element={<CalculatorDesignerPage user={user} />} />
        </Route>
        {import.meta.env.DEV ? <Route path="dev/components" element={<ComponentGalleryPage />} /> : null}
        <Route path="*" element={<PlaceholderPage title="Not found" message="This address is not part of the application." />} />
      </Route>
      </Routes>
    </ThemeProvider>
  );
}
