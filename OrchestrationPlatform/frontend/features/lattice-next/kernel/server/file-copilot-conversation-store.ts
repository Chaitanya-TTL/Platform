import "server-only";

import { promises as fs } from "node:fs";
import path from "node:path";
import type {
  CopilotAnswer,
  ConversationState,
} from "../../copilot/contracts";
import type {
  CopilotAssistantMessage,
  CopilotConversationStore,
  CopilotConversationThread,
  CopilotThreadSummary,
} from "../ports/copilot-conversation-store";
import type { InvestigationId } from "../contracts/investigation-identity";

const defaultRoot = path.resolve(/* turbopackIgnore: true */ process.env.LATTICE_INVESTIGATION_DATA_DIR?.trim() || path.join(process.cwd(), ".lattice-data", "investigations"));
const validSegment = (value: string) => /^[a-zA-Z0-9][a-zA-Z0-9._-]{0,127}$/.test(value);

async function readJson<T>(filePath: string): Promise<T | undefined> {
  try {
    return JSON.parse(await fs.readFile(filePath, "utf8")) as T;
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === "ENOENT") return undefined;
    throw error;
  }
}

function validateSegment(value: string, label: string): void {
  if (!validSegment(value)) throw new Error(`Invalid ${label}.`);
}

function copyAnswerForPersistence(answer: CopilotAnswer): CopilotAnswer {
  return {
    answer: answer.answer,
    claims: answer.claims.map((claim) => ({
      text: claim.text,
      kind: claim.kind,
      citationIds: [...claim.citationIds],
    })),
    recommendations: answer.recommendations.map((recommendation) => ({
      text: recommendation.text,
      rationale: recommendation.rationale,
      citationIds: [...recommendation.citationIds],
      approvalRequired: recommendation.approvalRequired,
    })),
    uncertainties: [...answer.uncertainties],
    followUpQuestions: [...answer.followUpQuestions],
    snapshotRevision: answer.snapshotRevision,
    ...(answer.citations
      ? {
          citations: answer.citations.map((citation) => ({
            citationId: citation.citationId,
            kind: citation.kind,
            label: citation.label,
            ...(citation.source !== undefined ? { source: citation.source } : {}),
            ...(citation.nativeId !== undefined ? { nativeId: citation.nativeId } : {}),
            ...(citation.summary !== undefined ? { summary: citation.summary } : {}),
            ...(citation.deepLink !== undefined ? { deepLink: citation.deepLink } : {}),
          })),
        }
      : {}),
    ...(answer.runtime ? { runtime: { ...answer.runtime } } : {}),
  };
}

function validateConversationState(
  state: ConversationState,
  investigationId: InvestigationId,
  threadId: string,
  turnId?: string,
): ConversationState {
  if (!state || typeof state !== "object" ||
      state.schemaVersion !== 1 ||
      state.investigationId !== investigationId ||
      state.conversationId !== threadId ||
      !Number.isSafeInteger(state.stateVersion) || state.stateVersion < 1 ||
      !Array.isArray(state.currentSubjectIds) ||
      state.currentSubjectIds.some((subjectId) => typeof subjectId !== "string") ||
      state.currentSubjectIds.length === 0 ||
      !Array.isArray(state.currentValidatedEntityRefs) ||
      !Array.isArray(state.relationshipFilters) ||
      !state.applicationFilters ||
      !Array.isArray(state.applicationFilters.sourceApplications) ||
      !Array.isArray(state.applicationFilters.targetApplications) ||
      !state.impactScope ||
      !Array.isArray(state.impactScope.relationshipTypes) ||
      state.impactScope.relationshipTypes.some((value) => typeof value !== "string") ||
      !Array.isArray(state.impactScope.sourceSystems) ||
      state.impactScope.sourceSystems.some((value) => typeof value !== "string") ||
      !(state.impactScope.maxHops === null || Number.isSafeInteger(state.impactScope.maxHops)) ||
      !(state.impactScope.asOf === null || Number.isFinite(Date.parse(state.impactScope.asOf))) ||
      state.applicationFilters.sourceApplications.some((value) => typeof value !== "string") ||
      state.applicationFilters.targetApplications.some((value) => typeof value !== "string") ||
      state.relationshipFilters.some((value) => typeof value !== "string") ||
      !["impact", "ownership", "explanation", "comparison"].includes(state.outputDimension) ||
      !["answer", "clarify"].includes(state.lastTurnDisposition ?? "") ||
      typeof state.ownerFingerprint !== "string" || !/^[a-f0-9]{64}$/.test(state.ownerFingerprint) ||
      !Number.isFinite(Date.parse(state.createdAt)) ||
      !Number.isFinite(Date.parse(state.updatedAt)) ||
      !Number.isFinite(Date.parse(state.expiresAt)) ||
      Date.parse(state.expiresAt) <= Date.parse(state.updatedAt) ||
      (turnId !== undefined && state.previousTurnId !== turnId)) {
    throw new Error("Continuation state is malformed or is not bound to this thread and turn.");
  }
  if (state.currentValidatedEntityRefs.some((reference) =>
    !reference || typeof reference.canonicalId !== "string" ||
    typeof reference.entityKind !== "string" || typeof reference.application !== "string")) {
    throw new Error("Continuation state contains a malformed validated entity reference.");
  }
  return structuredClone(state);
}

