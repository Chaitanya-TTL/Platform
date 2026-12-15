import { afterEach, describe, expect, it, vi } from "vitest";
import { searchEngineeringSource } from "./engineering-discovery";

describe("engineering source discovery", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it("allows Windchill discovery to run for the source timeout", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(
      new Response(JSON.stringify({ sources: [{ status: "success", candidates: [] }] })),
    );
    vi.stubGlobal("fetch", fetchMock);
    const timeoutSpy = vi.spyOn(AbortSignal, "timeout");

    await searchEngineeringSource("windchill", "part-42", "item-id", 10);

    const request = JSON.parse(String(fetchMock.mock.calls[0][1]?.body)) as {
      timeoutPolicy: { timeoutMs: number; perSourceTimeoutMs: number };
    };
    expect(request.timeoutPolicy).toEqual({
      timeoutMs: 125_000,
      perSourceTimeoutMs: 125_000,
    });
    expect(timeoutSpy).toHaveBeenCalledWith(130_000);
  });

  it("keeps the existing timeout for non-Windchill source discovery", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(
      new Response(JSON.stringify({ sources: [{ status: "success", candidates: [] }] })),
    );
    vi.stubGlobal("fetch", fetchMock);
    const timeoutSpy = vi.spyOn(AbortSignal, "timeout");

    await searchEngineeringSource("sap", "material-42", "item-id", 10);

    const request = JSON.parse(String(fetchMock.mock.calls[0][1]?.body)) as {
      timeoutPolicy: { timeoutMs: number; perSourceTimeoutMs: number };
    };
    expect(request.timeoutPolicy).toEqual({
      timeoutMs: 30_000,
      perSourceTimeoutMs: 30_000,
    });
    expect(timeoutSpy).toHaveBeenCalledWith(30_000);
  });
});
