import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { AuthProvider } from './context/AuthContext';
import { SiteProvider } from './context/SiteContext';
import { ToastProvider } from './context/ToastContext';
import Layout from './components/Layout';
import { RequireAuth, RequirePermission } from './components/Guards';
import { ForgotPasswordPage, LoginPage, RegisterPage, ResetPasswordPage, SetupPage } from './pages/AuthPages';
import DashboardPage from './pages/DashboardPage';
import MyTasksPage from './pages/MyTasksPage';
import TasksPage from './pages/TasksPage';
import TaskFormPage from './pages/TaskFormPage';
import TaskDetailPage from './pages/TaskDetailPage';
import UsersPage from './pages/UsersPage';
import UserImportPage from './pages/UserImportPage';
import TeamsPage, { TeamDetailPage } from './pages/TeamsPage';
import RolesPage from './pages/RolesPage';
import { EmailSettingsPage, SiteSettingsPage } from './pages/SettingsPages';
import { AuditLogsPage, NotFoundPage, NotificationsPage, ProfilePage } from './pages/MiscPages';

export default function App() {
  return (
    <BrowserRouter future={{ v7_startTransition: true, v7_relativeSplatPath: true }}>
      <ToastProvider>
        <SiteProvider>
          <AuthProvider>
            <Routes>
              <Route path="/setup" element={<SetupPage />} />
              <Route path="/login" element={<LoginPage />} />
              <Route path="/register" element={<RegisterPage />} />
              <Route path="/forgot-password" element={<ForgotPasswordPage />} />
              <Route path="/reset-password" element={<ResetPasswordPage />} />
              <Route element={<RequireAuth><Layout /></RequireAuth>}>
                <Route index element={<DashboardPage />} />
                <Route path="my-tasks" element={<MyTasksPage />} />
                <Route path="tasks" element={<TasksPage />} />
                <Route path="tasks/new" element={<RequirePermission module="Tasks" action="Add"><TaskFormPage /></RequirePermission>} />
                <Route path="tasks/:id" element={<TaskDetailPage />} />
                <Route path="tasks/:id/edit" element={<TaskFormPage />} />
                <Route path="teams" element={<TeamsPage />} />
                <Route path="teams/:id" element={<TeamDetailPage />} />
                <Route path="users" element={<RequirePermission module="Users"><UsersPage /></RequirePermission>} />
                <Route path="users/import" element={<RequirePermission module="Users" action="Add"><UserImportPage /></RequirePermission>} />
                <Route path="roles" element={<RequirePermission module="Roles"><RolesPage /></RequirePermission>} />
                <Route path="settings/email" element={<RequirePermission module="EmailSettings"><EmailSettingsPage /></RequirePermission>} />
                <Route path="settings/site" element={<RequirePermission module="SiteSettings"><SiteSettingsPage /></RequirePermission>} />
                <Route path="audit-logs" element={<RequirePermission module="AuditLogs"><AuditLogsPage /></RequirePermission>} />
                <Route path="notifications" element={<NotificationsPage />} />
                <Route path="profile" element={<ProfilePage />} />
                <Route path="home" element={<Navigate to="/" replace />} />
                <Route path="*" element={<NotFoundPage />} />
              </Route>
            </Routes>
          </AuthProvider>
        </SiteProvider>
      </ToastProvider>
    </BrowserRouter>
  );
}
