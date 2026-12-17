import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  authorize: vi.fn(),
  resolveRelationship: vi.fn(),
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
  createFactualEvidenceService: () => ({ resolveRelationship: mocks.resolveRelationship }),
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
const plan = {
  ruleId: "WC_SAP_PART_MATERIAL",
  sourceApplication: "windchill",
  sourceEntityType: "part",
  sourceEntityId: "windchill:part:42",
  targetApplication: "sap",
  targetEntityType: "material",
  requestedFieldIds: [],
};

function request(body: unknown): Request {
  return new Request("https://lattice.example/internal/relationship-resolution", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(body),
  });
}

describe("internal relationship-resolution route", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.authorize.mockResolvedValue(authorization);
    mocks.resolveRelationship.mockResolvedValue({
      contractVersion: "1.0",
      result: { status: "resolved", targets: [{ canonicalId: "sap:material:42" }] },
    });
  });

  it("resolves the relationship under the impact-evidence grant and preserves the snapshot binding", async () => {
    const binding = { sourceVersion: "7", ontologyVersion: "1.2.0" };
    const response = await POST(request({ plan, ...binding }), context);

    expect(response.status).toBe(200);
    expect(mocks.authorize).toHaveBeenCalledWith(
      expect.any(Request),
      "investigation-1",
      "investigation:read-impact-evidence",
      expect.anything(),
    );
    expect(mocks.resolveRelationship).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      binding,
      authorization,
    );
    await expect(response.json()).resolves.toMatchObject({
      result: { status: "resolved", targets: [{ canonicalId: "sap:material:42" }] },
    });
  });

  it("rejects malformed or pre-resolved plans before resolving", async () => {
    const response = await POST(request({
      plan: { ...plan, resolvedTargetEntityIds: ["sap:material:42"] },
    }), context);

    expect(response.status).toBe(400);
    expect(mocks.resolveRelationship).not.toHaveBeenCalled();
  });
});
