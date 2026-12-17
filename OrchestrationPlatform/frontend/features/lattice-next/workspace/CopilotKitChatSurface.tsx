"use client";

import {
  CopilotChat,
  CopilotKitProvider,
  contentToText,
  useAgent,
  useConfigureSuggestions,
  useCopilotKit,
} from "@copilotkit/react-core/v2";
import type {
  CopilotChatAssistantMessageProps,
  CopilotChatUserMessageProps,
} from "@copilotkit/react-core/v2";
import type { Message } from "@ag-ui/client";
import {
  IconCopy,
  IconEdit,
  IconFileSearch,
  IconThumbDown,
  IconThumbDownFilled,
  IconThumbUp,
  IconThumbUpFilled,
} from "@tabler/icons-react";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from "react";
import type { ComponentProps } from "react";
import { AISuggestionChips } from "@/components/kokonutui/ai-suggestions";
import type { Suggestion } from "@/components/kokonutui/ai-suggestions";
import AIChat, {
  chatActionButtonClassName,
  ChatActionTooltip,
} from "@/components/kokonutui/ai-chat";
import type { ChatMessage, ChatMessageSlotProps, ChatStatus } from "@/components/kokonutui/ai-chat";
import { ThinkingOrb } from "thinking-orbs";
import type { LatticeSource } from "../discovery/contracts";
import type { CopilotAnswer, CopilotCitation } from "../copilot/contracts";
import type { InvestigationReviewCue } from "../copilot/review-cues";
import { CopilotAnswerContent } from "./CopilotAnswerContent";

// The runner module also imports server-only storage, so the client mirrors its ID separator.
const THREAD_SEPARATOR = "--";
const EMPTY_MESSAGE_ID_SET: ReadonlySet<string> = new Set();
const EMPTY_MESSAGE_MAP: ReadonlyMap<string, Message> = new Map();
const ARCHIVED_MESSAGE = "This investigation is archived";
const SAFE_FAILURE_MESSAGE =
  "The assistant could not complete a validated response. Check the conversation state before trying again.";
const APPLICATION_STARTERS: readonly { source: LatticeSource; text: string }[] = [
  { source: "windchill", text: "What Windchill parts or changes are in this investigation?" },
  { source: "teamcenter", text: "What Teamcenter parts or changes are connected to this investigation?" },
  { source: "sap", text: "Which SAP materials or operational details are in this investigation?" },
  { source: "configit", text: "What Configit configuration data is connected to this investigation?" },
  { source: "codebeamer", text: "Which Codebeamer requirements relate to this investigation?" },
];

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
  sourceApplications: readonly LatticeSource[];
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
  sourceApplications: readonly LatticeSource[];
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
  sourceMessagesById: ReadonlyMap<string, Message>;
  failure?: CopilotRunFailure;
  threadToken: string;
  setComposerText?: (value: string) => void;
  focusComposer?: () => void;
  submitMessage?: (value: string) => void;
  clearFailure(): void;
}

const ChatSurfaceContext = createContext<ChatSurfaceContextValue | null>(null);

export function getKokonutChatStatus(
  requestPending: boolean,
  isRunning: boolean,
): ChatStatus {
  if (!requestPending) return "ready";
  return isRunning ? "streaming" : "submitted";
}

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

