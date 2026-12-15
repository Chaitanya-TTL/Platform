"use client";
import {
  useEffect,
  useRef,
  useState,
  type ReactNode,
  type RefObject,
} from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import {
  IconChevronRight,
  IconHome,
  IconLayoutDashboard,
  IconLayoutSidebarLeftCollapse,
  IconMenu2,
  IconSearch,
  IconX,
} from "@tabler/icons-react";
import { ThemeToggle } from "@/components/ThemeToggle";

const items = [
  {
    href: "/bom-comparison",
    label: "Platform",
    detail: "Source orchestration and BOM comparison",
    icon: IconLayoutDashboard,
  },
  {
    href: "/lattice",
    label: "Lattice",
    detail: "Spatial enterprise product intelligence",
    icon: IconSearch,
  },
] as const;

function routeMeta(pathname: string) {
  if (pathname.startsWith("/lattice") || pathname.startsWith("/item-explorer") || pathname.startsWith("/item-360"))
    return { title: "Lattice", parent: "Platform" };
  return { title: "Digital Thread Orchestration Platform", parent: null };
}

export function PlatformShell({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const latticeRoute =
    pathname.startsWith("/lattice") ||
    pathname.startsWith("/item-explorer") ||
    pathname.startsWith("/item-360");
  const platformRoute =
    latticeRoute ||
    pathname.startsWith("/bom-comparison");
  // Temporarily suppress the shared navigation without removing its markup.
  const showPlatformNavigation = false;
  const [collapsed, setCollapsed] = useState(false),
    [mobile, setMobile] = useState(false);
  const closeRef = useRef<HTMLButtonElement>(null);
  useEffect(
    () =>
      setCollapsed(
        localStorage.getItem("platform-navigation-collapsed") === "true",
      ),
    [],
  );
  useEffect(() => setMobile(false), [pathname]);
  useEffect(() => {
    if (!mobile) return;
    closeRef.current?.focus();
    const key = (event: KeyboardEvent) => {
      if (event.key === "Escape") setMobile(false);
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [mobile]);
  if (!platformRoute) return children;
  const toggle = () =>
    setCollapsed((value) => {
      localStorage.setItem("platform-navigation-collapsed", String(!value));
      return !value;
    });
  const meta = routeMeta(pathname);
  const brandFocus = latticeRoute
    ? "focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--lattice-focus-ring)]"
    : "";
  return (
    <div
      className={`min-h-screen ${latticeRoute ? "lattice-brand-scope bg-[var(--lattice-surface)] text-[var(--lattice-text)]" : "bg-[#f4f6f8] text-slate-950 dark:bg-[#050914] dark:text-slate-100"}`}
    >
      <a
        href="#platform-content"
        className={`sr-only z-[10000] rounded ${latticeRoute ? "bg-[var(--lattice-color-electric-blue)]" : "bg-cyan-600"} px-3 py-2 text-sm font-semibold text-white focus:not-sr-only focus:fixed focus:left-3 focus:top-3 ${brandFocus}`}
      >
        Skip to content
      </a>
      <div className="flex min-h-screen">
        {/* Keep the sidebar markup intact for re-enabling later. */}
        <aside
          hidden={!showPlatformNavigation}
          aria-hidden={!showPlatformNavigation}
          className={`fixed inset-y-0 left-0 z-[300] hidden border-r transition-[width] duration-200 lg:flex lg:flex-col ${latticeRoute ? "border-[var(--lattice-border)] bg-[var(--lattice-surface)]" : "border-slate-200 bg-white dark:border-slate-800 dark:bg-[#080d18]"} ${collapsed ? "w-[72px]" : "w-[248px]"}`}
          aria-label="Platform navigation"
        >
          <NavContent
            pathname={pathname}
            collapsed={collapsed}
            onToggle={toggle}
            latticeRoute={latticeRoute}
            brandFocus={brandFocus}
          />
        </aside>
        {showPlatformNavigation && mobile ? (
          <div className="fixed inset-0 z-[500] lg:hidden">
            <button
              aria-label="Close navigation"
              className={`absolute inset-0 bg-slate-950/65 ${brandFocus}`}
              onClick={() => setMobile(false)}
            />
            <aside
              role="dialog"
              aria-modal="true"
              aria-label="Platform navigation"
              className={`relative z-10 flex h-full w-[min(90vw,320px)] flex-col shadow-2xl ${latticeRoute ? "bg-[var(--lattice-surface)]" : "bg-white dark:bg-[#080d18]"}`}
            >
              <NavContent
                pathname={pathname}
                collapsed={false}
                onToggle={() => setMobile(false)}
                latticeRoute={latticeRoute}
                brandFocus={brandFocus}
                mobile
                closeRef={closeRef}
              />
            </aside>
          </div>
        ) : null}
        <div
          className={`min-w-0 flex-1 transition-[padding] duration-200 ${showPlatformNavigation ? (collapsed ? "lg:pl-[72px]" : "lg:pl-[248px]") : ""}`}
        >
          <header className={`sticky top-0 z-[250] flex min-h-16 items-center justify-between gap-4 border-b px-4 py-2 backdrop-blur-xl sm:px-6 ${latticeRoute ? "border-[var(--lattice-border)] bg-[var(--lattice-surface)]" : "border-slate-200 bg-white/95 dark:border-slate-800 dark:bg-[#080d18]/95"}`}>
            <div className="flex min-w-0 items-center gap-3">
              {showPlatformNavigation ? (
                <button
                  onClick={() => setMobile(true)}
                  aria-label="Open navigation"
                  className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-lg border lg:hidden ${latticeRoute ? "border-[var(--lattice-border)]" : "border-slate-200 dark:border-slate-700"} ${brandFocus}`}
                >
                  <IconMenu2 className="h-5 w-5" />
                </button>
              ) : null}
              <div className="min-w-0">
                <nav
                  aria-label="Breadcrumb"
                  className={`flex items-center gap-1.5 text-xs font-medium ${latticeRoute ? "text-[var(--lattice-text-muted)]" : "text-slate-500"}`}
                >
                  <Link
                    href="/"
                    className={`${latticeRoute ? "hover:text-[var(--lattice-color-electric-blue)] dark:hover:text-[var(--lattice-color-turquoise)]" : "hover:text-cyan-600"} ${brandFocus}`}
                  >
                    <IconHome className="h-3.5 w-3.5" />
                  </Link>
                  {meta.parent ? (
                    <>
                      <IconChevronRight className="h-3.5 w-3.5" />
                      <Link
                        href="/bom-comparison"
                        className={`${latticeRoute ? "hover:text-[var(--lattice-color-electric-blue)] dark:hover:text-[var(--lattice-color-turquoise)]" : "hover:text-cyan-600"} ${brandFocus}`}
                      >
                        {meta.parent}
                      </Link>
                      <IconChevronRight className="h-3.5 w-3.5" />
                      <span
                        aria-current="page"
                        className={latticeRoute ? "" : "text-slate-700 dark:text-slate-300"}
                      >
                        {meta.title}
                      </span>
                    </>
                  ) : (
                    <>
                      <IconChevronRight className="h-3.5 w-3.5" />
                      <span
                        aria-current="page"
                        className={latticeRoute ? "" : "text-slate-700 dark:text-slate-300"}
                      >
                        Platform
                      </span>
                    </>
                  )}
                </nav>
                <p className="mt-1 truncate text-base font-semibold tracking-tight">
                  {meta.title}
                </p>
              </div>
            </div>
            <ThemeToggle compact />
          </header>
          <main
            id="platform-content"
            tabIndex={-1}
            className="min-h-[calc(100vh-64px)] outline-none"
          >
            {children}
          </main>
        </div>
      </div>
    </div>
  );
}

function NavContent({
  pathname,
  collapsed,
  onToggle,
  latticeRoute,
  brandFocus,
  mobile = false,
  closeRef,
}: {
  pathname: string;
  collapsed: boolean;
  onToggle: () => void;
  latticeRoute: boolean;
  brandFocus: string;
  mobile?: boolean;
  closeRef?: RefObject<HTMLButtonElement | null>;
}) {
  return (
    <>
      <div
        className={`flex h-16 shrink-0 items-center border-b ${latticeRoute ? "border-[var(--lattice-border)]" : "border-slate-200 dark:border-slate-800"} ${collapsed ? "justify-center" : "justify-between px-3"}`}
      >
        <Link href="/" className="flex min-w-0 items-center gap-3" title="Home">
          <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-cyan-600 text-sm font-bold text-white">
            DT
          </span>
          {!collapsed ? (
            <span className="min-w-0">
              <b className="block truncate text-sm font-semibold">
                Digital Thread
              </b>
              <span
                className={
                  latticeRoute
                    ? "block truncate text-xs text-[var(--lattice-text-muted)]"
                    : "block truncate text-xs text-slate-500"
                }
              >
                Orchestration Platform
              </span>
            </span>
          ) : null}
        </Link>
        {!collapsed ? (
          <button
            ref={closeRef}
            onClick={onToggle}
            aria-label={mobile ? "Close navigation" : "Collapse navigation"}
            className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-lg ${latticeRoute ? "text-[var(--lattice-text-muted)] hover:bg-[var(--lattice-surface-subtle)]" : "text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-800"} ${brandFocus}`}
          >
            {mobile ? (
              <IconX className="h-4 w-4" />
            ) : (
              <IconLayoutSidebarLeftCollapse className="h-4 w-4" />
            )}
          </button>
        ) : null}
      </div>
      <nav className="min-h-0 flex-1 overflow-y-auto px-3 py-4">
        <p
          className={`mb-2 px-2 text-xs font-bold uppercase tracking-[.12em] ${latticeRoute ? "text-[var(--lattice-text-muted)]" : "text-slate-400"} ${collapsed ? "sr-only" : ""}`}
        >
          Workspaces
        </p>
        <div className="space-y-2">
          {items.map(({ href, label, detail, icon: Icon }) => {
            const active =
              href === "/lattice"
                ? pathname.startsWith("/lattice") ||
                  pathname.startsWith("/item-explorer") ||
                  pathname.startsWith("/item-360")
                : pathname.startsWith(href);
            return (
              <Link
                key={href}
                href={href}
                aria-current={active ? "page" : undefined}
                title={collapsed ? label : undefined}
                className={`group relative flex min-h-12 items-center rounded-xl border transition ${collapsed ? "w-12 justify-center p-0" : "gap-3 px-3 py-2"} ${latticeRoute ? (active ? "border-[var(--lattice-color-electric-blue)] bg-[var(--lattice-color-electric-blue)] text-white" : "border-transparent text-[var(--lattice-text-muted)] hover:bg-[var(--lattice-surface-subtle)]") : active ? "border-cyan-500/25 bg-cyan-500/10 text-cyan-700 dark:text-cyan-200" : "border-transparent text-slate-600 hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800/70"} ${brandFocus}`}
              >
                <Icon className="h-5 w-5 shrink-0" />
                {!collapsed ? (
                  <span className="min-w-0">
                    <b className="block text-sm font-semibold">{label}</b>
                    <span
                      className={
                        latticeRoute
                          ? "block truncate text-xs text-[var(--lattice-text-muted)]"
                          : "block truncate text-xs text-slate-500"
                      }
                    >
                      {detail}
                    </span>
                  </span>
                ) : null}
                {collapsed ? (
                  <span className={`pointer-events-none absolute left-[calc(100%+10px)] z-[600] hidden whitespace-nowrap rounded-lg ${latticeRoute ? "bg-[#272727]" : "bg-slate-950"} px-3 py-2 text-xs font-semibold text-white shadow-xl group-hover:block group-focus-visible:block`}>
                    {label}
                  </span>
                ) : null}
              </Link>
            );
          })}
        </div>
      </nav>
      {collapsed ? (
        <div className={`shrink-0 border-t p-3 ${latticeRoute ? "border-[var(--lattice-border)]" : "border-slate-200 dark:border-slate-800"}`}>
          <button
            onClick={onToggle}
            aria-label="Expand navigation"
            title="Expand navigation"
            className={`flex h-12 w-12 items-center justify-center rounded-xl border ${latticeRoute ? "border-[var(--lattice-border)] text-[var(--lattice-text-muted)] hover:bg-[var(--lattice-surface-subtle)]" : "border-slate-200 text-slate-500 hover:bg-slate-100 dark:border-slate-700 dark:hover:bg-slate-800"} ${brandFocus}`}
          >
            <IconChevronRight className="h-4 w-4" />
          </button>
        </div>
      ) : (
        <div className={`shrink-0 border-t p-4 text-xs leading-5 ${latticeRoute ? "border-[var(--lattice-border)] text-[var(--lattice-text-muted)]" : "border-slate-200 text-slate-500 dark:border-slate-800"}`}>
          Connected engineering workspace
        </div>
      )}
    </>
  );
}
