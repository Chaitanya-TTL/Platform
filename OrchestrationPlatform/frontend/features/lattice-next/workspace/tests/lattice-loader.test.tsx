import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";

import LatticeLoader from "../LatticeLoader";

describe("LatticeLoader", () => {
  it("renders the accessible thinking state with a 3x3 animated grid", () => {
    const markup = renderToStaticMarkup(
      createElement(LatticeLoader, { status: "working", label: "Thinking…" }),
    );

    expect(markup).toContain('role="status"');
    expect(markup).toContain('data-status="working"');
    expect(markup).toContain("Thinking…");
    expect(markup.match(/class="[^"]*cell/g)).toHaveLength(18);
  });
});
