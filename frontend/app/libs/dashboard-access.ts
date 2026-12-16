import type { AdminProfile, OrganizationMembership } from "./api/admin";
import { UserRole } from "./api/superadmin";

export type DashboardPath = "/services" | "/staff" | "/admin" | "/superadmin";

export function dashboardFor(
  profile: AdminProfile,
  memberships: OrganizationMembership[],
): DashboardPath {
  if (profile.role === UserRole.SuperAdmin) return "/superadmin";
  if (memberships.some(membership => membership.role === UserRole.OrganizationAdmin)) return "/admin";
  if (memberships.some(membership => membership.role === UserRole.Staff)) return "/staff";
  return "/services";
}

export function requiredDashboard(pathname: string): DashboardPath | null {
  switch (pathname.split("/")[1]) {
    case "dashboard":
    case "services":
    case "ticket":
      return "/services";
    case "staff":
      return "/staff";
    case "admin":
      return "/admin";
    case "superadmin":
      return "/superadmin";
    default:
      return null;
  }
}
