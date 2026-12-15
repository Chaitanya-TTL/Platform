import { afterEach, describe, expect, it, vi } from "vitest";
import { FederatedSearchOrchestrator } from "../discovery/federated-search-orchestrator";

describe("federated search orchestrator", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("allows Windchill search to finish before the client timeout", async () => {
    const timeouts: number[] = [];
    vi.stubGlobal("window", {
      setTimeout: (_callback: TimerHandler, delay?: number) => {
        timeouts.push(Number(delay));
        return timeouts.length;
      },
      clearTimeout: vi.fn(),
    });
    vi.stubGlobal(
      "fetch",
      vi.fn((_input: RequestInfo | URL, init?: RequestInit) =>
        new Promise<Response>((_resolve, reject) => {
          init?.signal?.addEventListener(
            "abort",
            () => reject(new DOMException("Aborted", "AbortError")),
            { once: true },
          );
        }),
      ),
    );

    const orchestrator = new FederatedSearchOrchestrator();
    const search = orchestrator.search("part-42", ["windchill"]);

    expect(timeouts).toEqual([130_000]);

    orchestrator.dispose();
    await search;
  });
});
