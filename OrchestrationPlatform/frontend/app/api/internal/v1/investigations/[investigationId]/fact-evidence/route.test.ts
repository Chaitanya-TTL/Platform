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
import { FACTUAL_FIELD_REGISTRY } from "@/features/lattice-next/contracts/factual-field-registry.v1";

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

  it("accepts a source-bound Part-to-Material traversal plan", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill:part:42"],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.blocked"],
      exactIdentifiers: ["OR:wt.part.WTPart:42"],
      reasonCode: "exact-fact",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill",
        sourceEntityType: "part",
        sourceEntityId: "windchill:part:42",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: ["sap.stock.blocked"],
        resolvedTargetEntityIds: ["sap:material:42"],
      },
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(200);
    expect(mocks.retrieveFacts).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      undefined,
      authorization,
    );
  });

  it("accepts all registered SAP fields for a resolved Part-to-Material traversal", async () => {
    const sapFieldIds = FACTUAL_FIELD_REGISTRY.fields
      .filter((field) => field.sourceApplication === "sap")
      .map((field) => field.fieldId);
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill:part:42"],
      sourceApplications: ["sap"],
      fieldIds: sapFieldIds,
      exactIdentifiers: [],
      reasonCode: "broad-windchill-part-traversal",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill",
        sourceEntityType: "part",
        sourceEntityId: "windchill:part:42",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: sapFieldIds,
        resolvedTargetEntityIds: ["sap:material:42"],
      },
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(200);
    expect(mocks.retrieveFacts).toHaveBeenCalledWith(
      "investigation-1",
      plan,
      undefined,
      authorization,
    );
  });

  it("rejects unregistered fields from a resolved Part-to-Material traversal", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill:part:42"],
      sourceApplications: ["sap"],
      fieldIds: ["sap.unregistered.field"],
      exactIdentifiers: [],
      reasonCode: "broad-windchill-part-traversal",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill",
        sourceEntityType: "part",
        sourceEntityId: "windchill:part:42",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: ["sap.unregistered.field"],
        resolvedTargetEntityIds: ["sap:material:42"],
      },
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(400);
    expect(mocks.retrieveFacts).not.toHaveBeenCalled();
  });

  it("rejects a fact request that tries to rediscover its relationship", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill:part:42"],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.blocked"],
      exactIdentifiers: [],
      reasonCode: "exact-fact",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill",
        sourceEntityType: "part",
        sourceEntityId: "windchill:part:42",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: ["sap.stock.blocked"],
      },
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(400);
    expect(mocks.retrieveFacts).not.toHaveBeenCalled();
  });

  it("rejects a traversal whose source entity is outside the plan scope", async () => {
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill:part:42"],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.blocked"],
      exactIdentifiers: [],
      reasonCode: "exact-fact",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill",
        sourceEntityType: "part",
        sourceEntityId: "windchill:part:unrelated",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: ["sap.stock.blocked"],
      },
    };

    const response = await POST(request({ plan }), context);

    expect(response.status).toBe(400);
    expect(mocks.retrieveFacts).not.toHaveBeenCalled();
  });

  it("returns a stable sanitized reason for an invalid fact-evidence request shape", async () => {
    const response = await POST(request({
      plan: {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "fact-query",
        relationshipTraversal: null,
      },
      sourceVersion: null,
      ontologyVersion: null,
    }), context);

    expect(response.status).toBe(400);
    await expect(response.json()).resolves.toEqual({
      code: "INVALID_FACT_EVIDENCE_REQUEST",
      message: "A bound fact-evidence query is required.",
    });
    expect(mocks.retrieveFacts).not.toHaveBeenCalled();
  });

  it("carries relationship result envelopes through the response", async () => {
    const relationshipResult = {
      source: {
        application: "windchill",
        canonicalKind: "part",
        canonicalId: "windchill-part-42",
        nativeId: "WT-PART-42",
      },
      relationship: {
        canonicalType: "REPRESENTS_SAME_PRODUCT",
        direction: "windchill-to-sap",
        catalogRuleId: "WC_SAP_PART_MATERIAL",
        catalogVersion: "windchill-sap-v2",
        basis: "approved-project-assumption",
        policyEvidenceIds: [],
      },
      targets: [{
        application: "sap",
        canonicalKind: "material",
        canonicalId: "sap-material-42",
        nativeId: "MAT-42",
      }],
      recordResolution: {
        method: "exact-identity-field",
        selectedTargetIds: ["sap-material-42"],
        matchFields: [{ sourceProperty: "esiMaterialNumber", targetProperty: "materialNumber" }],
        score: 1,
        candidates: [],
        ambiguityStatus: "not-ambiguous",
        policyVersion: "windchill-sap-v2",
      },
      traversal: {
        pathTemplateId: "WC_SAP_PART_MATERIAL",
        structuralEdgeReferences: [],
        stockMetricChildIds: [],
        investigationId: "investigation-1",
        snapshotRevision: 7,
        authorizationDecisionId: "decision-1",
      },
      retrievedFactIds: [],
      completeness: {
        status: "no-fact",
        matchedTargetCount: 1,
        returnedTargetCount: 1,
        matchedFactCount: 0,
        returnedFactCount: 0,
        continuationAvailable: false,
        reason: "no-returned-facts",
      },
      envelopeConstructionDurationMs: 1,
    };
    mocks.retrieveFacts.mockResolvedValueOnce({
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
        relationshipTraversals: [],
        relationshipResults: [relationshipResult],
      },
    });

    const response = await POST(request({ plan: {
      requested: true,
      linkedEntityIds: ["windchill-part-42"],
      sourceApplications: ["sap"],
      fieldIds: ["sap.stock.unrestricted"],
      exactIdentifiers: [],
      reasonCode: "relationship-stock",
    } }), context);

    expect(response.status).toBe(200);
    await expect(response.json()).resolves.toMatchObject({
      evidence: { relationshipResults: [relationshipResult] },
    });
  });
});
