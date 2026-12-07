"use client";

import {
  CopilotChat,
  CopilotChatMessageView,
  CopilotKitProvider,
  useAgent,
  useConfigureSuggestions,
  useCopilotKit,
} from "@copilotkit/react-core/v2";
import type {
  CopilotChatAssistantMessageProps,
  CopilotChatMessageViewProps,
} from "@copilotkit/react-core/v2";
import type { CopilotChatAssistantMessage } from "@copilotkit/react-core/v2";
import type { Message } from "@ag-ui/client";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from "react";
import type { ComponentProps, ReactNode } from "react";
import { ThinkingOrb } from "thinking-orbs";
import type { CopilotAnswer, CopilotCitation } from "../copilot/contracts";
import type { InvestigationReviewCue } from "../copilot/review-cues";
import { CopilotAnswerContent } from "./CopilotAnswerContent";
import ThoughtLine from "./ThoughtLine";

// The runner module also imports server-only storage, so the client mirrors its ID separator.
const THREAD_SEPARATOR = "--";
const EMPTY_MESSAGE_ID_SET: ReadonlySet<string> = new Set();
const ARCHIVED_MESSAGE = "This investigation is archived";
const SAFE_FAILURE_MESSAGE =
  "The assistant could not complete a validated response. Check the conversation state before trying again.";

export interface CopilotRunFailure {
  message: string;
  retryable: boolean;
  requestMayHaveBeenBilled: boolean;
  validationIssue?: string;
}

export interface CopilotAnswerContext {
  messageId: string;
  answer: CopilotAnswer;
}

export interface CopilotCitationSelection extends CopilotAnswerContext {
  citation: CopilotCitation;
}

export type SafeSubmitMessage = (value: string) => void;

export interface CopilotKitChatSurfaceProps {
  investigationId: string;
  snapshotRevision: number;
  threadId: string;
  isArchived: boolean;
  cues: readonly InvestigationReviewCue[];
  onAnswerContextAvailable(context: CopilotAnswerContext): void;
  onCitationSelect(selection: CopilotCitationSelection): void;
  onSubmitMessageAvailable(submitMessage: SafeSubmitMessage | undefined): void;
  onRunStateChange(isRunning: boolean): void;
  onFailure(failure: CopilotRunFailure | undefined): void;
  onDismissCue(cueId: string): void;
}

interface ChatSurfaceContextValue {
  isArchived: boolean;
  isRunning: boolean;
  isConnecting: boolean;
  onAnswerContextAvailable: CopilotKitChatSurfaceProps["onAnswerContextAvailable"];
  onCitationSelect: CopilotKitChatSurfaceProps["onCitationSelect"];
  cues: readonly InvestigationReviewCue[];
  onDismissCue: CopilotKitChatSurfaceProps["onDismissCue"];
  onSubmitMessageAvailable: CopilotKitChatSurfaceProps["onSubmitMessageAvailable"];
  onRunStateChange: CopilotKitChatSurfaceProps["onRunStateChange"];
  onFailure: CopilotKitChatSurfaceProps["onFailure"];
  requestPending: boolean;
  suppressUnparsedAssistantMessages: boolean;
  previousAssistantMessageIds: ReadonlySet<string>;
  threadToken: string;
  submitMessage?: (value: string) => void;
  clearFailure(): void;
}

const ChatSurfaceContext = createContext<ChatSurfaceContextValue | null>(null);