export class FileCopilotConversationStore implements CopilotConversationStore {
  private readonly queues = new Map<string, Promise<void>>();

  constructor(private readonly rootDirectory = defaultRoot) {}

  private investigationDirectory(investigationId: InvestigationId): string {
    const id = String(investigationId);
    validateSegment(id, "investigation ID");
    const root = path.resolve(this.rootDirectory);
    const directory = path.resolve(root, id, "copilot", "threads");
    if (!directory.startsWith(`${root}${path.sep}`)) throw new Error("Investigation path is outside the configured root.");
    return directory;
  }

  private threadPath(investigationId: InvestigationId, threadId: string): string {
    validateSegment(threadId, "thread ID");
    return path.join(this.investigationDirectory(investigationId), `${threadId}.json`);
  }

  private async writeAtomic(filePath: string, thread: CopilotConversationThread): Promise<void> {
    await fs.mkdir(path.dirname(filePath), { recursive: true });
    const temporary = `${filePath}.${process.pid}.${crypto.randomUUID()}.tmp`;
    const handle = await fs.open(temporary, "w");
    try {
      await handle.writeFile(JSON.stringify(thread), "utf8");
      await handle.sync();
    } finally {
      await handle.close();
    }
    try {
      await fs.rename(temporary, filePath);
    } finally {
      await fs.rm(temporary, { force: true }).catch(() => undefined);
    }
  }

  private async serial<T>(key: string, operation: () => Promise<T>): Promise<T> {
    const previous = this.queues.get(key) ?? Promise.resolve();
    let release!: () => void;
    const gate = new Promise<void>((resolve) => { release = resolve; });
    const queued = previous.then(() => gate);
    this.queues.set(key, queued);
    return previous.then(operation).finally(() => {
      release();
      if (this.queues.get(key) === queued) this.queues.delete(key);
    });
  }

  async listThreads(investigationId: InvestigationId): Promise<readonly CopilotThreadSummary[]> {
    const directory = this.investigationDirectory(investigationId);
    let entries;
    try {
      entries = await fs.readdir(directory, { withFileTypes: true });
    } catch (error) {
      if ((error as NodeJS.ErrnoException).code === "ENOENT") return [];
      throw error;
    }
    const summaries: CopilotThreadSummary[] = [];
    for (const entry of entries) {
      if (!entry.isFile() || !entry.name.endsWith(".json")) continue;
      const threadId = entry.name.slice(0, -5);
      if (!validSegment(threadId)) continue;
      try {
        const thread = await readJson<CopilotConversationThread>(path.join(directory, entry.name));
        if (!thread || thread.threadId !== threadId || thread.investigationId !== investigationId || !Array.isArray(thread.messages)) continue;
        const latestRevision = [...thread.messages].reverse().find((message) => Number.isSafeInteger(message.snapshotRevision))?.snapshotRevision;
        summaries.push({
          investigationId,
          threadId,
          title: thread.title,
          threadRevision: thread.threadRevision,
          createdAt: thread.createdAt,
          updatedAt: thread.updatedAt,
          messageCount: thread.messages.length,
          ...(latestRevision !== undefined ? { latestSnapshotRevision: latestRevision } : {}),
        });
      } catch {
        continue;
      }
    }
    return summaries.sort((left, right) => right.updatedAt.localeCompare(left.updatedAt) || left.threadId.localeCompare(right.threadId));
  }

