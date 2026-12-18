import type { CopilotAnswer } from "../../copilot/contracts";
import type { ConversationState } from "../../copilot/contracts";
import type { InvestigationId } from "../contracts/investigation-identity";

export interface CopilotUserMessage {
  role: "user";
  content: string;
  at: string;
  snapshotRevision: number;
  idempotencyKey?: string;
}

export interface CopilotAssistantMessage {
  role: "assistant";
  answer: CopilotAnswer;
  at: string;
  snapshotRevision: number;
  idempotencyKey?: string;
}

export type CopilotConversationMessage = CopilotUserMessage | CopilotAssistantMessage;

export interface CopilotConversationThread {
  investigationId: InvestigationId;
  threadId: string;
  title: string;
  threadRevision: number;
  createdAt: string;
  updatedAt: string;
  messages: readonly CopilotConversationMessage[];
  conversationState?: ConversationState;
  providerResponseId?: string;
}

export interface CopilotThreadSummary {
  investigationId: InvestigationId;
  threadId: string;
  title: string;
  threadRevision: number;
  createdAt: string;
  updatedAt: string;
  messageCount: number;
  latestSnapshotRevision?: number;
}

export interface CopilotConversationStore {
  listThreads(investigationId: InvestigationId): Promise<readonly CopilotThreadSummary[]>;
  loadThread(investigationId: InvestigationId, threadId: string): Promise<CopilotConversationThread | undefined>;
  createThread(investigationId: InvestigationId, threadId: string, title: string, occurredAt?: string): Promise<CopilotConversationThread>;
  appendUserMessage(investigationId: InvestigationId, threadId: string, expectedThreadRevision: number, message: string, snapshotRevision: number, occurredAt?: string, idempotencyKey?: string): Promise<CopilotConversationThread>;
  discardPendingUserMessage(investigationId: InvestigationId, threadId: string, idempotencyKey: string, occurredAt?: string): Promise<CopilotConversationThread | undefined>;
  appendTurn(
    investigationId: InvestigationId,
    threadId: string,
    expectedThreadRevision: number,
    userMessage: string,
    assistantTurn: Omit<CopilotAssistantMessage, "role">,
    nextConversationState?: ConversationState | null,
    nextProviderResponseId?: string | null,
  ): Promise<CopilotConversationThread>;
}