import { CopilotChatAssistantMessage } from "@copilotkit/react-core/v2";
import type { CopilotCitation } from "../copilot/contracts";
import type { CopilotAnswerContext } from "./CopilotKitChatSurface";

const CITATION_MARKER = /\(cite:([^:()\s]+):([^()\s]+)\)/g;

export function stripValidatedCitationMarkers(
  content: string,
  citations: readonly CopilotCitation[],
): string {
  const citationIds = new Set(citations.map((citation) => citation.citationId));
  const withoutMarkers = content.replace(CITATION_MARKER, (marker, kind: string, encodedId: string) => {
    return citationIds.has(`cite:${kind}:${encodedId}`) ? "" : marker;
  });

  return withoutMarkers
    .replace(/[ \t]+([,.;!?])/g, "$1")
    .trim();
}

export function CopilotAnswerContent({
  content,
  answerContext,
}: {
  content: string;
  answerContext?: CopilotAnswerContext;
}) {
  return (
    <div className="copilot-answer-content w-full max-w-none break-words text-[15px] leading-7 text-[var(--lattice-text)] [&_.copilotKitMarkdown]:leading-7 [&_h1]:mb-3 [&_h1]:mt-6 [&_h1]:text-lg [&_h1]:font-semibold [&_h2]:mb-2 [&_h2]:mt-5 [&_h2]:text-base [&_h2]:font-semibold [&_h3]:mb-2 [&_h3]:mt-4 [&_h3]:font-semibold [&_ol]:my-3 [&_ol]:list-decimal [&_ol]:space-y-2 [&_ol]:pl-5 [&_p]:my-3 [&_p:first-child]:mt-0 [&_p:last-child]:mb-0 [&_ul]:my-3 [&_ul]:list-disc [&_ul]:space-y-2 [&_ul]:pl-5 [&_strong]:font-semibold">
      <CopilotChatAssistantMessage.MarkdownRenderer
        content={stripValidatedCitationMarkers(content, answerContext?.answer.citations ?? [])}
      />
    </div>
  );
}
