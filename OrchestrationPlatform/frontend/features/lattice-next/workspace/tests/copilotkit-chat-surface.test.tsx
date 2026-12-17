import React from "react";
import type { Message } from "@ag-ui/client";
import { renderToStaticMarkup } from "react-dom/server";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CopilotCitation, CopilotAnswer } from "../../copilot/contracts";
import type { InvestigationReviewCue } from "../../copilot/review-cues";
import AIChat, { createThinkingLabelCycle } from "@/components/kokonutui/ai-chat";
import type { AIChatProps } from "@/components/kokonutui/ai-chat";

const mocks = vi.hoisted(() => ({
  providerProps: undefined as Record<string, unknown> | undefined,
  chatProps: undefined as Record<string, unknown> | undefined,
  suggestions: undefined as Record<string, unknown> | null | undefined,
  messages: [] as Array<Record<string, unknown>>,
  isRunning: false,
  isConnecting: false,
  inputProps: undefined as Record<string, unknown> | undefined,
  cursorProps: undefined as Record<string, unknown> | undefined,
  assistantMessage: undefined as React.ComponentType<{ message: Record<string, unknown> }> | undefined,
  userMessage: undefined as React.ComponentType<Record<string, unknown>> | undefined,
  editMessageHandler: undefined as ((props: { message: Record<string, unknown> }) => void) | undefined,
  aiChatProps: undefined as AIChatProps | undefined,
  submitMessage: undefined as ReturnType<typeof vi.fn> | undefined,
  stopGeneration: undefined as ReturnType<typeof vi.fn> | undefined,
  agent: undefined as { messages: Array<{ id: string; role: string }>; isRunning?: boolean } | undefined,
  copilotkit: undefined as { runAgent: ReturnType<typeof vi.fn> } | undefined,
}));

vi.mock("@/components/kokonutui/ai-chat", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/kokonutui/ai-chat")>();
  return {
    ...actual,
    default: (props: AIChatProps) => {
      mocks.aiChatProps = props;
      return React.createElement(actual.default, props);
    },
  };
});

