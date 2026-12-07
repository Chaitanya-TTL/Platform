import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ThemeProvider } from "@/components/ThemeProvider";

const navigation = vi.hoisted(() => ({ pathname: "/" }));

vi.mock("next/navigation", () => ({
  usePathname: () => navigation.pathname,
}));

import { PlatformShell } from "@/components/platform-shell/PlatformShell";

function renderShell(pathname: string) {
  navigation.pathname = pathname;
  return renderToStaticMarkup(
    createElement(
      ThemeProvider,
      null,
      createElement(PlatformShell, null, createElement("div", null, "content")),
    ),
  );
}

describe("PlatformShell brand scope", () => {
  beforeEach(() => {
    navigation.pathname = "/";
  });

  it.each(["/lattice", "/item-explorer", "/item-360"])(
    "applies the Lattice brand scope to %s",
    (pathname) => {
      expect(renderShell(pathname)).toContain("lattice-brand-scope");
    },
  );

  it("uses the scoped muted text token for Lattice secondary text", () => {
    const markup = renderShell("/lattice");

    expect(markup).toContain(
      'class="block truncate text-xs text-[var(--lattice-text-muted)]">Orchestration Platform</span>',
    );
    expect(markup).toContain(
      'class="block truncate text-xs text-[var(--lattice-text-muted)]">Spatial enterprise product intelligence</span>',
    );
  });

  it("does not apply the Lattice brand scope to BOM comparison", () => {
    expect(renderShell("/bom-comparison")).not.toContain("lattice-brand-scope");
  });

  it("keeps legacy secondary text classes on BOM comparison", () => {
    const markup = renderShell("/bom-comparison");

    expect(markup).toContain(
      'class="block truncate text-xs text-slate-500">Orchestration Platform</span>',
    );
    expect(markup).toContain(
      'class="block truncate text-xs text-slate-500">Spatial enterprise product intelligence</span>',
    );
  });
});
