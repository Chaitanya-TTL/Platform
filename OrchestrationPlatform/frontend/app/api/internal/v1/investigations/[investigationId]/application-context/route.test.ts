import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  authorize: vi.fn(),
  retrieveApplicationContext: vi.fn(),
}));

vi.mock("server-only", () => ({}));
vi.mock("@/features/lattice-next/plm-brain/universal/impact-evidence-authorization", () => ({
  ImpactEvidenceAuthorizationError: class extends Error {
    constructor(readonly status: 401 | 403, message: string) {
      super(message);
    }
  },
  authorizeImpactEvidenceRequest: mocks.authorize,
  loadImpactEvidenceAuthorizationConfiguration: () => ({}),
}));
vi.mock("@/features/lattice-next/copilot/factual-retrieval/factual-evidence-service", () => ({
  createFactualEvidenceService: () => ({
    retrieveApplicationContext: mocks.retrieveApplicationContext,
  }),
  FactualEvidenceServiceError: class extends Error {
    constructor(readonly status: 404 | 409, message: string) {
      super(message);
    }
  },
}));
vi.mock("@/features/lattice-next/kernel/server/server-kernel-runtime", () => ({
  serverKernel: { load: vi.fn() },
}));

import { POST } from "./route";

const authorization = {
  tenantId: "tenant-1",
  subjectId: "user-1",
  decisionId: "decision-1",
  requestId: "request-1",
  traceId: "a".repeat(32),
};
const context = { params: Promise.resolve({ investigationId: "investigation-1" }) };

function request(body: unknown): Request {
  return new Request("https://lattice.example/internal/application-context", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(body),
  });
}

describe("internal application-context route", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.authorize.mockResolvedValue(authorization);
    mocks.retrieveApplicationContext.mockResolvedValue({
      contractVersion: "1.0",
      evidence: {
        investigationId: "investigation-1",
        snapshotRevision: 7,
        sourceVersion: "7",
        ontologyVersion: "1.2.0",
        authorizationDecisionId: "decision-1",
        requestId: "request-1",
        traceId: "a".repeat(32),
        authoritativeEntityIds: [],
        participations: [],
      },
    });
  });

  it("allows an unbound application-context request and preserves authorization", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: ["configit"],
      reasonCode: "application-summary",
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(200);
    expect(mocks.authorize).toHaveBeenCalledWith(
      expect.any(Request),
      "investigation-1",
      "investigation:read-impact-evidence",
      expect.anything(),
    );
    expect(mocks.retrieveApplicationContext).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      undefined,
      authorization,
    );
  });

  it("allows explicit null versions as an unbound request", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: [],
      reasonCode: "application-summary",
    };

    const response = await POST(request({ plan, sourceVersion: null, ontologyVersion: null }), context);

    expect(response.status).toBe(200);
    expect(mocks.retrieveApplicationContext).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      undefined,
      authorization,
    );
  });

  it("passes paired caller versions through exactly", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: ["configit"],
      reasonCode: "mixed-workload",
    };
    const binding = { sourceVersion: "6", ontologyVersion: "1.1.0" };

    const response = await POST(request({ plan, ...binding }), context);

    expect(response.status).toBe(200);
    expect(mocks.retrieveApplicationContext).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      binding,
      authorization,
    );
  });

  it("rejects a partially bound application-context request", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: [],
      reasonCode: "application-summary",
    };

    const response = await POST(request({ plan, sourceVersion: "7" }), context);

    expect(response.status).toBe(400);
    expect(mocks.retrieveApplicationContext).not.toHaveBeenCalled();
  });
});