vi.mock("@copilotkit/react-core/v2", () => {
  const MockCopilotKitProvider = ({
    children,
    ...props
  }: React.PropsWithChildren<Record<string, unknown>>) => {
    mocks.providerProps = props;
    return <div>{children}</div>;
  };

  const MockUserMessage = ({
    message,
    onEditMessage,
  }: {
    message: Record<string, unknown>;
    onEditMessage?: (props: { message: Record<string, unknown> }) => void;
  }) => {
    mocks.editMessageHandler = onEditMessage;
    return (
      <div>
        <p>{typeof message.content === "string" ? message.content : ""}</p>
        <div>
          <button type="button" aria-label="Copy message">Copy</button>
          {onEditMessage ? (
            <button
              type="button"
              aria-label="Edit message"
              onClick={() => onEditMessage({ message })}
            >
              Edit
            </button>
          ) : null}
        </div>
      </div>
    );
  };

  const MockMessageView = ({
    assistantMessage: AssistantMessage,
    userMessage: UserMessage,
    cursor: Cursor,
    messages,
    isRunning,
  }: {
    assistantMessage?: React.ComponentType<{ message: Record<string, unknown> }>;
    userMessage?: React.ComponentType<Record<string, unknown>>;
    cursor?: React.ComponentType<Record<string, unknown>>;
    messages?: Array<Record<string, unknown>>;
    isRunning?: boolean;
  }) => {
    mocks.assistantMessage = AssistantMessage;
    mocks.userMessage = UserMessage;
    return (
      <div>
        {messages?.map((message, index) => {
          if (message.role === "assistant" && AssistantMessage)
            return <AssistantMessage key={index} message={message} />;
          if (message.role === "user" && typeof message.content === "string")
          return UserMessage
            ? <UserMessage key={index} message={message} />
            : <p key={index}>{message.content}</p>;
          return null;
        })}
        {isRunning && Cursor ? <Cursor /> : null}
      </div>
    );
  };

  const MockChatView = ({
    input,
    messageView,
    messages,
    isRunning,
    isConnecting,
    hasExplicitThreadId,
    welcomeScreen,
    ...props
  }: Record<string, unknown>) => {
    const inputProps = input && typeof input === "object" ? input as Record<string, unknown> : {};
    mocks.inputProps = inputProps;
    const textAreaProps = inputProps.textArea as Record<string, unknown> | undefined;
    const Disclaimer = inputProps.disclaimer as React.ComponentType<Record<string, unknown>> | undefined;
    const MessageView = messageView as React.ComponentType<Record<string, unknown>> | undefined;
    const shouldShowWelcome = Array.isArray(messages) &&
      messages.length === 0 &&
      welcomeScreen !== false &&
      !isConnecting &&
      !hasExplicitThreadId;
    const WelcomeScreen = typeof welcomeScreen === "function"
      ? welcomeScreen as React.ComponentType<{ input: React.ReactNode; suggestionView: React.ReactNode }>
      : undefined;
    const inputElement = (
      <textarea
        aria-label="Ask about this investigation"
        disabled={Boolean(textAreaProps?.disabled)}
        {...(typeof textAreaProps?.maxLength === "number" ? { maxLength: textAreaProps.maxLength } : {})}
      />
    );
    const welcomeInput = (
      <>
        {inputElement}
        {inputProps.showDisclaimer && Disclaimer ? <Disclaimer /> : null}
      </>
    );
    return (
      <div>
        {shouldShowWelcome && WelcomeScreen ? (
          <WelcomeScreen input={welcomeInput} suggestionView={null} />
        ) : (
          <>
            {MessageView ? (
              <MessageView
                {...props}
                messages={messages}
                isRunning={isRunning}
              />
            ) : null}
            {inputElement}
            {inputProps.showDisclaimer && Disclaimer ? <Disclaimer /> : null}
          </>
        )}
      </div>
    );
  };

  const MockCopilotChat = (props: Record<string, unknown>) => {
    mocks.chatProps = props;
    const ChatView = props.chatView as React.ComponentType<Record<string, unknown>> | undefined;
    return ChatView ? (
      <ChatView
        messages={mocks.messages}
        isRunning={mocks.isRunning}
        isConnecting={mocks.isConnecting}
        hasExplicitThreadId={Boolean(props.threadId)}
        onSubmitMessage={mocks.submitMessage}
        onStop={mocks.stopGeneration}
      />
    ) : null;
  };
  Object.assign(MockCopilotChat, { View: MockChatView });

  return {
    CopilotKitProvider: MockCopilotKitProvider,
    CopilotChat: MockCopilotChat,
    CopilotChatMessageView: MockMessageView,
    CopilotChatUserMessage: MockUserMessage,
    contentToText: (content: string | Array<{ type: string; text?: string }>) =>
      typeof content === "string"
        ? content
        : content
            .filter((part) => part.type === "text")
            .map((part) => part.text ?? "")
            .join(""),
    CopilotChatAssistantMessage: {
      MarkdownRenderer: ({ content }: { content: string }) => <div>{content}</div>,
    },
    useAgent: () => ({ agent: mocks.agent, isReady: true }),
    useCopilotKit: () => ({ copilotkit: mocks.copilotkit }),
    useConfigureSuggestions: (config: Record<string, unknown> | null) => {
      mocks.suggestions = config;
    },
  };
});

vi.mock("thinking-orbs", () => ({
  ThinkingOrb: (props: Record<string, unknown>) => {
    mocks.cursorProps = props;
    return <span data-testid="thinking-orb" />;
  },
}));

import {
  CopilotKitChatSurface,
  CopilotKitRetryControl,
  LatticeAssistantMessage,
  filterUnparsedAssistantMessages,
  getKokonutChatStatus,
  getValidatedAnswerContext,
  openAnswerSupport,
  prefillComposerFromUserMessage,
  reportLatestValidatedAnswerContext,
  toggleAnswerFeedback,
} from "../CopilotKitChatSurface";

const citation: CopilotCitation = {
  citationId: "evidence-42",
  kind: "evidence",
  label: "Gearbox inspection record",
  source: "Teamcenter",
  summary: "Inspection completed with no critical findings.",
};

const entityCitation: CopilotCitation = {
  citationId: "cite:entity:entity%3A1",
  kind: "entity",
  label: "Housing",
};

const answer: CopilotAnswer = {
  answer: "The assembly is ready for review.",
  claims: [{
    text: "The inspection passed.",
    kind: "fact",
    citationIds: [citation.citationId, citation.citationId],
  }],
  recommendations: [{
    text: "Review the release package.",
    rationale: "The package is the remaining approval step.",
    citationIds: [citation.citationId, citation.citationId],
    approvalRequired: true,
  }],
  uncertainties: ["The latest supplier certificate is not available."],
  followUpQuestions: ["Would you like a release-readiness checklist?"],
  snapshotRevision: 42,
  citations: [entityCitation, citation, citation],
};

const cue: InvestigationReviewCue = {
  id: "coverage:Windchill",
  title: "Source coverage is incomplete",
  detail: "Evidence is partial for Windchill.",
  prompt: "Explain the incomplete Windchill coverage.",
  citationEntityIds: [],
};