  async loadThread(investigationId: InvestigationId, threadId: string): Promise<CopilotConversationThread | undefined> {
    const thread = await readJson<CopilotConversationThread>(this.threadPath(investigationId, threadId));
    if (!thread || thread.investigationId !== investigationId || thread.threadId !== threadId) return undefined;
    return thread;
  }

  async createThread(investigationId: InvestigationId, threadId: string, title: string, occurredAt = new Date().toISOString()): Promise<CopilotConversationThread> {
    const filePath = this.threadPath(investigationId, threadId);
    const key = `${investigationId}:${threadId}`;
    return this.serial(key, async () => {
      if (await readJson(filePath)) throw new Error("Copilot thread already exists.");
      const thread: CopilotConversationThread = {
        investigationId,
        threadId,
        title: this.validateThreadTitle(title),
        threadRevision: 0,
        createdAt: occurredAt,
        updatedAt: occurredAt,
        messages: [],
      };
      await this.writeAtomic(filePath, thread);
      return thread;
    });
  }

  async appendUserMessage(investigationId: InvestigationId, threadId: string, expectedThreadRevision: number, message: string, snapshotRevision: number, occurredAt = new Date().toISOString(), idempotencyKey?: string): Promise<CopilotConversationThread> {
    const filePath = this.threadPath(investigationId, threadId);
    const key = `${investigationId}:${threadId}`;
    return this.serial(key, async () => {
      const thread = await readJson<CopilotConversationThread>(filePath);
      if (!thread || thread.investigationId !== investigationId) throw new Error("Copilot thread was not found.");
      if (idempotencyKey && !validSegment(idempotencyKey)) throw new Error("Invalid idempotency key.");
      const pendingMessage = thread.messages.at(-1);
      if (pendingMessage?.role === "user" && idempotencyKey && pendingMessage.idempotencyKey === idempotencyKey &&
          pendingMessage.content === message.trim() && pendingMessage.snapshotRevision === snapshotRevision)
        return thread;
      if (thread.threadRevision !== expectedThreadRevision)
        throw new Error(`Copilot thread revision conflict: expected ${expectedThreadRevision}, found ${thread.threadRevision}.`);
      if (!Number.isSafeInteger(snapshotRevision) || snapshotRevision < 1) throw new Error("Snapshot revision must be a positive integer.");
      if (pendingMessage?.role === "user") throw new Error("Copilot thread already has a pending user message.");
      const userMessage = { role: "user" as const, content: this.validateMessage(message, "Message"), at: occurredAt, snapshotRevision, ...(idempotencyKey ? { idempotencyKey } : {}) };
      const updated: CopilotConversationThread = { ...thread, threadRevision: thread.threadRevision + 1, updatedAt: occurredAt, messages: [...thread.messages, userMessage] };
      await this.writeAtomic(filePath, updated);
      return updated;
    });
  }

