import { mkdtemp, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { afterEach, describe, expect, it, vi } from "vitest";

vi.mock("server-only", () => ({}));

import { FileCopilotConversationStore } from "../../kernel/server/file-copilot-conversation-store";
import { asInvestigationId } from "../../kernel/contracts/investigation-identity";
import { CopilotKitConversationRunner, toCopilotKitThreadId } from "../copilotkit-agent-runner";
import { EventType, type BaseEvent, type RunAgentInput } from "@ag-ui/client";
import { LatticeCopilotAgent, type CopilotKitTurnInput } from "../copilotkit-agent";

const roots: string[] = [];
async function temporaryRoot(): Promise<string> {
  const root = await mkdtemp(path.join(os.tmpdir(), "lattice-copilotkit-runner-"));
  roots.push(root);
  return root;
}

afterEach(async () => {
  await Promise.all(roots.splice(0).map((root) => rm(root, { recursive: true, force: true })));
});

const answer = {
  answer: "The selected source record is available and includes the required thermal-cycle validation.",
  claims: [{
    text: "The record is available and requires thermal-cycle validation.",
    kind: "fact" as const,
    citationIds: ["cite:entity:part%3A1", "cite:evidence:SYNTH-PASSAGE-001"],
  }],
  recommendations: [],
  uncertainties: [],
  followUpQuestions: [],
  snapshotRevision: 3,
  citations: [
    { citationId: "cite:entity:part%3A1", kind: "entity" as const, label: "Part 1" },
    {
      citationId: "cite:evidence:SYNTH-PASSAGE-001",
      kind: "evidence" as const,
      label: "Windchill SYNTH-NATIVE-RECORD-001",
      nativeId: "SYNTH-NATIVE-RECORD-001",
      summary: "requirements[0].verification",
      deepLink: "https://plm.example/records/SYNTH-NATIVE-RECORD-001",
    },
  ],
};

async function collect(events$: { subscribe(observer: { next(event: BaseEvent): void; error(error: unknown): void; complete(): void }): { unsubscribe(): void } }): Promise<BaseEvent[]> {
  const events: BaseEvent[] = [];
  await new Promise<void>((resolve, reject) => {
    events$.subscribe({ next: (event) => events.push(event), error: reject, complete: resolve });
  });
  return events;
}

describe("CopilotKit conversation runner", () => {
  it("restores only the requested investigation thread after runtime memory is empty", async () => {
    const root = await temporaryRoot();
    const store = new FileCopilotConversationStore(root);
    const investigationId = asInvestigationId("investigation-one");
    const otherInvestigationId = asInvestigationId("investigation-two");
    await store.createThread(investigationId, "shared-thread", "Selected thread");
    await store.appendUserMessage(investigationId, "shared-thread", 0, "Explain this record", 3, undefined, "user-turn-1");
    await store.appendTurn(investigationId, "shared-thread", 1, "Explain this record", {
      answer,
      at: "2026-10-26T00:00:00.000Z",
      snapshotRevision: 3,
      idempotencyKey: "user-turn-1",
    });
    await store.createThread(otherInvestigationId, "shared-thread", "Other investigation");
    await store.appendUserMessage(otherInvestigationId, "shared-thread", 0, "Private question", 9, undefined, "user-turn-2");

    const runner = new CopilotKitConversationRunner(store);
    const events = await collect(runner.connect({ threadId: toCopilotKitThreadId(investigationId, "shared-thread") }));
    const snapshot = events.find((event) => event.type === "MESSAGES_SNAPSHOT");

    expect(snapshot).toMatchObject({
      type: "MESSAGES_SNAPSHOT",
      messages: [
        { role: "user", content: "Explain this record" },
        {
          role: "assistant",
          content: answer.answer,
          metadata: {
            latticeAnswer: {
              citations: expect.arrayContaining([
                expect.objectContaining({
                  citationId: "cite:evidence:SYNTH-PASSAGE-001",
                  kind: "evidence",
                  deepLink: "https://plm.example/records/SYNTH-NATIVE-RECORD-001",
                }),
              ]),
            },
          },
        },
      ],
    });
  });

  it("does not restore a thread identifier from another investigation", async () => {
    const root = await temporaryRoot();
    const store = new FileCopilotConversationStore(root);
    const investigationId = asInvestigationId("investigation-one");
    const otherInvestigationId = asInvestigationId("investigation-two");
    await store.createThread(otherInvestigationId, "foreign-thread", "Foreign");
    await store.appendUserMessage(otherInvestigationId, "foreign-thread", 0, "Private", 9);

    const runner = new CopilotKitConversationRunner(store);
    const events = await collect(runner.connect({ threadId: toCopilotKitThreadId(investigationId, "foreign-thread") }));

    expect(events).toEqual([]);
  });

  it("ignores malformed composite thread identifiers without loading storage", async () => {
    const store = {
      listThreads: vi.fn(),
      loadThread: vi.fn(),
      createThread: vi.fn(),
      appendUserMessage: vi.fn(),
      discardPendingUserMessage: vi.fn(),
      appendTurn: vi.fn(),
    };
    const runner = new CopilotKitConversationRunner(store);

    const events = await Promise.all([
      collect(runner.connect({ threadId: "bad investigation--thread-1" })),
      collect(runner.connect({ threadId: "investigation-one--bad/thread" })),
      collect(runner.connect({ threadId: "--thread-1" })),
    ]);

    expect(events).toEqual([[], [], []]);
    expect(store.listThreads).not.toHaveBeenCalled();
    expect(store.loadThread).not.toHaveBeenCalled();
    expect(store.createThread).not.toHaveBeenCalled();
    expect(store.appendUserMessage).not.toHaveBeenCalled();
    expect(store.appendTurn).not.toHaveBeenCalled();
  });

  it("starts a fresh valid client thread with an empty restored message snapshot", async () => {
    const store = {
      listThreads: vi.fn(),
      loadThread: vi.fn().mockResolvedValue(undefined),
      createThread: vi.fn(),
      appendUserMessage: vi.fn(),
      discardPendingUserMessage: vi.fn(),
      appendTurn: vi.fn(),
    };
    const runner = new CopilotKitConversationRunner(store);

    const events = await collect(runner.connect({
      threadId: toCopilotKitThreadId("investigation-one", "new-thread-1"),
    }));

    expect(events).toEqual([]);
    expect(store.loadThread).toHaveBeenCalledWith("investigation-one", "new-thread-1");
  });

  it("aborts an explicitly stopped run and allows an immediate later turn", async () => {
    const root = await temporaryRoot();
    const store = new FileCopilotConversationStore(root);
    const investigationId = asInvestigationId("investigation-one");
    const threadId = toCopilotKitThreadId(investigationId, "thread-stop");
    await store.createThread(investigationId, "thread-stop", "First question");
    const firstInput: RunAgentInput = {
      threadId,
      runId: "run-stop",
      messages: [{ id: "question-stop", role: "user", content: "First question" }],
      tools: [],
      context: [],
      forwardedProps: { snapshotRevision: 3 },
    };
    let firstSignal: AbortSignal | undefined;
    let firstStagedResolve!: () => void;
    const firstStaged = new Promise<void>((resolve) => {
      firstStagedResolve = resolve;
    });
    const executeTurn = vi.fn(async (input: CopilotKitTurnInput, signal: AbortSignal) => {
      const thread = await store.loadThread(investigationId, input.threadId);
      if (!thread) throw new Error("Thread not found.");
      const staged = await store.appendUserMessage(
        investigationId,
        input.threadId,
        thread.threadRevision,
        input.message,
        input.expectedSnapshotRevision,
        undefined,
        input.idempotencyKey,
      );
      if (input.idempotencyKey === "question-stop") {
        firstSignal = signal;
        firstStagedResolve();
        return new Promise<typeof answer>((_resolve, reject) => {
          signal.addEventListener("abort", () => reject(new DOMException("Aborted", "AbortError")), { once: true });
        });
      }
      const completed = await store.appendTurn(investigationId, input.threadId, staged.threadRevision, input.message, {
        answer,
        at: new Date().toISOString(),
        snapshotRevision: input.expectedSnapshotRevision,
        idempotencyKey: input.idempotencyKey,
      });
      const assistant = completed.messages.at(-1);
      if (!assistant || assistant.role !== "assistant") throw new Error("Assistant turn not persisted.");
      return assistant.answer;
    });
    const agent = new LatticeCopilotAgent(executeTurn);
    agent.threadId = threadId;
    agent.setMessages(firstInput.messages);

    const runner = new CopilotKitConversationRunner(store);
    runner.run({ threadId, agent, input: firstInput }).subscribe();
    await firstStaged;

    const overlappingInput: RunAgentInput = { ...firstInput, runId: "run-overlap" };
    const overlappingAgent = new LatticeCopilotAgent(executeTurn);
    overlappingAgent.threadId = threadId;
    expect(() => runner.run({ threadId, agent: overlappingAgent, input: overlappingInput }))
      .toThrow("Thread already running");

    const connectedRun = collect(runner.connect({ threadId }));
    await runner.stop({ threadId, runId: firstInput.runId });

    expect(firstSignal?.aborted).toBe(true);
    expect(await runner.isRunning({ threadId })).toBe(false);

    const nextInput: RunAgentInput = {
      ...firstInput,
      runId: "run-next",
      messages: [{ id: "question-next", role: "user", content: "Next question" }],
    };
    const nextAgent = new LatticeCopilotAgent(executeTurn);
    nextAgent.threadId = threadId;
    nextAgent.setMessages(nextInput.messages);
    const nextEvents = await collect(runner.run({ threadId, agent: nextAgent, input: nextInput }));
    await connectedRun;

    expect(nextEvents.map((event) => event.type)).toContain(EventType.RUN_FINISHED);
    expect(firstSignal?.aborted).toBe(true);
    expect(executeTurn).toHaveBeenCalledTimes(2);
    await expect(store.loadThread(investigationId, "thread-stop")).resolves.toMatchObject({
      messages: [
        { role: "user", content: "Next question", idempotencyKey: "question-next" },
        { role: "assistant", answer },
      ],
    });
  });
});