const defaultProps = {
  investigationId: "investigation-1",
  snapshotRevision: 42,
  threadId: "thread-7",
  isArchived: false,
  sourceApplications: ["windchill", "sap"] as const,
  cues: [cue],
  onAnswerContextAvailable: vi.fn(),
  onCitationSelect: vi.fn(),
  onSubmitMessageAvailable: vi.fn(),
  onRunStateChange: vi.fn(),
  onFailure: vi.fn(),
  onDismissCue: vi.fn(),
};

function renderSurface(props: Partial<typeof defaultProps> = {}) {
  return renderToStaticMarkup(<CopilotKitChatSurface {...defaultProps} {...props} />);
}

describe("CopilotKit investigation chat surface", () => {
  beforeEach(() => {
    mocks.providerProps = undefined;
    mocks.chatProps = undefined;
    mocks.suggestions = undefined;
    mocks.messages = [];
    mocks.isRunning = false;
    mocks.isConnecting = false;
    mocks.inputProps = undefined;
    mocks.cursorProps = undefined;
    mocks.assistantMessage = undefined;
    mocks.userMessage = undefined;
    mocks.editMessageHandler = undefined;
    mocks.aiChatProps = undefined;
    mocks.submitMessage = vi.fn();
    mocks.stopGeneration = vi.fn();
    mocks.agent = {
      messages: [{ id: "user-current", role: "user" }],
    };
    mocks.copilotkit = { runAgent: vi.fn().mockResolvedValue(undefined) };
    defaultProps.onCitationSelect.mockClear();
    defaultProps.onAnswerContextAvailable.mockClear();
    defaultProps.onSubmitMessageAvailable.mockClear();
    defaultProps.onRunStateChange.mockClear();
    defaultProps.onFailure.mockClear();
    defaultProps.onDismissCue.mockClear();
  });

  it("scopes the V2 provider, binds the composite thread, and filters to the latest user turn", () => {
    renderSurface();

    expect(mocks.providerProps).toMatchObject({
      runtimeUrl: "/api/lattice/copilotkit",
      properties: { snapshotRevision: 42 },
      enableInspector: false,
      showIntelligenceIndicator: false,
    });
    expect(mocks.chatProps?.threadId).toBe("investigation-1--thread-7");

    const messageFilter = mocks.providerProps?.messageFilter as (
      messages: Array<{ id: string; role: string }>,
    ) => Array<{ id: string; role: string }>;
    const messages = [
      { id: "user-old", role: "user" },
      { id: "assistant-old", role: "assistant" },
      { id: "user-latest", role: "user" },
    ];
    expect(messageFilter(messages)).toEqual([messages[2]]);
  });

  it("shows starter prompts only for applications represented in the active investigation", () => {
    const markup = renderSurface({
      sourceApplications: ["windchill", "sap"],
    });

    expect(markup).toContain("What can I help with?");
    expect(markup).toContain("What Windchill parts or changes are in this investigation?");
    expect(markup).toContain("Which SAP materials or operational details are in this investigation?");
    expect(markup).not.toContain("What Configit configuration data is connected to this investigation?");
    expect(markup).toContain("<textarea");
  });

  it("shows at most three distinct non-empty follow-ups from the latest validated answer", () => {
    mocks.messages = [{
      id: "assistant-followups",
      role: "assistant",
      content: answer.answer,
      metadata: {
        latticeAnswer: {
          ...answer,
          followUpQuestions: ["Which record supports this?", " ", "Which record supports this?", "What changed?", "What else is connected?", "Show another detail."],
        },
      },
    }];

    const markup = renderSurface();

    expect(markup).toContain('aria-label="Follow-up suggestions"');
    expect(markup).toContain("Which record supports this?");
    expect(markup).toContain("What changed?");
    expect(markup).toContain("What else is connected?");
    expect(markup).not.toContain("Show another detail.");
    expect(markup).not.toMatch(/<button[^>]*>\s*<\/button>/);
  });

  it("uses the latest validated answer for follow-ups when a user message trails it", () => {
    mocks.messages = [
      {
        id: "assistant-followups",
        role: "assistant",
        content: answer.answer,
        metadata: {
          latticeAnswer: {
            ...answer,
            followUpQuestions: ["Which record supports this?"],
          },
        },
      },
      { id: "user-latest", role: "user", content: "What else should I check?" },
    ];

    const markup = renderSurface();

    expect(markup).toContain('aria-label="Follow-up suggestions"');
    expect(markup).toContain("Which record supports this?");
  });

  it("keeps the Lattice welcome hidden while an empty selected thread is connecting", () => {
    mocks.isConnecting = true;

    const markup = renderSurface();

    expect(markup).not.toContain("Grounded in this investigation");
  });

  it("keeps the Lattice welcome hidden when the selected thread has restored messages", () => {
    mocks.messages = [{
      id: "restored-user",
      role: "user",
      content: "What changed?",
    }];

    const markup = renderSurface();

    expect(markup).toContain("What changed?");
    expect(markup).toContain('data-state="ready"');
    expect(markup).toContain("lattice-kokonut-user-bubble");
    expect(markup).toContain("lattice-kokonut-composer");
    expect(markup).not.toContain("Grounded in this investigation");
  });

  it("renders restored Copilot messages in Kokonut UI and forwards sends to CopilotKit", () => {
    mocks.messages = [
      { id: "user-1", role: "user", content: "What changed?" },
      {
        id: "assistant-1",
        role: "assistant",
        content: "Raw response with hidden evidence details.",
        metadata: { latticeAnswer: answer },
      },
    ];

    const markup = renderSurface();

    expect(mocks.aiChatProps?.messages).toEqual([
      { id: "user-1", role: "user", text: "What changed?" },
      { id: "assistant-1", role: "assistant", text: answer.answer },
    ]);
    expect(mocks.aiChatProps?.status).toBe("ready");
    expect(markup).toContain("What changed?");
    expect(markup).toContain(answer.answer);
    expect(markup).toContain('aria-label="Ask about this investigation"');
    expect(markup).not.toContain("Raw response with hidden evidence details.");
    expect(markup).not.toContain("Saturday in Seoul");
    expect(mocks.aiChatProps?.onSend).toBeTypeOf("function");

    mocks.aiChatProps?.onSend?.("Follow up");

    expect(mocks.submitMessage).toHaveBeenCalledWith("Follow up");
    expect(mocks.aiChatProps?.onStop).toBe(mocks.stopGeneration);
  });

  it("maps Copilot request state to Kokonut's submitted and streaming states", () => {
    expect(getKokonutChatStatus(false, false)).toBe("ready");
    expect(getKokonutChatStatus(false, true)).toBe("ready");
    expect(getKokonutChatStatus(true, false)).toBe("submitted");
    expect(getKokonutChatStatus(true, true)).toBe("streaming");
  });

  it("shows Kokonut thinking while a streaming answer is still withheld from the visible thread", () => {
    const markup = renderToStaticMarkup(
      <AIChat
        messages={[{ id: "user-1", role: "user", text: "What changed?" }]}
        status="streaming"
      />,
    );

    expect(markup).toContain('aria-label="Thinking"');
    expect(markup).toMatch(/<span[^>]*aria-hidden="true"[^>]*>Thinking<\/span>/);
  });

  it("creates a shuffled thinking-label cycle with every label exactly once", () => {
    const labels = [
      "Thinking",
      "Considering",
      "Exploring",
      "Working",
      "Composing",
      "Formulating",
      "Putting it together",
    ];
    const firstCycle = createThinkingLabelCycle(() => 0);
    const secondCycle = createThinkingLabelCycle(() => 0.99);

    expect(firstCycle[0]).toBe("Thinking");
    expect(firstCycle).toHaveLength(labels.length);
    expect(new Set(firstCycle)).toEqual(new Set(labels));
    expect(secondCycle).not.toEqual(firstCycle);
  });

  it("advances the thinking label every 2300 ms and stops after cleanup", async () => {
    vi.useFakeTimers();
    let cleanup: (() => void) | undefined;

    try {
      const aiChatModule = await vi.importActual<typeof import("@/components/kokonutui/ai-chat")>(
        "@/components/kokonutui/ai-chat",
      );
      const scheduleThinkingLabelCycle = Reflect.get(
        aiChatModule,
        "scheduleThinkingLabelCycle",
      ) as ((onAdvance: () => void) => () => void) | undefined;
      expect(scheduleThinkingLabelCycle).toBeTypeOf("function");
      if (!scheduleThinkingLabelCycle) return;

      const onAdvance = vi.fn();
      cleanup = scheduleThinkingLabelCycle(onAdvance);

      vi.advanceTimersByTime(2299);
      expect(onAdvance).not.toHaveBeenCalled();
      vi.advanceTimersByTime(1);
      expect(onAdvance).toHaveBeenCalledTimes(1);

      cleanup();
      cleanup = undefined;
      vi.advanceTimersByTime(2300);
      expect(onAdvance).toHaveBeenCalledTimes(1);
    } finally {
      cleanup?.();
      vi.useRealTimers();
    }
  });

  it("renders_the_answer_as_the_primary_narrative_without_duplicate_details", () => {
    const message = {
      id: "assistant-1",
      role: "assistant",
      content: answer.answer,
      metadata: { latticeAnswer: answer },
    };
    mocks.messages = [message];
    const markup = renderSurface();

    expect(getValidatedAnswerContext(message)).toEqual({
      messageId: "assistant-1",
      answer,
    });
    expect(getValidatedAnswerContext({
      id: "assistant-invalid",
      metadata: { latticeAnswer: { answer: "not a validated answer" } },
    })).toBeUndefined();
    expect(getValidatedAnswerContext({
      id: "assistant-unvalidated",
      metadata: { other: answer },
    })).toBeUndefined();
    const onAnswerContextAvailable = vi.fn();
    reportLatestValidatedAnswerContext([message as unknown as Message], onAnswerContextAvailable);
    expect(onAnswerContextAvailable).toHaveBeenCalledWith({
      messageId: "assistant-1",
      answer,
    });
    const onInvalidAnswerContextAvailable = vi.fn();
    reportLatestValidatedAnswerContext([{
      id: "assistant-invalid",
      role: "assistant",
      metadata: { latticeAnswer: { answer: "not validated" } },
    } as unknown as Message], onInvalidAnswerContextAvailable);
    expect(onInvalidAnswerContextAvailable).not.toHaveBeenCalled();

    expect(markup).toContain("The assembly is ready for review.");
    expect(markup).toContain(answer.answer);
    const assistantMarkup =
      markup.match(/<article class="lattice-assistant-message[^"]*">[\s\S]*?<\/article>/)?.[0] ?? "";
    expect(assistantMarkup).not.toContain("Why?");
    expect(assistantMarkup).not.toContain("Evidence and details");
    expect(assistantMarkup).not.toContain("The inspection passed.");
    expect(assistantMarkup).not.toContain("Review the release package.");
    expect(assistantMarkup).not.toContain("The latest supplier certificate is not available.");
    expect(assistantMarkup).not.toContain("Gearbox inspection record");
    expect(assistantMarkup).not.toContain("<details");

    expect(assistantMarkup).not.toContain('aria-label="Claims"');
    expect(assistantMarkup).not.toContain('aria-label="Recommendations"');
    expect(assistantMarkup).not.toContain('aria-label="Citations"');
    expect(assistantMarkup).not.toContain('aria-label="Uncertainties"');
  });

  it("renders copy and edit controls beneath each user question", () => {
    mocks.messages = [{
      id: "user-1",
      role: "user",
      content: "What changed?",
    }];

    const markup = renderSurface();

    expect(markup).toContain("What changed?");
    expect(markup).toContain('aria-label="Copy message"');
    expect(markup).toContain('aria-label="Edit message"');
    const copyAction =
      markup.match(/<button(?=[^>]*aria-label="Copy message")[^>]*>[\s\S]*?<\/button>/)?.[0] ?? "";
    const editAction =
      markup.match(/<button(?=[^>]*aria-label="Edit message")[^>]*>[\s\S]*?<\/button>/)?.[0] ?? "";
    expect(copyAction).toContain("rounded-full");
    expect(copyAction).toContain("dark:hover:bg-zinc-800");
    expect(copyAction).toContain("min-h-11");
    expect(copyAction).toContain("min-w-11");
    expect(copyAction).toContain(">Copy</span>");
    expect(copyAction).not.toContain('title="Copy message"');
    expect(editAction).toContain("rounded-full");
    expect(editAction).toContain("dark:hover:bg-zinc-800");
    expect(editAction).toContain("min-h-11");
    expect(editAction).toContain("min-w-11");
    expect(editAction).toContain(">Edit</span>");
    expect(editAction).not.toContain('title="Edit message"');
    expect(mocks.aiChatProps?.renderUserActions).toBeTypeOf("function");
  });

  it("prefills the composer with the selected user question for editing", () => {
    const setComposerText = vi.fn();

    prefillComposerFromUserMessage(
      { content: "What changed?" },
      setComposerText,
    );

    expect(setComposerText).toHaveBeenCalledWith("What changed?");
  });

  it("opens cited evidence for the answer in the existing support panel", () => {
    const onCitationSelect = vi.fn();
    const answerContext = { messageId: "assistant-1", answer };

    openAnswerSupport(answerContext, onCitationSelect);

    expect(onCitationSelect).toHaveBeenCalledWith({
      ...answerContext,
      citation: entityCitation,
    });
  });

  it("toggles answer feedback off when the selected reaction is pressed again", () => {
    expect(toggleAnswerFeedback(undefined, "helpful")).toBe("helpful");
    expect(toggleAnswerFeedback("helpful", "helpful")).toBeUndefined();
    expect(toggleAnswerFeedback("helpful", "not-helpful")).toBe("not-helpful");
  });

  it("keeps citations out of answer text and provides answer action controls", () => {
    const answerWithCitationMarker = {
      ...answer,
      answer: "The inspection passed (cite:entity:entity%3A1).",
    };
    mocks.messages = [{
      id: "assistant-cited",
      role: "assistant",
      content: answerWithCitationMarker.answer,
      metadata: { latticeAnswer: answerWithCitationMarker },
    }];

    const markup = renderSurface();
    const assistantMarkup =
      markup.match(/<article class="lattice-assistant-message[^"]*">[\s\S]*?<\/article>/)?.[0] ?? "";

    expect(assistantMarkup).toContain("The inspection passed.");
    expect(assistantMarkup).not.toContain("cite:entity:entity%3A1");
    expect(assistantMarkup).not.toContain("Gearbox inspection record");
    expect(assistantMarkup).not.toMatch(/<a(?:\s|>)/);
    expect(markup).toContain('aria-label="Good reply"');
    expect(markup).toContain('aria-label="Bad reply"');
    expect(markup).toContain('aria-label="Open cited evidence"');
    expect(markup).not.toContain('aria-label="Retry"');
  });

  it("keeps_answer_copy_left_aligned", () => {
    mocks.messages = [{
      id: "assistant-1",
      role: "assistant",
      content: answer.answer,
      metadata: { latticeAnswer: answer },
    }];

    const markup = renderSurface();
    const answerRule =
      markup.match(/\.lattice-copilot-chat \.copilot-answer-content \{([^}]*)\}/)?.[1] ?? "";

    expect(markup).toContain(answer.answer);
    expect(answerRule).toContain("text-align: left;");
    expect(answerRule).not.toContain("text-align: justify;");
  });

  it("accepts runtime disposition and diagnostic metadata on the existing answer message", () => {
    const runtimeAnswer: CopilotAnswer = {
      ...answer,
      runtime: {
        disposition: "Answer",
        contextPackageId: "context-1",
        semanticSupportStatus: "partial",
        issues: [{ code: "partial-evidence", claimId: "impact-1" }],
        completeness: "partial",
        issueCodes: ["application-summary-unavailable"],
        applicationSummaries: [{
          applicationKey: "SAP",
          status: "unavailable",
          summary: null,
          evidenceIds: [],
          sourceIds: [],
          omittedCandidateCount: 0,
        }],
        impactChains: [{
          status: "supported",
          edges: [{
            sourceApplication: "Windchill",
            sourceRecordId: "WT-100",
            targetApplication: "SAP",
            targetRecordId: "MAT-200",
            relationshipType: "material-association",
            basis: "Selected relationship envelope",
            status: "accepted",
            evidenceIds: ["edge-evidence"],
            sourceIds: ["source-citation"],
          }],
        }],
        unresolvedRelationshipGaps: [{
          sourceApplication: "Windchill",
          targetApplication: "Configit",
          status: "unresolved",
          reasonCode: "relationship-not-established",
        }],
      },
    };

    expect(getValidatedAnswerContext({
      id: "assistant-runtime",
      metadata: { latticeAnswer: runtimeAnswer },
    })).toEqual({
      messageId: "assistant-runtime",
      answer: runtimeAnswer,
    });
  });

  it("does_not_render_a_why_action", () => {
    const message = {
      id: "assistant-why",
      role: "assistant",
      content: answer.answer,
      metadata: { latticeAnswer: answer },
    };
    mocks.messages = [message];
    const assistantElement = LatticeAssistantMessage({
      message: message as never,
      onCitationSelect: defaultProps.onCitationSelect,
    }) as React.ReactElement<{ children?: React.ReactNode }>;
    const whyButton = React.Children.toArray(assistantElement.props.children).find(
      (child) => React.isValidElement(child) && child.type === "button",
    ) as React.ReactElement<{
      onClick?: () => void;
      "aria-label"?: string;
    }> | undefined;

    expect(whyButton).toBeUndefined();
  });

  it("keeps the assistant message slot stable when citation handlers change", () => {
    renderSurface();
    const firstAssistantContent = mocks.aiChatProps?.renderAssistantContent;
    const firstAssistantActions = mocks.aiChatProps?.renderAssistantActions;
    const firstUserActions = mocks.aiChatProps?.renderUserActions;

    renderSurface({ onCitationSelect: vi.fn() });

    expect(mocks.aiChatProps?.renderAssistantContent).toBe(firstAssistantContent);
    expect(mocks.aiChatProps?.renderAssistantActions).toBe(firstAssistantActions);
    expect(mocks.aiChatProps?.renderUserActions).toBe(firstUserActions);
  });

  it("hides unparsed assistant stream messages after submit but keeps restored and validated answers", () => {
    const restoredMessage = {
      id: "assistant-restored",
      role: "assistant",
      content: "A restored legacy answer.",
    };
    const streamMessage = {
      id: "assistant-stream",
      role: "assistant",
      content: "The raw generated response.",
    };
    const validatedMessage = {
      id: "assistant-validated",
      role: "assistant",
      content: "A generated response.",
      metadata: { latticeAnswer: answer },
    };
    const replayedValidatedMessage = {
      ...validatedMessage,
      id: "assistant-validated-replay",
    };
    const userMessage = { id: "user-current", role: "user", content: "Explain this." };

    expect(
      filterUnparsedAssistantMessages(
        [restoredMessage, userMessage, streamMessage, validatedMessage, replayedValidatedMessage],
        new Set([restoredMessage.id]),
        true,
      ),
    ).toEqual([restoredMessage, userMessage, validatedMessage]);
  });

  it("falls back to safe plain text when restored answer metadata is missing", () => {
    mocks.messages = [{
      id: "assistant-legacy",
      role: "assistant",
      content: "A restored answer without structured metadata.",
    }];

    const markup = renderSurface();

    expect(markup).toContain("A restored answer without structured metadata.");
    expect(markup).not.toContain("Evidence details");
  });

  it("does_not_render_the_fixed_follow_up_cue_strip", () => {
    const emptyThreadMarkup = renderSurface();

    expect(emptyThreadMarkup).not.toContain("Review follow-up suggestions");
    expect(emptyThreadMarkup).not.toContain(cue.title);
    expect(emptyThreadMarkup.match(/<details/g)).toBeNull();
    expect(mocks.suggestions).toBeNull();

    mocks.messages = [{ id: "existing-user", role: "user", content: "What changed?" }];
    const activeThreadMarkup = renderSurface();

    expect(activeThreadMarkup).not.toContain('aria-label="Review follow-up suggestions"');
    expect(activeThreadMarkup).not.toContain(`Follow-up · ${cue.title}`);
    expect(activeThreadMarkup).not.toContain(`aria-label="Dismiss ${cue.title}"`);
    expect(activeThreadMarkup).not.toContain(">Ask</button>");
    expect(activeThreadMarkup).not.toContain(cue.title);
    expect(activeThreadMarkup).not.toContain(cue.detail);
    expect(activeThreadMarkup).not.toContain("Review suggestions");
    expect(activeThreadMarkup.match(/<details/g)).toBeNull();
    expect(activeThreadMarkup).not.toContain('role="tab"');
    expect(mocks.suggestions).toBeNull();
  });

  it("disables the archived composer and review suggestions while explaining read-only state", () => {
    mocks.messages = [{ id: "archived-user", role: "user", content: "What changed?" }];
    const markup = renderSurface({ isArchived: true });

    expect(markup).toContain("disabled");
    expect(markup).not.toContain('aria-label="Edit message"');
    expect(mocks.aiChatProps?.disabled).toBe(true);
    expect(mocks.aiChatProps?.placeholder).toBe("This investigation is archived");
    expect(mocks.chatProps?.labels).toMatchObject({
      chatInputPlaceholder: "This investigation is archived",
    });
    expect(markup).not.toContain("Disclaimer");
    expect(markup).not.toContain("Review suggestions");
    expect(markup).not.toContain("Review follow-up suggestions");
    expect(mocks.suggestions).toBeNull();
  });

  it("does not show a stale thinking line for a restored thread without a submitted request", () => {
    mocks.isRunning = true;
    mocks.messages = [{ id: "active-user", role: "user", content: "What changed?" }];
    const markup = renderSurface();

    expect(markup).not.toContain('class="lattice-thought-line');
    expect(markup).not.toContain('role="status"');
    expect(markup).toContain('aria-label="Stop response"');
  });

  it("reads server failure metadata from the V2 RUN_ERROR event and exposes only a safe message", async () => {
    renderSurface();
    const onError = mocks.chatProps?.onError as (event: {
      error: Error;
      code: string;
      context: Record<string, unknown>;
    }) => void;

    onError({
      error: new Error("provider diagnostic: subscription token"),
      code: "agent_run_error_event",
      context: {
        event: {
          type: "RUN_ERROR",
          message: "provider diagnostic: subscription token",
          metadata: {
            retryable: true,
            requestMayHaveBeenBilled: false,
            validationIssue: "A required citation was missing.",
          },
        },
      },
    });

    expect(defaultProps.onFailure).toHaveBeenCalledWith({
      message: "The assistant could not complete a validated response. Check the conversation state before trying again.",
      retryable: true,
      requestMayHaveBeenBilled: false,
      validationIssue: "A required citation was missing.",
    });
  });

  it("clears a previous failure before submitting a new question", () => {
    renderSurface();
    const onError = mocks.chatProps?.onError as (event: {
      error: Error;
      code: string;
      context: Record<string, unknown>;
    }) => void;

    onError({
      error: new Error("request failed"),
      code: "agent_run_error_event",
      context: {
        event: {
          type: "RUN_ERROR",
          metadata: { retryable: false, requestMayHaveBeenBilled: true },
        },
      },
    });
    defaultProps.onFailure.mockClear();
    mocks.aiChatProps?.onSend?.("Ask a different question");

    expect(mocks.submitMessage).toHaveBeenCalledWith("Ask a different question");
    expect(defaultProps.onFailure).toHaveBeenCalledWith(undefined);
    expect(JSON.stringify(defaultProps.onFailure.mock.calls)).not.toContain("subscription token");
  });

  it.each([
    ["ambiguous metadata", { retryable: false, requestMayHaveBeenBilled: false }, false, false],
    ["potentially billed error", { retryable: true, requestMayHaveBeenBilled: true }, false, true],
    ["missing billing classification", { retryable: true }, false, true],
  ])("does not permit retry for %s", (_label, metadata, retryable, requestMayHaveBeenBilled) => {
    renderSurface();
    const onError = mocks.chatProps?.onError as (event: {
      error: Error;
      code: string;
      context: Record<string, unknown>;
    }) => void;

    onError({
      error: new Error("diagnostic detail"),
      code: "agent_run_error_event",
      context: { event: { metadata } },
    });

    expect(defaultProps.onFailure).toHaveBeenCalledWith(expect.objectContaining({
      retryable,
      requestMayHaveBeenBilled,
    }));
    expect(JSON.stringify(defaultProps.onFailure.mock.calls)).not.toContain("diagnostic detail");
  });

  it("renders the retry control only for server-approved, not-billed failures and reruns the existing user message", () => {
    const failure = {
      message: "A sanitized failure.",
      retryable: true,
      requestMayHaveBeenBilled: false,
    };
    const agent = {
      messages: [
        { id: "older-user", role: "user" },
        { id: "assistant-before", role: "assistant" },
        { id: "same-user-message-id", role: "user" },
      ],
      isRunning: false,
    };
    const copilotkit = { runAgent: vi.fn().mockResolvedValue(undefined) };
    const markup = renderToStaticMarkup(
      <CopilotKitRetryControl
        failure={failure}
        agent={agent as never}
        copilotkit={copilotkit as never}
        isAgentReady
      />,
    );
    const control = CopilotKitRetryControl({
      failure,
      agent: agent as never,
      copilotkit: copilotkit as never,
      isAgentReady: true,
    });
    const retryButton = React.Children.toArray(
      (control as React.ReactElement<{ children: React.ReactNode }>).props.children,
    ).find((child) => React.isValidElement(child) && child.type === "button") as
      React.ReactElement<{ onClick?: () => void }> | undefined;

    expect(markup).toContain("Try again");
    retryButton?.props.onClick?.();
    expect(copilotkit.runAgent).toHaveBeenCalledWith({ agent });
    expect(agent.messages.map((message) => message.id)).toEqual([
      "older-user",
      "assistant-before",
      "same-user-message-id",
    ]);
    expect(agent.messages.at(-1)?.id).toBe("same-user-message-id");
  });

  it.each([
    ["ambiguous", { retryable: false, requestMayHaveBeenBilled: false }],
    ["potentially billed", { retryable: true, requestMayHaveBeenBilled: true }],
    ["billing status missing", { retryable: true, requestMayHaveBeenBilled: undefined }],
  ])("does not render a retry control for %s failures", (_label, failure) => {
    const control = CopilotKitRetryControl({
      failure: { message: "Safe failure", ...failure } as never,
      agent: mocks.agent as never,
      copilotkit: mocks.copilotkit as never,
      isAgentReady: true,
    });

    expect(control).toBeNull();
    expect(mocks.copilotkit?.runAgent).not.toHaveBeenCalled();
  });
});