  async discardPendingUserMessage(investigationId: InvestigationId, threadId: string, idempotencyKey: string, occurredAt = new Date().toISOString()): Promise<CopilotConversationThread | undefined> {
    const filePath = this.threadPath(investigationId, threadId);
    const key = `${investigationId}:${threadId}`;
    return this.serial(key, async () => {
      const thread = await readJson<CopilotConversationThread>(filePath);
      if (!thread || thread.investigationId !== investigationId || thread.threadId !== threadId) return undefined;
      if (!validSegment(idempotencyKey)) throw new Error("Invalid idempotency key.");
      const pendingMessage = thread.messages.at(-1);
      if (pendingMessage?.role !== "user" || pendingMessage.idempotencyKey !== idempotencyKey) return thread;
      const updated: CopilotConversationThread = {
        ...thread,
        threadRevision: thread.threadRevision + 1,
        updatedAt: occurredAt,
        messages: thread.messages.slice(0, -1),
      };
      await this.writeAtomic(filePath, updated);
      return updated;
    });
  }

  async appendTurn(
    investigationId: InvestigationId,
    threadId: string,
    expectedThreadRevision: number,
    userMessage: string,
    assistantTurn: Omit<CopilotAssistantMessage, "role">,
    nextConversationState?: ConversationState | null,
    nextProviderResponseId?: string | null,
  ): Promise<CopilotConversationThread> {
    const filePath = this.threadPath(investigationId, threadId);
    const key = `${investigationId}:${threadId}`;
    return this.serial(key, async () => {
      const thread = await readJson<CopilotConversationThread>(filePath);
      if (!thread || thread.investigationId !== investigationId) throw new Error("Copilot thread was not found.");
      if (assistantTurn.idempotencyKey && !validSegment(assistantTurn.idempotencyKey)) throw new Error("Invalid idempotency key.");
      if (assistantTurn.idempotencyKey && thread.messages.some((message) => message.role === "assistant" && message.idempotencyKey === assistantTurn.idempotencyKey))
        return thread;
      if (thread.threadRevision !== expectedThreadRevision)
        throw new Error(`Copilot thread revision conflict: expected ${expectedThreadRevision}, found ${thread.threadRevision}.`);
      const content = this.validateMessage(userMessage, "Message");
      const answer = copyAnswerForPersistence(assistantTurn.answer);
      const safeConversationState = nextConversationState
        ? validateConversationState(nextConversationState, investigationId, threadId, assistantTurn.idempotencyKey)
        : nextConversationState;
      const lastMessage = thread.messages.at(-1);
      const pendingUserMessage = lastMessage?.role === "user" ? lastMessage : undefined;
        if (pendingUserMessage && (pendingUserMessage.content !== content || pendingUserMessage.snapshotRevision !== assistantTurn.snapshotRevision ||
          (assistantTurn.idempotencyKey !== undefined && pendingUserMessage.idempotencyKey !== assistantTurn.idempotencyKey)))
        throw new Error("Pending user message does not match the assistant turn.");
      const at = assistantTurn.at;
      const messages = pendingUserMessage
        ? [...thread.messages, { role: "assistant" as const, ...assistantTurn, answer }]
        : [
            ...thread.messages,
            { role: "user" as const, content, at, snapshotRevision: assistantTurn.snapshotRevision },
            { role: "assistant" as const, ...assistantTurn, answer },
          ];
      const updated: CopilotConversationThread = {
        ...thread,
        threadRevision: thread.threadRevision + 1,
        updatedAt: at,
        messages,
        ...(nextProviderResponseId === undefined
          ? {}
          : nextProviderResponseId === null
            ? { providerResponseId: undefined }
            : { providerResponseId: nextProviderResponseId }),
        ...(safeConversationState === null
          ? { conversationState: undefined }
          : safeConversationState
            ? { conversationState: safeConversationState }
            : {}),
      };
      await this.writeAtomic(filePath, updated);
      return updated;
    });
  }

  private validateMessage(message: string, label: string): string {
    if (typeof message !== "string" || !message.trim())
      throw new Error(`${label} must be a non-empty string.`);
    return message;
  }

  private validateThreadTitle(title: string): string {
    if (typeof title !== "string" || !title.trim() || title.length > 160)
      throw new Error("Thread title must be a non-empty string of at most 160 characters.");
    return title.trim();
  }
}