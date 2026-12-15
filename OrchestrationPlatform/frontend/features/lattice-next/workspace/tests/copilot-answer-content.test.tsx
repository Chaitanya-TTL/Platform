import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";

vi.mock("@copilotkit/react-core/v2", () => ({
  CopilotChatAssistantMessage: {
    MarkdownRenderer: ({ content }: { content: string }) => createElement("div", null, content),
  },
}));

import { CopilotAnswerContent, stripValidatedCitationMarkers } from "../CopilotAnswerContent";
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
  it("removes only exact validated citation markers from answer text", () => {
    expect(
      stripValidatedCitationMarkers(
        "The record matches (cite:entity:entity%3A1).",
        citations,
      ),
    ).toBe("The record matches.");
  });

  it("keeps exact numeric facts while omitting inline source references", () => {
    const formatted = stripValidatedCitationMarkers(
      "Accounting line amount: -125.75 USD (cite:source:sap-fact-citation-1)",
      [{
        citationId: "cite:source:sap-fact-citation-1",
        kind: "source",
        label: "SAP SYNTH-SAP-101",
      }],
    );

    expect(formatted).toBe("Accounting line amount: -125.75 USD");
    expect(formatted).not.toContain("SAP SYNTH-SAP-101");
    expect(formatted).not.toContain("fact-sap-amount-1");
    expect(formatted).not.toContain("(cite:source:sap-fact-citation-1)");
  });

  it("preserves malformed and unmatched citation markers as plain text", () => {
    expect(
      stripValidatedCitationMarkers(
        "(cite:entity:unknown) (cite:relationship:entity%3A1) (cite:entity:)",
        citations,
      ),
    ).toBe("(cite:entity:unknown) (cite:relationship:entity%3A1) (cite:entity:)");
  });

  it("renders finalized answer content only once", () => {
    const markup = renderToStaticMarkup(
      <CopilotAnswerContent
        content="The validated answer (cite:entity:entity%3A1)."
        answerContext={{
          messageId: "assistant-1",
          answer: {
            answer: "The validated answer (cite:entity:entity%3A1).",
            claims: [],
            recommendations: [],
            uncertainties: [],
            followUpQuestions: [],
            snapshotRevision: 42,
            citations,
          },
        }}
      />,
    );

    expect(markup.match(/The validated answer/g)).toHaveLength(1);
    expect(markup).not.toContain("cite:entity:entity%3A1");
    expect(markup).not.toContain("<a");
    expect(markup).not.toContain("<button");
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
