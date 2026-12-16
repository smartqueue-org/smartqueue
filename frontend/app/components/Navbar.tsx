"use client";

import React, { useState, Suspense } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useUser, useClerk } from "@clerk/nextjs";
import {
  Menu,
  X,
  Ticket,
  User,
  LogOut,
  LayoutDashboard,
} from "lucide-react";

import type { DashboardPath } from "../libs/dashboard-access";

const dashboardLabels: Record<DashboardPath, string> = {
  "/services": "Live Queues",
  "/staff": "Staff Desk",
  "/admin": "Administration",
  "/superadmin": "Super Admin",
};

function NavbarContent({ dashboard }: { dashboard: DashboardPath | null }) {
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);
  const pathname = usePathname();
  const router = useRouter();
  const { isLoaded, isSignedIn, user } = useUser();
  const { signOut } = useClerk();

  const links: { href: string; label: string }[] = dashboard
    ? [{ href: dashboard, label: dashboardLabels[dashboard] }]
    : [];
  if (dashboard === "/services") links.push({ href: "/dashboard", label: "My Tickets" });

  const handleLogout = async () => {
    await signOut();
    router.push("/");
  };

  const isActive = (path: string) =>
      pathname === path
          ? "text-blue-600 font-semibold"
          : "text-gray-600 hover:text-gray-900";

  return (
      <nav className="bg-white border-b border-gray-200 sticky top-0 z-50">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
          <div className="flex justify-between h-16">

            {/* Brand Logo */}
            <div className="flex items-center">
              <Link href={dashboard ?? "/"} className="flex items-center gap-2">
                <div className="bg-blue-600 text-white p-1.5 rounded-lg">
                  <Ticket className="h-6 w-6" />
                </div>

                <span className="text-xl font-bold text-gray-900 tracking-tight">
                SmartQueue
              </span>
              </Link>
            </div>

            {/* Desktop Navigation */}
            <div className="hidden md:flex md:items-center md:space-x-6">

              {isLoaded && isSignedIn && user ? (
                  <>
                    {links.map(({ href, label }) => (
                        <Link key={href} href={href} className={`flex items-center gap-1 text-sm ${isActive(href)}`}>
                          {href === "/staff" && <LayoutDashboard className="h-4 w-4" />}
                          {label}
                        </Link>
                    ))}

                    <div className="h-5 w-px bg-gray-200" />

                    {/* Profile */}
                    <Link
                        href="/profile"
                        className={`flex items-center gap-2 text-sm ${isActive("/profile")}`}
                    >
                      <div className="h-8 w-8 rounded-full bg-blue-100 text-blue-700 flex items-center justify-center font-semibold">
                        {(
                            user.firstName ||
                            user.emailAddresses[0]?.emailAddress ||
                            "U"
                        )
                            .charAt(0)
                            .toUpperCase()}
                      </div>

                      <span>{user.firstName || "Profile"}</span>
                    </Link>

                    {/* Sign Out */}
                    <button
                        onClick={handleLogout}
                        className="flex items-center gap-1 text-sm text-red-600 hover:text-red-700 font-medium cursor-pointer"
                    >
                      <LogOut className="h-4 w-4" />
                      Sign out
                    </button>
                  </>
              ) : isLoaded ? (
                  <div className="flex items-center gap-3">
                    <Link
                        href="/auth"
                        className="text-sm font-medium text-white bg-blue-600 hover:bg-blue-700 px-4 py-2 rounded-lg transition"
                    >
                      Log In
                    </Link>
                  </div>
              ) : null}
            </div>

            {/* Mobile Hamburger Button */}
            <div className="flex items-center md:hidden">
              <button
                  onClick={() => setMobileMenuOpen(!mobileMenuOpen)}
                  className="text-gray-600 hover:text-gray-900 p-2 rounded-md"
                  aria-label="Toggle Menu"
              >
                {mobileMenuOpen ? (
                    <X className="h-6 w-6" />
                ) : (
                    <Menu className="h-6 w-6" />
                )}
              </button>
            </div>
          </div>
        </div>

        {/* Mobile Dropdown */}
        {mobileMenuOpen && (
            <div className="md:hidden bg-white border-b border-gray-200 px-4 pt-2 pb-4 space-y-2">

              {isLoaded && isSignedIn && user ? (
                  <>
                    {links.map(({ href, label }) => (
                        <Link
                            key={href}
                            href={href}
                            onClick={() => setMobileMenuOpen(false)}
                            className="block py-2 text-base font-medium text-gray-700"
                        >
                          {label}
                        </Link>
                    ))}

                    <Link
                        href="/profile"
                        onClick={() => setMobileMenuOpen(false)}
                        className="flex items-center gap-2 py-2 text-base font-medium text-gray-700"
                    >
                      <User className="h-4 w-4" />
                      Profile ({user.firstName || "Account"})
                    </Link>

                    <button
                        onClick={() => {
                          setMobileMenuOpen(false);
                          handleLogout();
                        }}
                        className="w-full text-left py-2 text-base font-medium text-red-600"
                    >
                      Sign out
                    </button>
                  </>
              ) : isLoaded ? (
                  <div className="pt-2 flex flex-col gap-2">
                    <Link
                        href="/auth"
                        onClick={() => setMobileMenuOpen(false)}
                        className="w-full text-center py-2 bg-blue-600 text-white rounded-lg font-medium"
                    >
                      Log In
                    </Link>
                  </div>
              ) : null}
            </div>
        )}
      </nav>
  );
}

export default function Navbar({ dashboard }: { dashboard: DashboardPath | null }) {
  return (
      <Suspense
          fallback={
            <div className="h-16 w-full bg-white border-b border-gray-200" />
          }
      >
        <NavbarContent dashboard={dashboard} />
      </Suspense>
  );
}