const latestUserMessageFilter = (messages: Message[]): Message[] => {
  const latestUserMessage = [...messages].reverse().find((message) => message.role === "user");
  return latestUserMessage ? [latestUserMessage] : [];
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function isStringArray(value: unknown): value is string[] {
  return Array.isArray(value) && value.every((item) => typeof item === "string");
}

const citationKinds = new Set<CopilotCitation["kind"]>([
  "entity",
  "relationship",
  "evidence",
  "finding",
  "source",
  "evaluation",
]);

function isCitation(value: unknown): value is CopilotCitation {
  if (!isRecord(value) || typeof value.citationId !== "string" || typeof value.label !== "string")
    return false;
  if (typeof value.kind !== "string" || !citationKinds.has(value.kind as CopilotCitation["kind"]))
    return false;
  return ["source", "nativeId", "summary", "deepLink"].every((key) => value[key] === undefined || typeof value[key] === "string");
}

function isCopilotAnswer(value: unknown): value is CopilotAnswer {
  const runtime = isRecord(value) && value.runtime !== undefined
    ? value.runtime
    : undefined;
  const validRuntime = runtime === undefined || (
    isRecord(runtime) &&
    ["Answer", "Clarify", "Abstain", "Deny", "Unavailable", "Failed"].includes(String(runtime.disposition)) &&
    (runtime.contextPackageId === undefined || typeof runtime.contextPackageId === "string") &&
    (runtime.diagnosticCode === undefined || typeof runtime.diagnosticCode === "string") &&
    (runtime.semanticSupportStatus === undefined || typeof runtime.semanticSupportStatus === "string") &&
    (runtime.issues === undefined || (
      Array.isArray(runtime.issues) &&
      runtime.issues.every((issue) =>
        isRecord(issue) &&
        typeof issue.code === "string" &&
        (issue.claimId === undefined || issue.claimId === null || typeof issue.claimId === "string"),
      )
    ))
  );
  if (!isRecord(value) ||
      typeof value.answer !== "string" ||
      !Array.isArray(value.claims) ||
      !Array.isArray(value.recommendations) ||
      !isStringArray(value.uncertainties) ||
      !isStringArray(value.followUpQuestions) ||
      !Number.isSafeInteger(value.snapshotRevision) ||
      Number(value.snapshotRevision) < 1 ||
      !validRuntime ||
      (value.citations !== undefined &&
        (!Array.isArray(value.citations) || !value.citations.every(isCitation)))) {
    return false;
  }

  const validClaims = value.claims.every((claim) =>
    isRecord(claim) &&
    typeof claim.text === "string" &&
    (claim.kind === "fact" || claim.kind === "hypothesis") &&
    isStringArray(claim.citationIds));
  const validRecommendations = value.recommendations.every((recommendation) =>
    isRecord(recommendation) &&
    typeof recommendation.text === "string" &&
    typeof recommendation.rationale === "string" &&
    isStringArray(recommendation.citationIds) &&
    typeof recommendation.approvalRequired === "boolean");

  return validClaims && validRecommendations;
}

export function getValidatedAnswerContext(message: {
  id?: unknown;
  metadata?: unknown;
}): CopilotAnswerContext | undefined {
  if (typeof message.id !== "string" || message.id.length === 0) return undefined;
  const metadata = isRecord(message.metadata) ? message.metadata : undefined;
  const answer = isCopilotAnswer(metadata?.latticeAnswer) ? metadata.latticeAnswer : undefined;
  return answer ? { messageId: message.id, answer } : undefined;
}

export function reportLatestValidatedAnswerContext(
  messages: readonly Message[],
  onAnswerContextAvailable: CopilotKitChatSurfaceProps["onAnswerContextAvailable"],
): void {
  for (const message of [...messages].reverse()) {
    if (message.role !== "assistant") continue;
    const answerContext = getValidatedAnswerContext(message);
    if (!answerContext) continue;
    onAnswerContextAvailable(answerContext);
    return;
  }
}

export function filterUnparsedAssistantMessages<T extends {
  id?: unknown;
  role: string;
  metadata?: unknown;
}>(
  messages: readonly T[],
  previousAssistantMessageIds: ReadonlySet<string>,
  suppressUnparsedAssistantMessages: boolean,
): T[] {
  if (!suppressUnparsedAssistantMessages) return [...messages];

  const seenValidatedAnswers = new Set<string>();
  return messages.filter((message) => {
    if (message.role !== "assistant" || typeof message.id !== "string") return true;
    if (previousAssistantMessageIds.has(message.id)) {
      return true;
    }
    const answerContext = getValidatedAnswerContext(message);
    if (!answerContext) return false;
    const answerKey = JSON.stringify(answerContext.answer);
    if (seenValidatedAnswers.has(answerKey)) return false;
    seenValidatedAnswers.add(answerKey);
    return true;
  });
}

type LatticeAssistantMessageProps = CopilotChatAssistantMessageProps & {
  onCitationSelect: CopilotKitChatSurfaceProps["onCitationSelect"];
};

export function LatticeAssistantMessage({
  message,
  onCitationSelect,
  className,
}: LatticeAssistantMessageProps) {
  const answerContext = getValidatedAnswerContext(message);
  const answer = answerContext?.answer;
  const fallbackText = typeof message.content === "string" ? message.content : "";

  if (!answerContext || !answer) {
    return (
      <article className={`lattice-assistant-message ${className ?? ""}`}>
        <CopilotAnswerContent
          content={fallbackText}
          onCitationSelect={onCitationSelect}
        />
      </article>
    );
  }

  return (
    <article className={`lattice-assistant-message ${className ?? ""}`}>
      <CopilotAnswerContent
        content={answer.answer}
        answerContext={answerContext}
        onCitationSelect={onCitationSelect}
      />
    </article>
  );
}

function LatticeAssistantMessageSlot(props: CopilotChatAssistantMessageProps) {
  const context = useContext(ChatSurfaceContext);
  return (
    <LatticeAssistantMessage
      {...props}
      onCitationSelect={context?.onCitationSelect ?? (() => undefined)}
    />
  );
}

function NoChatCursor() {
  return <span className="hidden" aria-hidden="true" />;
}

function LatticeWelcomeScreen({
  input,
}: {
  input: ReactNode;
}) {
  return (
    <section className="lattice-copilot-welcome mx-auto flex min-h-0 w-full max-w-2xl flex-1 flex-col gap-4 px-4 py-6 sm:px-6">
      <div>
        <h2 className="text-xl font-semibold tracking-tight text-[var(--lattice-text)]">
          Grounded in this investigation
        </h2>
        <p className="mt-2 max-w-prose text-sm leading-6 text-[var(--lattice-text-muted)]">
          Ask about the selected evidence, source coverage, or a relationship. Answers cite the saved snapshot.
        </p>
      </div>
      <div className="lattice-copilot-welcome-input w-full min-w-0">
        {input}
      </div>
    </section>
  );
}

function LatticeMessageView(props: CopilotChatMessageViewProps) {
  const context = useContext(ChatSurfaceContext);
  const isRunning = Boolean(props.isRunning && context?.requestPending);
  const [thoughtDuration, setThoughtDuration] = useState<number>();
  const runStartedAt = useRef<number | undefined>(undefined);
  const renderedThread = useRef(context?.threadToken);
  const visibleMessages = useMemo(
    () => filterUnparsedAssistantMessages(
      props.messages ?? [],
      context?.previousAssistantMessageIds ?? EMPTY_MESSAGE_ID_SET,
      context?.suppressUnparsedAssistantMessages ?? false,
    ),
    [
      context?.previousAssistantMessageIds,
      context?.suppressUnparsedAssistantMessages,
      props.messages,
    ],
  );

  useEffect(() => {
    if (renderedThread.current === context?.threadToken) return;
    renderedThread.current = context?.threadToken;
    runStartedAt.current = undefined;
    setThoughtDuration(undefined);
  }, [context?.threadToken]);

  useEffect(() => {
    if (isRunning) {
      if (runStartedAt.current === undefined) {
        runStartedAt.current = performance.now();
        setThoughtDuration(undefined);
      }
      return;
    }

    if (runStartedAt.current !== undefined) {
      setThoughtDuration((performance.now() - runStartedAt.current) / 1_000);
      runStartedAt.current = undefined;
    }
  }, [isRunning]);

  return (
    <div className="lattice-copilot-message-content flex min-h-0 flex-1 flex-col justify-end">
      <CopilotChatMessageView
        {...props}
        messages={visibleMessages}
        assistantMessage={LatticeAssistantMessageSlot as typeof CopilotChatAssistantMessage}
        cursor={NoChatCursor}
      />
      {isRunning || thoughtDuration !== undefined ? (
        <ThoughtLine
          className="lattice-thought-line"
          label="Thinking…"
          doneLabel="Thought for"
          glyph={<ThinkingOrb state="working" size={20} aria-hidden="true" />}
          steps={[]}
          collapsible={false}
          working={isRunning}
          elapsed={isRunning ? undefined : thoughtDuration}
          color="var(--foreground)"
          glyphColor="var(--lattice-color-turquoise)"
          fontSize={14}
          showTimer
          shimmer
        />
      ) : null}
    </div>
  );
}

type ChatViewProps = ComponentProps<typeof CopilotChat.View>;

function LatticeChatView(props: ChatViewProps) {
  const context = useContext(ChatSurfaceContext);
  const isRunning = Boolean(props.isRunning);
  const isConnecting = Boolean(props.isConnecting);
  const [requestPending, setRequestPending] = useState(false);
  const [suppressUnparsedAssistantMessages, setSuppressUnparsedAssistantMessages] = useState(false);
  const [previousAssistantMessageIds, setPreviousAssistantMessageIds] =
    useState<ReadonlySet<string>>(() => new Set());
  const messagesRef = useRef(props.messages ?? []);
  const submittedAssistantIds = useRef(new Set<string>());
  const awaitingAnswerReveal = useRef(false);
  const runStarted = useRef(false);
  const renderedThread = useRef(context?.threadToken);
  useEffect(() => {
    messagesRef.current = props.messages ?? [];
  }, [props.messages]);
  const shouldSuppressSelectedThreadWelcome =
    Boolean(props.isConnecting) || (props.messages?.length ?? 0) > 0;
  const onSubmitMessage = props.onSubmitMessage;

  const onAnswerContextAvailable = context?.onAnswerContextAvailable;
  useEffect(() => {
    if (onAnswerContextAvailable) {
      reportLatestValidatedAnswerContext(props.messages ?? [], onAnswerContextAvailable);
    }
  }, [onAnswerContextAvailable, props.messages]);

  useEffect(() => {
    context?.onRunStateChange(isRunning);
    if (isRunning) {
      context?.clearFailure();
      context?.onFailure(undefined);
    }
  }, [context, isRunning]);

  useEffect(() => {
    if (renderedThread.current === context?.threadToken) return;
    renderedThread.current = context?.threadToken;
    setRequestPending(false);
    setSuppressUnparsedAssistantMessages(false);
    setPreviousAssistantMessageIds(new Set());
    submittedAssistantIds.current.clear();
    awaitingAnswerReveal.current = false;
    runStarted.current = false;
  }, [context?.threadToken]);

  useEffect(() => {
    if (isRunning) runStarted.current = true;
    if (!awaitingAnswerReveal.current || isRunning || !runStarted.current) return;

    const answerMessage = [...(props.messages ?? [])].reverse().find((message) =>
      message.role === "assistant" &&
      typeof message.id === "string" &&
      !submittedAssistantIds.current.has(message.id) &&
      getValidatedAnswerContext(message) !== undefined,
    );

    if (answerMessage && typeof answerMessage.id === "string") {
    }
    setRequestPending(false);
    setSuppressUnparsedAssistantMessages(true);
    awaitingAnswerReveal.current = false;
    submittedAssistantIds.current.clear();
    runStarted.current = false;
  }, [isRunning, props.messages]);

  const handleSubmit = useCallback((value: string) => {
    if (!context?.isArchived && value.trim()) {
      submittedAssistantIds.current = new Set(
        messagesRef.current
          .filter((message) => message.role === "assistant" && typeof message.id === "string")
          .map((message) => message.id),
      );
      setPreviousAssistantMessageIds(new Set(submittedAssistantIds.current));
      setSuppressUnparsedAssistantMessages(true);
      awaitingAnswerReveal.current = true;
      runStarted.current = false;
      setRequestPending(true);
      onSubmitMessage?.(value);
    }
  }, [context?.isArchived, onSubmitMessage]);
  const onSubmitMessageAvailable = context?.onSubmitMessageAvailable;
  useEffect(() => {
    onSubmitMessageAvailable?.(
      isRunning || isConnecting ? undefined : handleSubmit,
    );
    return () => onSubmitMessageAvailable?.(undefined);
  }, [handleSubmit, isConnecting, isRunning, onSubmitMessageAvailable]);
  const chatContext = useMemo(() => context ? {
    ...context,
    isRunning,
    isConnecting,
    requestPending,
    suppressUnparsedAssistantMessages,
    previousAssistantMessageIds,
    submitMessage: handleSubmit,
  } : null, [
    context,
    handleSubmit,
    isConnecting,
    isRunning,
    previousAssistantMessageIds,
    requestPending,
    suppressUnparsedAssistantMessages,
  ]);

  return (
    <ChatSurfaceContext.Provider value={chatContext}>
      <div className="flex h-full min-h-0 flex-col">
        {isConnecting ? (
          <div
            className="flex min-h-11 shrink-0 items-center gap-2 px-4 py-2 text-sm text-[var(--lattice-text-muted)]"
            role="status"
            aria-live="polite"
          >
            <ThinkingOrb state="connecting" size={20} aria-hidden="true" />
            <span>Restoring this conversation…</span>
          </div>
        ) : null}
        <CopilotChat.View
          {...props}
          className="min-h-0 flex-1"
          messageView={LatticeMessageView as typeof CopilotChatMessageView}
          onSubmitMessage={handleSubmit}
          input={{
            textArea: {
              disabled: (context?.isArchived ?? false) || isConnecting,
              "aria-label": "Ask about this investigation",
            },
            showDisclaimer: false,
          }}
          hasExplicitThreadId={Boolean(
            props.hasExplicitThreadId && shouldSuppressSelectedThreadWelcome,
          )}
          welcomeScreen={LatticeWelcomeScreen}
        />
      </div>
    </ChatSurfaceContext.Provider>
  );
}

function recordFailure(
  event: { error: Error; context: Record<string, unknown> },
): CopilotRunFailure {
  const runError = isRecord(event.context.event) ? event.context.event : {};
  const metadata = [
    runError.metadata,
    event.context.metadata,
    event.context.errorMetadata,
  ].find(isRecord) ?? {};
  const serverRetryable = metadata.retryable === true;
  const requestMayHaveBeenBilled = metadata.requestMayHaveBeenBilled !== false;
  const retryable = serverRetryable && !requestMayHaveBeenBilled;
  const validationIssue =
    typeof metadata.validationIssue === "string" &&
    metadata.validationIssue.length > 0 &&
    metadata.validationIssue.length <= 160
      ? metadata.validationIssue
      : undefined;

  return {
    message: SAFE_FAILURE_MESSAGE,
    retryable,
    requestMayHaveBeenBilled,
    ...(validationIssue ? { validationIssue } : {}),
  };
}

type RetryAgent = ReturnType<typeof useAgent>["agent"];
type CopilotKitClient = ReturnType<typeof useCopilotKit>["copilotkit"];

interface CopilotKitRetryControlProps {
  failure: CopilotRunFailure;
  agent: RetryAgent;
  copilotkit: CopilotKitClient;
  isAgentReady: boolean;
}

export function CopilotKitRetryControl({
  failure,
  agent,
  copilotkit,
  isAgentReady,
}: CopilotKitRetryControlProps) {
  if (failure.retryable !== true || failure.requestMayHaveBeenBilled !== false) return null;

  const hasPreviousUserMessage = [...agent.messages].reverse().some((message) => message.role === "user");
  if (!hasPreviousUserMessage) return null;

  return (
    <div className="flex justify-end px-3 py-2">
      <button
        type="button"
        className="min-h-11 rounded-md border border-[var(--lattice-color-electric-blue)] bg-[var(--lattice-color-electric-blue)] px-3 py-2 text-sm font-medium text-white hover:bg-[var(--lattice-color-steel-grey)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--lattice-focus-ring)] disabled:cursor-not-allowed disabled:opacity-60 dark:border-[var(--lattice-color-turquoise)] dark:bg-[var(--lattice-color-turquoise)] dark:text-[var(--lattice-color-deep-blue)] dark:hover:bg-[var(--lattice-color-white)]"
        disabled={!isAgentReady || agent.isRunning}
        onClick={() => {
          if (!isAgentReady || agent.isRunning) return;
          void copilotkit.runAgent({ agent });
        }}
      >
        Try again
      </button>
    </div>
  );
}

function CopilotKitChatContents(props: CopilotKitChatSurfaceProps) {
  const { agent, isReady: isAgentReady } = useAgent();
  const { copilotkit } = useCopilotKit();
  const { onFailure } = props;
  const [failure, setFailure] = useState<CopilotRunFailure>();
  useConfigureSuggestions(null, []);

  const context = useMemo<ChatSurfaceContextValue>(() => ({
    isArchived: props.isArchived,
    isRunning: false,
    isConnecting: false,
    requestPending: false,
    suppressUnparsedAssistantMessages: false,
    previousAssistantMessageIds: EMPTY_MESSAGE_ID_SET,
    threadToken: `${props.investigationId}${THREAD_SEPARATOR}${props.threadId}`,
    onAnswerContextAvailable: props.onAnswerContextAvailable,
    onCitationSelect: props.onCitationSelect,
    cues: props.cues,
    onDismissCue: props.onDismissCue,
    onSubmitMessageAvailable: props.onSubmitMessageAvailable,
    onRunStateChange: props.onRunStateChange,
    onFailure: props.onFailure,
    clearFailure: () => setFailure(undefined),
  }), [
    props.isArchived,
    props.investigationId,
    props.threadId,
    props.onAnswerContextAvailable,
    props.onCitationSelect,
    props.cues,
    props.onDismissCue,
    props.onSubmitMessageAvailable,
    props.onFailure,
    props.onRunStateChange,
  ]);
  const handleError = useCallback((event: {
      error: Error;
      code: string;
      context: Record<string, unknown>;
    }) => {
    const nextFailure = recordFailure(event);
    setFailure(nextFailure);
    onFailure(nextFailure);
  }, [onFailure]);

  return (
    <ChatSurfaceContext.Provider value={context}>
      <div className="lattice-copilot-chat flex h-full min-h-0 w-full flex-col overflow-hidden bg-[var(--lattice-surface)] text-[var(--lattice-text)]">
        <CopilotChat
          className="h-full min-h-0 w-full"
          threadId={`${props.investigationId}${THREAD_SEPARATOR}${props.threadId}`}
          chatView={LatticeChatView}
          labels={{
            chatInputPlaceholder: props.isArchived
              ? ARCHIVED_MESSAGE
              : "Ask a question about this investigation",
          }}
          inspectorTools={false}
          onError={handleError as ComponentProps<typeof CopilotChat>["onError"]}
        />
        {failure ? (
          <CopilotKitRetryControl
            failure={failure}
            agent={agent}
            copilotkit={copilotkit}
            isAgentReady={isAgentReady}
          />
        ) : null}
      </div>
      <style>{`
        .lattice-copilot-chat [data-copilotkit] {
          --font-sans: var(--font-dm-sans), "DM Sans", sans-serif;
          --background: var(--lattice-surface);
          --foreground: var(--lattice-text);
          --card: var(--lattice-surface);
          --card-foreground: var(--lattice-text);
          --popover: var(--lattice-surface);
          --popover-foreground: var(--lattice-text);
          --primary: var(--lattice-color-electric-blue);
          --primary-foreground: var(--lattice-color-white);
          --secondary: var(--lattice-surface-subtle);
          --secondary-foreground: var(--lattice-text);
          --muted: var(--lattice-surface-subtle);
          --muted-foreground: var(--lattice-text-muted);
          --accent: var(--lattice-surface-subtle);
          --accent-foreground: var(--lattice-text);
          --border: var(--lattice-border);
          --input: var(--lattice-border);
          --ring: var(--lattice-focus-ring);
          --destructive: #b91c1c;
          --destructive-foreground: #ffffff;
          --radius: 0.5rem;
          color: var(--lattice-text);
        }
        .dark .lattice-copilot-chat [data-copilotkit] {
          --background: var(--lattice-color-deep-blue);
          --foreground: var(--lattice-color-white);
          --card: var(--lattice-color-deep-blue);
          --card-foreground: var(--lattice-color-white);
          --popover: var(--lattice-color-deep-blue);
          --popover-foreground: var(--lattice-color-white);
          --primary: var(--lattice-color-turquoise);
          --primary-foreground: var(--lattice-color-deep-blue);
          --secondary: var(--lattice-surface-subtle);
          --secondary-foreground: var(--lattice-color-white);
          --muted: var(--lattice-surface-subtle);
          --muted-foreground: var(--lattice-text-muted);
          --accent: var(--lattice-surface-subtle);
          --accent-foreground: var(--lattice-color-white);
          --border: var(--lattice-border);
          --input: var(--lattice-border);
          --ring: var(--lattice-focus-ring);
          --destructive: #ef4444;
          --destructive-foreground: #ffffff;
          color: var(--lattice-color-white);
        }
        .lattice-copilot-chat [data-copilotkit] :focus-visible {
          outline: 2px solid var(--lattice-focus-ring);
          outline-offset: 2px;
        }
        .lattice-copilot-chat [data-copilotkit] button {
          min-height: 2.75rem;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput {
          background: var(--background);
          border: 1px solid var(--input);
          border-radius: 1.15rem;
          box-shadow: 0 2px 6px rgb(15 23 42 / 0.08);
          transition: border-color 180ms ease-out, box-shadow 180ms ease-out;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput:focus-within {
          border-color: var(--lattice-focus-ring);
          outline: 2px solid var(--lattice-focus-ring);
          outline-offset: 2px;
        }
        .lattice-copilot-chat [data-testid="copilot-chat-input"] > div[data-layout="compact"] {
          grid-template-columns: 0 minmax(0, 1fr) auto;
          gap: 0.5rem;
          padding: 0.5rem 0.5rem 0.5rem 1rem;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput [data-testid="copilot-chat-textarea"] {
          min-height: 3rem;
          color: var(--foreground);
          padding-block: 0.75rem;
          line-height: 1.5;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput [data-testid="copilot-chat-textarea"]:focus-visible {
          outline: none;
          box-shadow: none;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput [data-testid="copilot-add-menu-button"] {
          display: none;
        }
        .lattice-copilot-chat [data-copilotkit] [aria-label="Send message"],
        .lattice-copilot-chat [data-copilotkit] [aria-label="Stop generating"] {
          width: 2.75rem;
          min-width: 2.75rem;
          height: 2.75rem;
          border-radius: 0.8rem;
        }
        .lattice-copilot-chat [data-copilotkit] .lattice-copilot-welcome {
          justify-content: safe center;
          overflow-y: auto;
        }
        .lattice-copilot-chat [data-copilotkit] .lattice-copilot-welcome-input [class*="max-w-3xl"] {
          width: 100%;
          min-width: 0;
        }
        .lattice-copilot-chat [data-testid="copilot-chat"] > div > div:has([data-testid="copilot-scroll-content"]) {
          display: flex;
          flex: 1 1 auto;
          flex-direction: column;
          min-height: 0;
        }
        .lattice-copilot-chat [data-testid="copilot-chat"] div:has(> [data-testid="copilot-scroll-content"]) {
          display: flex;
          flex: 1 0 auto;
          flex-direction: column;
        }
        .lattice-copilot-chat [data-testid="copilot-chat"] [data-testid="copilot-scroll-content"] {
          display: flex;
          flex: 1 0 auto;
          flex-direction: column;
          align-items: stretch;
          padding-top: 1rem;
        }
        .lattice-copilot-chat [data-testid="copilot-chat"] [data-testid="copilot-scroll-content"] > div:has(> .lattice-copilot-message-content) {
          display: flex;
          flex: 1 0 auto;
          flex-direction: column;
          width: 100%;
          max-width: none;
          margin-inline: 0;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitUserMessage {
          background: transparent;
          display: flex !important;
          width: 100%;
          max-width: 100%;
          align-items: flex-end !important;
          margin: 0.75rem 0 1.5rem;
          padding: 0 !important;
          border: 0;
          box-shadow: none;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitAssistantMessage {
          width: 100%;
          max-width: 100%;
          align-items: flex-start !important;
          margin: 0 0 1.5rem;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitUserMessage > [class*="bg-muted"] {
          align-self: flex-end;
          width: fit-content;
          max-width: min(82%, 40rem);
          background: color-mix(in srgb, var(--foreground) 5%, var(--background));
          border: 1px solid color-mix(in srgb, var(--foreground) 13%, transparent);
          border-radius: 1rem 1rem 0.25rem 1rem;
          color: var(--foreground);
          line-height: 1.65;
          padding: 0.8rem 1rem;
        }
        .lattice-copilot-chat .lattice-assistant-message {
          width: 85%;
          max-width: none;
          align-self: flex-start;
          margin: 0;
          text-align: left;
        }
        .lattice-copilot-chat .copilot-answer-content {
          width: 100%;
          max-width: none;
          text-align: justify;
          text-justify: inter-word;
        }
        .lattice-copilot-chat .lattice-thought-line {
          width: 100%;
          max-width: none;
          align-self: flex-start;
          margin: 0.25rem 0 0.75rem;
          padding-inline: 0.25rem;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitMarkdown {
          color: var(--foreground);
          line-height: 1.75;
        }
        @media (prefers-reduced-motion: reduce) {
          .lattice-copilot-chat [data-copilotkit] *,
          .lattice-copilot-chat [data-copilotkit] *::before,
          .lattice-copilot-chat [data-copilotkit] *::after {
            animation-duration: 0.01ms !important;
            animation-iteration-count: 1 !important;
            scroll-behavior: auto !important;
            transition-duration: 0.01ms !important;
          }
        }
      `}</style>
    </ChatSurfaceContext.Provider>
  );
}

export function CopilotKitChatSurface(props: CopilotKitChatSurfaceProps) {
  const { investigationId, snapshotRevision, ...chatProps } = props;

  return (
    <CopilotKitProvider
      runtimeUrl="/api/lattice/copilotkit"
      properties={{ snapshotRevision }}
      messageFilter={latestUserMessageFilter}
      enableInspector={false}
      showIntelligenceIndicator={false}
    >
      <CopilotKitChatContents
        {...chatProps}
        investigationId={investigationId}
        snapshotRevision={snapshotRevision}
      />
    </CopilotKitProvider>
  );
}
