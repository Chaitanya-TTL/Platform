import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ThemeProvider } from "@/components/ThemeProvider";

const navigation = vi.hoisted(() => ({ pathname: "/" }));

vi.mock("next/navigation", () => ({
  usePathname: () => navigation.pathname,
}));

import Home from "./page";
import { PlatformShell } from "@/components/platform-shell/PlatformShell";

describe("workspace navigation", () => {
  beforeEach(() => {
    navigation.pathname = "/";
  });

  it("opens Lattice from the home page workspace button", () => {
    const markup = renderToStaticMarkup(
      createElement(ThemeProvider, null, createElement(Home)),
    );

    expect(markup).toMatch(/<a[^>]*href="\/lattice"/);
    expect(markup).toContain("Open workspace");
  });

  it.each(["/lattice", "/item-explorer", "/item-360", "/bom-comparison"])(
    "hides platform navigation on %s",
    (pathname) => {
      navigation.pathname = pathname;

      const markup = renderToStaticMarkup(
        createElement(
          ThemeProvider,
          null,
          createElement(
            PlatformShell,
            null,
            createElement("div", null, "content"),
          ),
        ),
      );

      const sidebar = markup.match(
        /<aside[^>]*aria-label="Platform navigation"[^>]*>/,
      )?.[0];

      expect(sidebar).toContain('hidden=""');
      expect(sidebar).toContain('aria-hidden="true"');
      expect(markup).not.toContain('aria-label="Open navigation"');
      expect(markup).not.toContain("lg:pl-[248px]");
      expect(markup).not.toContain("lg:pl-[72px]");
      expect(markup).toContain('aria-label="Breadcrumb"');
      expect(markup).toContain("content");
    },
  );
});
