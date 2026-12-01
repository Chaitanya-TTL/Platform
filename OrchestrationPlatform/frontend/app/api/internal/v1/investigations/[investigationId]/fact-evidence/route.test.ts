import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  authorize: vi.fn(),
  retrieveFacts: vi.fn(),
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
  createFactualEvidenceService: () => ({ retrieveFacts: mocks.retrieveFacts }),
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
  return new Request("https://lattice.example/internal/fact-evidence", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(body),
  });
}

describe("internal fact-evidence route", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.authorize.mockResolvedValue(authorization);
    mocks.retrieveFacts.mockResolvedValue({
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
        facts: [],
      },
    });
  });

  it("allows an unbound fact request and preserves the request authorization", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.unrestricted"],
      exactIdentifiers: [],
      reasonCode: "exact-fact",
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(200);
    expect(mocks.authorize).toHaveBeenCalledWith(
      expect.any(Request),
      "investigation-1",
      "investigation:read-impact-evidence",
      expect.anything(),
    );
    expect(mocks.retrieveFacts).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      undefined,
      authorization,
    );
    await expect(response.json()).resolves.toMatchObject({
      evidence: {
        sourceVersion: "7",
        ontologyVersion: "1.2.0",
        requestId: "request-1",
        traceId: "a".repeat(32),
      },
    });
  });

  it("passes paired caller versions through to preserve mixed-workload binding", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.unrestricted"],
      exactIdentifiers: [],
      reasonCode: "mixed-workload",
    };
    const binding = { sourceVersion: "6", ontologyVersion: "1.1.0" };

    const response = await POST(request({ plan, ...binding }), context);

    expect(response.status).toBe(200);
    expect(mocks.retrieveFacts).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      binding,
      authorization,
    );
  });
});
