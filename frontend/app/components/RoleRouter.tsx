"use client";

import { useAuth, useUser } from "@clerk/nextjs";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { getMyOrganizationMemberships, type AdminProfile } from "../libs/api/admin";
import { fetchProfileApi } from "../libs/api/client";
import { UserRole } from "../libs/api/superadmin";
import { dashboardFor, requiredDashboard, type DashboardPath } from "../libs/dashboard-access";
import Navbar from "./Navbar";

async function loadProfile(token: string, firstName: string | null, lastName: string | null): Promise<AdminProfile> {
  const path = "/api/userprofiles/me";
  let response = await fetchProfileApi(path, undefined, token);
  if (response.status === 404) {
    const created = await fetchProfileApi(path, {
      method: "POST",
      body: JSON.stringify({ firstName: firstName || "Unknown", lastName: lastName || "User" }),
    }, token);
    // Another tab may have created the profile while this request was in progress.
    response = created.status === 409 ? await fetchProfileApi(path, undefined, token) : created;
  }

  if (!response.ok) throw new Error("Could not load your SmartQueue profile.");
  return response.json();
}

type Access = { key: string } & ({ dashboard: DashboardPath } | { error: string });

export default function RoleRouter({ children }: { children: ReactNode }) {
  const { isLoaded, isSignedIn, sessionId, getToken } = useAuth();
  const { user, isLoaded: userLoaded } = useUser();
  const pathname = usePathname();
  const router = useRouter();
  const [access, setAccess] = useState<Access | null>(null);
  const [retry, setRetry] = useState(0);
  const requestKey = isSignedIn && user ? `${sessionId}:${user.id}:${pathname}:${retry}` : null;
  const firstName = user?.firstName ?? null;
  const lastName = user?.lastName ?? null;

  useEffect(() => {
    if (!requestKey) return;

    const key = requestKey;
    let cancelled = false;
    async function resolveDashboard() {
      try {
        const token = await getToken();
        if (!token) throw new Error("Please sign in again to continue.");
        const profile = await loadProfile(token, firstName, lastName);
        const memberships = profile.role === UserRole.SuperAdmin
          ? []
          : await getMyOrganizationMemberships(profile.id, token);
        if (!cancelled) setAccess({ key, dashboard: dashboardFor(profile, memberships) });
      } catch (error) {
        if (!cancelled) {
          setAccess({ key, error: error instanceof Error ? error.message : "Could not check your dashboard access." });
        }
      }
    }

    void resolveDashboard();
    return () => { cancelled = true; };
  }, [requestKey, firstName, lastName, getToken]);

  const result = requestKey && access?.key === requestKey ? access : null;
  const dashboard = result && "dashboard" in result ? result.dashboard : null;
  const error = result && "error" in result ? result.error : null;
  const required = requiredDashboard(pathname);
  const requiresSignIn = required !== null || pathname === "/profile";
  const isLanding = pathname === "/" || pathname === "/auth";
  let redirectTo: string | null = null;
  if (isLoaded && !isSignedIn && requiresSignIn) redirectTo = "/auth";
  if (dashboard && (isLanding || (required && required !== dashboard))) redirectTo = dashboard;

  useEffect(() => {
    if (redirectTo) router.replace(redirectTo);
  }, [redirectTo, router]);

  let page = children;
  if (error) {
    page = (
      <div className="mx-auto max-w-lg p-8 text-center">
        <p role="alert" className="mb-4 text-red-700">{error}</p>
        <button type="button" className="rounded-lg bg-blue-600 px-4 py-2 text-white" onClick={() => setRetry(value => value + 1)}>
          Try again
        </button>
      </div>
    );
  } else if (redirectTo || (requiresSignIn && !dashboard) || (isSignedIn && (!userLoaded || !dashboard))) {
    page = <p role="status" className="p-8 text-center text-gray-600">Loading your dashboard…</p>;
  }

  return (
    <>
      <Navbar dashboard={dashboard} />
      {page}
    </>
  );
}