function getFollowUpSuggestions(answerContext?: CopilotAnswerContext): Suggestion[] {
  if (!answerContext) return [];
  const seen = new Set<string>();
  const suggestions: Suggestion[] = [];
  for (const question of answerContext.answer.followUpQuestions) {
    const text = question.trim();
    const normalized = text.toLocaleLowerCase();
    if (!text || seen.has(normalized)) continue;
    seen.add(normalized);
    suggestions.push({ text });
    if (suggestions.length === 3) break;
  }
  return suggestions;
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
    (runtime.completeness === undefined ||
      runtime.completeness === "complete" || runtime.completeness === "partial") &&
    (runtime.issueCodes === undefined || isStringArray(runtime.issueCodes)) &&
    (runtime.issues === undefined || (
      Array.isArray(runtime.issues) &&
      runtime.issues.every((issue) =>
        isRecord(issue) &&
        typeof issue.code === "string" &&
        (issue.claimId === undefined || issue.claimId === null || typeof issue.claimId === "string"),
      )
    )) &&
    (runtime.applicationSummaries === undefined || (
      Array.isArray(runtime.applicationSummaries) &&
      runtime.applicationSummaries.every((summary) =>
        isRecord(summary) &&
        typeof summary.applicationKey === "string" &&
        ["summarized", "unavailable", "no-evidence-returned"].includes(String(summary.status)) &&
        (summary.summary === null || typeof summary.summary === "string") &&
        isStringArray(summary.evidenceIds) &&
        isStringArray(summary.sourceIds) &&
        Number.isSafeInteger(summary.omittedCandidateCount) &&
        Number(summary.omittedCandidateCount) >= 0,
      )
    )) &&
    (runtime.impactChains === undefined || (
      Array.isArray(runtime.impactChains) &&
      runtime.impactChains.every((chain) =>
        isRecord(chain) &&
        typeof chain.status === "string" &&
        Array.isArray(chain.edges) &&
        chain.edges.every((edge) =>
          isRecord(edge) &&
          typeof edge.sourceApplication === "string" &&
          typeof edge.sourceRecordId === "string" &&
          typeof edge.targetApplication === "string" &&
          (edge.targetRecordId === null || typeof edge.targetRecordId === "string") &&
          (edge.relationshipType === null || typeof edge.relationshipType === "string") &&
          typeof edge.basis === "string" &&
          typeof edge.status === "string" &&
          isStringArray(edge.evidenceIds) &&
          isStringArray(edge.sourceIds),
        ),
      )
    )) &&
    (runtime.unresolvedRelationshipGaps === undefined || (
      Array.isArray(runtime.unresolvedRelationshipGaps) &&
      runtime.unresolvedRelationshipGaps.every((gap) =>
        isRecord(gap) &&
        typeof gap.sourceApplication === "string" &&
        typeof gap.targetApplication === "string" &&
        typeof gap.status === "string" &&
        typeof gap.reasonCode === "string",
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

function getLatestValidatedAnswerContext(
  messages: readonly Message[],
): CopilotAnswerContext | undefined {
  for (const message of [...messages].reverse()) {
    if (message.role !== "assistant") continue;
    const answerContext = getValidatedAnswerContext(message);
    if (answerContext) return answerContext;
  }
}

export function reportLatestValidatedAnswerContext(
  messages: readonly Message[],
  onAnswerContextAvailable: CopilotKitChatSurfaceProps["onAnswerContextAvailable"],
): void {
  const answerContext = getLatestValidatedAnswerContext(messages);
  if (answerContext) onAnswerContextAvailable(answerContext);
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

type AnswerFeedback = "helpful" | "not-helpful";

export function toggleAnswerFeedback(
  current: AnswerFeedback | undefined,
  selected: AnswerFeedback,
): AnswerFeedback | undefined {
  return current === selected ? undefined : selected;
}

export function openAnswerSupport(
  answerContext: CopilotAnswerContext | undefined,
  onCitationSelect: CopilotKitChatSurfaceProps["onCitationSelect"],
): void {
  const citation = answerContext?.answer.citations?.[0];
  if (!answerContext || !citation) return;
  onCitationSelect({ ...answerContext, citation });
}

export function prefillComposerFromUserMessage(
  message: Pick<CopilotChatUserMessageProps["message"], "content">,
  setComposerText: (value: string) => void,
): void {
  setComposerText(contentToText(message.content));
}

function LatticeAnswerActions({
  answerContext,
  onCitationSelect,
  showFeedback = true,
}: {
  answerContext?: CopilotAnswerContext;
  onCitationSelect: CopilotKitChatSurfaceProps["onCitationSelect"];
  showFeedback?: boolean;
}) {
  const [feedback, setFeedback] = useState<AnswerFeedback>();
  const hasCitations = Boolean(answerContext?.answer.citations?.length);
  const buttonClassName = showFeedback
    ? "inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-[var(--lattice-copilot-text-muted)] transition-colors hover:bg-[var(--lattice-copilot-surface-hover)] hover:text-[var(--lattice-copilot-text)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--lattice-copilot-focus)] disabled:cursor-not-allowed disabled:opacity-40 motion-reduce:transition-none"
    : "inline-flex size-7 items-center justify-center rounded-full text-[var(--lattice-copilot-text-muted)] transition-colors hover:bg-[var(--lattice-copilot-surface-hover)] hover:text-[var(--lattice-copilot-text)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--lattice-copilot-focus)] disabled:cursor-not-allowed disabled:opacity-40 motion-reduce:transition-none";

  return (
    <div
      className={`flex items-center ${showFeedback ? "mt-2 gap-1" : "gap-0.5"}`}
      role="group"
      aria-label="Answer actions"
    >
      {showFeedback ? (
        <>
          <button
            type="button"
            className={`${buttonClassName} ${feedback === "helpful" ? "text-[var(--lattice-copilot-action)]" : ""}`}
            aria-label={feedback === "helpful" ? "Remove helpful feedback" : "Mark answer as helpful"}
            aria-pressed={feedback === "helpful"}
            title="Helpful"
            onClick={() => setFeedback((current) => toggleAnswerFeedback(current, "helpful"))}
          >
            {feedback === "helpful"
              ? <IconThumbUpFilled size={18} aria-hidden="true" />
              : <IconThumbUp size={18} stroke={1.75} aria-hidden="true" />}
          </button>
          <button
            type="button"
            className={`${buttonClassName} ${feedback === "not-helpful" ? "text-[var(--lattice-copilot-action)]" : ""}`}
            aria-label={feedback === "not-helpful" ? "Remove unhelpful feedback" : "Mark answer as not helpful"}
            aria-pressed={feedback === "not-helpful"}
            title="Not helpful"
            onClick={() => setFeedback((current) => toggleAnswerFeedback(current, "not-helpful"))}
          >
            {feedback === "not-helpful"
              ? <IconThumbDownFilled size={18} aria-hidden="true" />
              : <IconThumbDown size={18} stroke={1.75} aria-hidden="true" />}
          </button>
          <span className="mx-1 h-5 border-l border-[var(--lattice-copilot-border)]" aria-hidden="true" />
        </>
      ) : null}
      <button
        type="button"
        className={buttonClassName}
        aria-label={hasCitations ? "Open cited evidence" : "No cited evidence available"}
        title={hasCitations ? "Open cited evidence" : "No cited evidence available"}
        disabled={!hasCitations}
        onClick={() => openAnswerSupport(answerContext, onCitationSelect)}
      >
        <IconFileSearch size={18} stroke={1.75} aria-hidden="true" />
      </button>
    </div>
  );
}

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
        <CopilotAnswerContent content={fallbackText} />
        <LatticeAnswerActions onCitationSelect={onCitationSelect} />
      </article>
    );
  }

  return (
    <article className={`lattice-assistant-message ${className ?? ""}`}>
      <CopilotAnswerContent
        content={answer.answer}
        answerContext={answerContext}
      />
      <LatticeAnswerActions
        answerContext={answerContext}
        onCitationSelect={onCitationSelect}
      />
    </article>
  );
}

function LatticeAssistantContentSlot({ message }: ChatMessageSlotProps) {
  const context = useContext(ChatSurfaceContext);
  const sourceMessage = context?.sourceMessagesById.get(message.id);
  const answerContext = sourceMessage ? getValidatedAnswerContext(sourceMessage) : undefined;

  return (
    <article className="lattice-assistant-message">
      <CopilotAnswerContent
        content={answerContext?.answer.answer ?? message.text}
        answerContext={answerContext}
      />
    </article>
  );
}

function LatticeAssistantActionsSlot({ message }: ChatMessageSlotProps) {
  const context = useContext(ChatSurfaceContext);
  const sourceMessage = context?.sourceMessagesById.get(message.id);
  const answerContext = sourceMessage ? getValidatedAnswerContext(sourceMessage) : undefined;

  return (
    <LatticeAnswerActions
      answerContext={answerContext}
      onCitationSelect={context?.onCitationSelect ?? (() => undefined)}
      showFeedback={false}
    />
  );
}

function LatticeUserActionsSlot({ message }: ChatMessageSlotProps) {
  const context = useContext(ChatSurfaceContext);
  const sourceMessage = context?.sourceMessagesById.get(message.id);
  if (!sourceMessage || sourceMessage.role !== "user") return null;
  const text = contentToText(sourceMessage.content);
  const canEdit = !context?.isArchived && !context?.isConnecting;

  return (
    <div
      className="lattice-user-message-actions flex items-center gap-1"
      role="group"
      aria-label="User message actions"
    >
      <button
        type="button"
        className={`${chatActionButtonClassName} min-h-11 min-w-11`}
        aria-label="Copy message"
        onClick={() => {
          navigator.clipboard?.writeText(text).catch(() => undefined);
        }}
      >
        <IconCopy size={18} stroke={1.75} aria-hidden="true" />
        <ChatActionTooltip>Copy</ChatActionTooltip>
      </button>
      {canEdit ? (
        <button
          type="button"
          className={`${chatActionButtonClassName} min-h-11 min-w-11`}
          aria-label="Edit message"
          onClick={() => {
            if (!context?.setComposerText) return;
            prefillComposerFromUserMessage(sourceMessage, context.setComposerText);
            context.focusComposer?.();
          }}
        >
          <IconEdit size={18} stroke={1.75} aria-hidden="true" />
          <ChatActionTooltip>Edit</ChatActionTooltip>
        </button>
      ) : null}
    </div>
  );
}

function LatticeWelcomeScreen({
  sourceApplications,
  onSend,
  onPreviewChange,
}: {
  sourceApplications: readonly LatticeSource[];
  onSend: (text: string) => void;
  onPreviewChange: (text: string | undefined) => void;
}) {
  const sources = new Set(sourceApplications);
  const suggestions = APPLICATION_STARTERS
    .filter(({ source }) => sources.has(source))
    .map(({ text }) => ({ text }));

  return (
    <section className="lattice-copilot-welcome mx-auto flex min-h-0 w-full max-w-2xl flex-1 flex-col justify-center gap-4 px-4 py-6 sm:px-6">
      <div className="mx-auto flex w-full max-w-xl flex-col gap-4">
        <h2 className="text-xl font-semibold tracking-tight text-[var(--lattice-text)]">
          What can I help with?
        </h2>
        {suggestions.length ? (
          <AISuggestionChips
            label="Starter questions"
            onPreviewChange={onPreviewChange}
            onSelect={onSend}
            suggestions={suggestions}
          />
        ) : (
          <p className="text-sm leading-6 text-[var(--lattice-text-muted)]">
            Ask a question about this investigation.
          </p>
        )}
      </div>
    </section>
  );
}

type ChatViewProps = ComponentProps<typeof CopilotChat.View>;

function LatticeChatView(props: ChatViewProps) {
  const context = useContext(ChatSurfaceContext);
  const isArchived = context?.isArchived;
  const previousFailure = context?.failure;
  const clearFailure = context?.clearFailure;
  const reportFailure = context?.onFailure;
  const isRunning = Boolean(props.isRunning);
  const isConnecting = Boolean(props.isConnecting);
  const [composerText, setComposerText] = useState("");
  const [suggestionPreview, setSuggestionPreview] = useState<string>();
  const [requestPending, setRequestPending] = useState(false);
  const [suppressUnparsedAssistantMessages, setSuppressUnparsedAssistantMessages] = useState(false);
  const [previousAssistantMessageIds, setPreviousAssistantMessageIds] =
    useState<ReadonlySet<string>>(() => new Set());
  const messagesRef = useRef(props.messages ?? []);
  const composerInputRef = useRef<HTMLTextAreaElement>(null);
  const submittedAssistantIds = useRef(new Set<string>());
  const awaitingAnswerReveal = useRef(false);
  const runStarted = useRef(false);
  const renderedThread = useRef(context?.threadToken);
  const sourceMessagesById = useMemo(
    () => new Map(
      (props.messages ?? [])
        .filter((message): message is Message & { id: string } => typeof message.id === "string")
        .map((message) => [message.id, message] as const),
    ),
    [props.messages],
  );
  const visibleMessages = useMemo(
    () => filterUnparsedAssistantMessages(
      props.messages ?? [],
      previousAssistantMessageIds,
      suppressUnparsedAssistantMessages,
    ),
    [previousAssistantMessageIds, props.messages, suppressUnparsedAssistantMessages],
  );
  const chatMessages = useMemo<ChatMessage[]>(
    () => visibleMessages.flatMap((message) => {
      if (
        typeof message.id !== "string" ||
        (message.role !== "user" && message.role !== "assistant")
      ) {
        return [];
      }
      return [{
        id: message.id,
        role: message.role,
        text: message.role === "assistant"
          ? getValidatedAnswerContext(message)?.answer.answer ?? contentToText(message.content)
          : contentToText(message.content),
      }];
    }),
    [visibleMessages],
  );
  useEffect(() => {
    messagesRef.current = props.messages ?? [];
  }, [props.messages]);
  const shouldSuppressSelectedThreadWelcome =
    Boolean(props.isConnecting) || (props.messages?.length ?? 0) > 0;
  const onSubmitMessage = props.onSubmitMessage;
  const focusComposer = useCallback(() => {
    requestAnimationFrame(() => composerInputRef.current?.focus());
  }, []);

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
    if (
      !isArchived &&
      !isConnecting &&
      !isRunning &&
      (!requestPending || Boolean(previousFailure)) &&
      value.trim()
    ) {
      clearFailure?.();
      reportFailure?.(undefined);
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
      setComposerText("");
      onSubmitMessage?.(value);
    }
  }, [
    clearFailure,
    isArchived,
    isConnecting,
    isRunning,
    onSubmitMessage,
    previousFailure,
    reportFailure,
    requestPending,
    setComposerText,
  ]);
  const onSubmitMessageAvailable = context?.onSubmitMessageAvailable;
  const canSubmit = !isRunning && !isConnecting &&
    (!requestPending || Boolean(previousFailure));
  const latestAnswer = getLatestValidatedAnswerContext(props.messages ?? []);
  const followUpSuggestions = getFollowUpSuggestions(latestAnswer);
  const showFollowUpSuggestions = followUpSuggestions.length > 0 &&
    canSubmit &&
    !isArchived &&
    !isConnecting &&
    !isRunning &&
    !requestPending &&
    !previousFailure;
  useEffect(() => {
    onSubmitMessageAvailable?.(
      canSubmit ? handleSubmit : undefined,
    );
    return () => onSubmitMessageAvailable?.(undefined);
  }, [canSubmit, handleSubmit, onSubmitMessageAvailable]);
  const chatContext = useMemo(() => context ? {
    ...context,
    isRunning,
    isConnecting,
    requestPending,
    suppressUnparsedAssistantMessages,
    previousAssistantMessageIds,
    sourceMessagesById,
    submitMessage: handleSubmit,
    setComposerText,
    focusComposer,
  } : null, [
    context,
    focusComposer,
    handleSubmit,
    isConnecting,
    isRunning,
    previousAssistantMessageIds,
    requestPending,
    sourceMessagesById,
    setComposerText,
    suppressUnparsedAssistantMessages,
  ]);

  return (
    <ChatSurfaceContext.Provider value={chatContext}>
      <div className="flex h-full min-h-0 flex-col">
        {isConnecting ? (
          <div
            className="flex min-h-11 shrink-0 items-center gap-2 px-4 py-2 text-sm text-[var(--lattice-copilot-text-muted)]"
            role="status"
            aria-live="polite"
          >
            <ThinkingOrb state="connecting" size={20} aria-hidden="true" />
            <span>Restoring this conversation…</span>
          </div>
        ) : null}
        <AIChat
          className="lattice-kokonut-chat h-full min-h-0 w-full max-w-none flex-1"
          disabled={(context?.isArchived ?? false) || isConnecting}
          emptyState={shouldSuppressSelectedThreadWelcome || isArchived ? undefined : (
            <LatticeWelcomeScreen
              onPreviewChange={setSuggestionPreview}
              onSend={(text) => {
                setSuggestionPreview(undefined);
                handleSubmit(text);
              }}
              sourceApplications={context?.sourceApplications ?? []}
            />
          )}
          composerAccessory={showFollowUpSuggestions ? (
            <AISuggestionChips
              className="lattice-kokonut-follow-up-suggestions"
              followUp
              label="Follow-up suggestions"
              onPreviewChange={setSuggestionPreview}
              onSelect={(text) => {
                setSuggestionPreview(undefined);
                handleSubmit(text);
              }}
              suggestions={followUpSuggestions}
            />
          ) : null}
          inputRef={composerInputRef}
          inputLabel={(context?.isArchived ?? false)
            ? ARCHIVED_MESSAGE
            : "Ask about this investigation"}
          inputValue={composerText}
          isRunning={isRunning}
          messages={chatMessages}
          onInputChange={setComposerText}
          onSend={handleSubmit}
          onStop={props.onStop}
          placeholder={(context?.isArchived ?? false)
            ? ARCHIVED_MESSAGE
            : "Ask a question about this investigation"}
          renderAssistantActions={LatticeAssistantActionsSlot}
          renderAssistantContent={LatticeAssistantContentSlot}
          renderUserActions={LatticeUserActionsSlot}
          status={context?.failure ? "ready" : getKokonutChatStatus(requestPending, isRunning)}
          suggestionPreview={suggestionPreview}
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
        className="min-h-11 rounded-md border border-[var(--lattice-copilot-action)] bg-[var(--lattice-copilot-action)] px-3 py-2 text-sm font-medium text-[var(--lattice-copilot-action-text)] transition-colors hover:bg-[var(--lattice-copilot-action-hover)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--lattice-copilot-focus)] disabled:cursor-not-allowed disabled:opacity-60 motion-reduce:transition-none"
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
    sourceApplications: props.sourceApplications,
    isRunning: false,
    isConnecting: false,
    failure,
    requestPending: false,
    suppressUnparsedAssistantMessages: false,
    previousAssistantMessageIds: EMPTY_MESSAGE_ID_SET,
    sourceMessagesById: EMPTY_MESSAGE_MAP,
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
    failure,
    props.isArchived,
    props.sourceApplications,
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
      <div className="lattice-copilot-chat flex h-full min-h-0 w-full flex-col overflow-hidden bg-[var(--lattice-copilot-chat-surface)] text-[var(--lattice-copilot-text)]">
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
          --background: var(--lattice-copilot-chat-surface);
          --foreground: var(--lattice-copilot-text);
          --card: var(--lattice-copilot-surface);
          --card-foreground: var(--lattice-copilot-text);
          --popover: var(--lattice-copilot-surface);
          --popover-foreground: var(--lattice-copilot-text);
          --primary: var(--lattice-copilot-action);
          --primary-foreground: var(--lattice-copilot-action-text);
          --secondary: var(--lattice-copilot-surface-raised);
          --secondary-foreground: var(--lattice-copilot-text);
          --muted: var(--lattice-copilot-user-message-surface);
          --muted-foreground: var(--lattice-copilot-text-muted);
          --accent: var(--lattice-copilot-surface-hover);
          --accent-foreground: var(--lattice-copilot-text);
          --border: var(--lattice-copilot-border);
          --input: var(--lattice-copilot-control-border);
          --ring: var(--lattice-copilot-focus);
          --destructive: #b91c1c;
          --destructive-foreground: #ffffff;
          --radius: 0.5rem;
          color: var(--lattice-copilot-text);
        }
        .lattice-copilot-chat [data-copilotkit] :focus-visible {
          outline: 2px solid var(--lattice-copilot-focus);
          outline-offset: 2px;
        }
        .lattice-copilot-chat .lattice-kokonut-textarea:focus-visible {
          outline: none;
          box-shadow: none;
        }
        .lattice-copilot-chat button:not(:disabled),
        .lattice-copilot-chat a[href] {
          cursor: pointer;
        }
        .lattice-copilot-chat button:disabled {
          cursor: not-allowed;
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
          border-color: var(--lattice-copilot-focus);
          outline: 2px solid var(--lattice-copilot-focus);
          outline-offset: 2px;
        }
        .lattice-copilot-chat [data-testid="copilot-chat-input"] > div[data-layout="compact"] {
          grid-template-columns: 0 minmax(0, 1fr) auto;
          gap: 0.5rem;
          padding: 0.5rem 0.5rem 0.5rem 1rem;
        }
        .lattice-copilot-chat [data-copilotkit] .copilotKitInput [data-testid="copilot-chat-textarea"] {
          min-height: 3rem;
          color: var(--lattice-copilot-text);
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
          background: var(--lattice-copilot-user-message-surface);
          border: 1px solid var(--lattice-copilot-border);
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
          text-align: left;
        }
        .lattice-copilot-chat .lattice-kokonut-chat {
          color: var(--lattice-copilot-text);
          font-family: var(--font-dm-sans), "DM Sans", sans-serif;
        }
        .lattice-copilot-chat .lattice-kokonut-user-bubble {
          background: var(--lattice-copilot-user-message-surface);
          border: 1px solid var(--lattice-copilot-border);
          box-shadow: none;
          color: var(--lattice-copilot-text);
        }
        .lattice-copilot-chat .lattice-kokonut-reply-content {
          color: var(--lattice-copilot-text);
        }
        .lattice-copilot-chat .lattice-kokonut-actions button,
        .lattice-copilot-chat .lattice-user-message-actions button {
          color: var(--lattice-copilot-text-muted);
        }
        .lattice-copilot-chat .lattice-kokonut-actions button:hover,
        .lattice-copilot-chat .lattice-user-message-actions button:hover,
        .lattice-copilot-chat .lattice-kokonut-actions button[aria-pressed="true"] {
          color: var(--lattice-copilot-action);
        }
        .lattice-copilot-chat .lattice-kokonut-suggestion-chip {
          background-color: var(--lattice-copilot-surface);
          color: var(--lattice-copilot-text-muted);
        }
        .lattice-copilot-chat .lattice-kokonut-suggestion-chip:hover {
          background-color: var(--lattice-copilot-surface-hover);
          color: var(--lattice-copilot-text);
        }
        .lattice-copilot-chat .lattice-kokonut-suggestion-preview {
          color: var(--lattice-copilot-text-muted);
        }
        .lattice-copilot-chat .lattice-kokonut-composer > div {
          background: var(--lattice-copilot-surface-hover);
        }
        .lattice-copilot-chat .lattice-kokonut-composer > div > div {
          background: var(--lattice-copilot-surface);
          border: 1px solid var(--lattice-copilot-control-border);
          box-shadow: none;
        }
        .lattice-copilot-chat .lattice-kokonut-textarea {
          color: var(--lattice-copilot-text);
          caret-color: var(--lattice-copilot-action);
        }
        .lattice-copilot-chat .lattice-kokonut-composer button:not(:disabled) {
          background: var(--lattice-copilot-action);
          color: var(--lattice-copilot-action-text);
        }
        .lattice-copilot-chat .lattice-kokonut-composer button:disabled {
          background: var(--lattice-copilot-surface-hover);
          color: var(--lattice-copilot-text-muted);
        }
        .lattice-copilot-chat .copilot-answer-content a,
        .lattice-copilot-chat .copilot-answer-content button {
          color: var(--lattice-copilot-link);
          text-decoration-color: var(--lattice-copilot-secondary);
        }
        @media (hover: hover) {
          .lattice-copilot-chat .copilot-answer-content a:hover,
          .lattice-copilot-chat .copilot-answer-content button:hover {
            color: var(--lattice-copilot-link-hover);
          }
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
        .lattice-copilot-chat [data-testid="copilot-scroll-content"] {
          overscroll-behavior: contain;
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
