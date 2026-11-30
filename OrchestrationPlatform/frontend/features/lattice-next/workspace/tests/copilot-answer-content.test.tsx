import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";

vi.mock("@copilotkit/react-core/v2", () => ({
  CopilotChatAssistantMessage: {
    MarkdownRenderer: ({ content }: { content: string }) => createElement("div", null, content),
  },
}));

import { CopilotAnswerContent, formatAnswerCitations } from "../CopilotAnswerContent";
import type { CopilotCitation } from "../../copilot/contracts";
import ThoughtLine from "../ThoughtLine";

const citations: CopilotCitation[] = [
  {
    citationId: "cite:entity:entity%3A1",
    kind: "entity",
    label: "Bracket [assembly]",
  },
];

describe("Copilot answer content", () => {
  it("maps only exact citation markers to readable validated labels", () => {
    expect(
      formatAnswerCitations(
        "The record matches (cite:entity:entity%3A1).",
        citations,
      ),
    ).toBe("The record matches [Bracket \\[assembly\\]](https://lattice.invalid/citation/cite%3Aentity%3Aentity%253A1).");
  });

  it("renders a negative numeric fact with its readable source citation instead of machine IDs", () => {
    const formatted = formatAnswerCitations(
      "Accounting line amount: -125.75 USD (cite:source:sap-fact-citation-1)",
      [{
        citationId: "cite:source:sap-fact-citation-1",
        kind: "source",
        label: "SAP SYNTH-SAP-101",
      }],
    );

    expect(formatted).toContain("Accounting line amount: -125.75 USD [SAP SYNTH-SAP-101](");
    expect(formatted).not.toContain("fact-sap-amount-1");
    expect(formatted).not.toContain("(cite:source:sap-fact-citation-1)");
  });

  it("preserves malformed and unmatched citation markers as plain text", () => {
    expect(
      formatAnswerCitations(
        "(cite:entity:unknown) (cite:relationship:entity%3A1) (cite:entity:)",
        citations,
      ),
    ).toBe("(cite:entity:unknown) (cite:relationship:entity%3A1) (cite:entity:)");
  });

  it("renders finalized answer content only once", () => {
    const markup = renderToStaticMarkup(
      <CopilotAnswerContent
        content="The validated answer."
        onCitationSelect={vi.fn()}
      />,
    );

    expect(markup.match(/The validated answer\./g)).toHaveLength(1);
  });

  it("renders a readable, accessible working thought line", () => {
    const markup = renderToStaticMarkup(
      <ThoughtLine
        label="Thinking…"
        color="#e2e8f0"
        glyph={<span aria-hidden="true">orb</span>}
        working
        showTimer={false}
      />,
    );

    expect(markup).toContain('role="status"');
    expect(markup).toContain("Thinking…");
    expect(markup).toContain("--thought-ink:#e2e8f0");
  });
});
