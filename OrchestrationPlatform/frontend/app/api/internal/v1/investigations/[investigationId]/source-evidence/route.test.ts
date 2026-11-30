import { beforeEach, describe, expect, it, vi } from "vitest";

const mocks = vi.hoisted(() => ({
  authorize: vi.fn(),
  load: vi.fn(),
  project: vi.fn(),
}));

vi.mock("@/features/lattice-next/plm-brain/universal/impact-evidence-authorization", () => ({
  ImpactEvidenceAuthorizationError: class extends Error {
    constructor(readonly status: 401 | 403, message: string) {
      super(message);
    }
  },
  authorizeImpactEvidenceRequest: mocks.authorize,
  loadImpactEvidenceAuthorizationConfiguration: () => ({}),
}));
vi.mock("@/features/lattice-next/kernel/server/server-kernel-runtime", () => ({
  serverKernel: { load: mocks.load },
}));
vi.mock("@/features/lattice-next/kernel/application/source-evidence-projection", () => ({
  projectSourceEvidence: mocks.project,
}));

import { ImpactEvidenceAuthorizationError } from "@/features/lattice-next/plm-brain/universal/impact-evidence-authorization";
import { POST } from "./route";

const authorization = {
  tenantId: "tenant-1",
  subjectId: "user-1",
  decisionId: "decision-1",
  requestId: "request-1",
  traceId: "a".repeat(32),
};
const snapshot = {
  identity: { investigationId: "investigation-1", revision: 5 },
};
const projection = {
  schemaVersion: "1.0",
  investigationId: "investigation-1",
  snapshotRevision: 5,
  snapshotLifecycle: "ready",
  snapshotCompleteness: "complete",
  records: [{ recordId: "record-1", sourceApplication: "sap" }],
  diagnostics: { projectedRecordCount: 1 },
};
const context = { params: Promise.resolve({ investigationId: "investigation-1" }) };

function sourceRecord(
  recordId: string,
  sourceApplication: string,
  canonicalEntityIds: string[],
  sourceFieldName: string,
  searchableText: string,
) {
  return {
    recordId,
    sourceApplication,
    canonicalEntityIds,
    sourceRecordId: `source-${recordId}`,
    sourceFieldName,
    searchableText,
    title: `Title ${recordId}`,
  };
}

function request(body: unknown): Request {
  return new Request("https://lattice.example/internal/source-evidence", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(body),
  });
}

describe("internal source-evidence route", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.authorize.mockResolvedValue(authorization);
    mocks.load.mockResolvedValue(snapshot);
    mocks.project.mockReturnValue(projection);
  });

  it("authorizes before loading and returns every projected record with request binding", async () => {
    const response = await POST(request({
      sourceApplications: [],
      relevantEntityIds: [],
      exactIdentifiers: [],
    }), context);

    expect(response.status).toBe(200);
    expect(mocks.authorize).toHaveBeenCalledWith(
      expect.any(Request),
      "investigation-1",
      "investigation:read-impact-evidence",
      expect.anything(),
    );
    expect(mocks.authorize.mock.invocationCallOrder[0])
      .toBeLessThan(mocks.load.mock.invocationCallOrder[0]);
    expect(mocks.project).toHaveBeenCalledWith(snapshot);
    await expect(response.json()).resolves.toMatchObject({
      investigationId: "investigation-1",
      snapshotRevision: 5,
      snapshotLifecycle: "ready",
      snapshotCompleteness: "complete",
      authorizationDecisionId: "decision-1",
      requestId: "request-1",
      traceId: "a".repeat(32),
      records: projection.records,
    });
  });

  it("does not load the investigation when the Lattice decision is denied", async () => {
    mocks.authorize.mockRejectedValue(
      new ImpactEvidenceAuthorizationError(403, "denied"),
    );

    const response = await POST(request({
      sourceApplications: [],
      relevantEntityIds: [],
      exactIdentifiers: [],
    }), context);

    expect(response.status).toBe(403);
    expect(mocks.load).not.toHaveBeenCalled();
    expect(mocks.project).not.toHaveBeenCalled();
  });

  it("rejects malformed source-evidence filters", async () => {
    const response = await POST(request({ sourceApplications: "sap" }), context);

    expect(response.status).toBe(400);
    expect(mocks.load).not.toHaveBeenCalled();
    expect(mocks.project).not.toHaveBeenCalled();
  });

  it("matches source-passage concepts against text and registered field labels", async () => {
    const relevant = sourceRecord(
      "dimension",
      "windchill",
      ["entity-1"],
      "Dimension",
      "Dimensional requirements for the steering assembly.",
    );
    const unrelated = sourceRecord(
      "stock",
      "sap",
      ["entity-1"],
      "Unrestricted stock",
      "Current stock balance.",
    );
    mocks.project.mockReturnValue({ ...projection, records: [relevant, unrelated] });

    const response = await POST(request({
      sourceApplications: [],
      relevantEntityIds: [],
      exactIdentifiers: [],
      originalQuestion: "What does the source evidence say about dimensional requirements?",
      questionWorkloadPlan: {
        categories: ["source-passage"],
        fieldIds: [],
        sourceApplications: [],
        concepts: ["dimensional requirements"],
        temporalFields: [],
        explicitOnePerApplication: false,
      },
    }), context);

    await expect(response.json()).resolves.toMatchObject({ records: [relevant] });
  });

  it("ORs requested concepts while keeping explicit source and entity filters conjunctive", async () => {
    const stock = sourceRecord("stock", "sap", ["entity-1"], "Unrestricted stock", "Stock balance.");
    const dimension = sourceRecord("dimension", "sap", ["entity-1"], "Dimension", "Size information.");
    const otherEntity = sourceRecord("other-entity", "sap", ["entity-2"], "Dimension", "Size information.");
    const otherApplication = sourceRecord("other-app", "windchill", ["entity-1"], "Dimension", "Size information.");
    mocks.project.mockReturnValue({
      ...projection,
      records: [stock, dimension, otherEntity, otherApplication],
    });

    const response = await POST(request({
      sourceApplications: ["sap"],
      relevantEntityIds: ["entity-1"],
      exactIdentifiers: [],
      questionWorkloadPlan: {
        categories: ["source-passage"],
        fieldIds: [],
        sourceApplications: [],
        concepts: ["dimension", "stock"],
        temporalFields: [],
        explicitOnePerApplication: false,
      },
    }), context);

    await expect(response.json()).resolves.toMatchObject({ records: [stock, dimension] });
  });

  it("applies a resolved field need together with explicit scope filters", async () => {
    const dimension = sourceRecord("dimension", "windchill", ["entity-1"], "Dimension", "Size information.");
    const weight = sourceRecord("weight", "windchill", ["entity-1"], "Weight", "Mass information.");
    const otherEntity = sourceRecord("other-entity", "windchill", ["entity-2"], "Dimension", "Size information.");
    mocks.project.mockReturnValue({ ...projection, records: [dimension, weight, otherEntity] });

    const response = await POST(request({
      sourceApplications: ["windchill"],
      relevantEntityIds: ["entity-1"],
      exactIdentifiers: [],
      originalQuestion: "What is the dimension in Windchill?",
      questionWorkloadPlan: {
        categories: ["exact-structured-fact"],
        fieldIds: ["windchill.part.dimension"],
        sourceApplications: ["windchill"],
        concepts: [],
        temporalFields: [],
        explicitOnePerApplication: false,
      },
    }), context);

    await expect(response.json()).resolves.toMatchObject({ records: [dimension] });
  });

  it("broadens to the explicit scope when no requested concept matches", async () => {
    const first = sourceRecord("first", "sap", ["entity-1"], "Material", "Inventory record.");
    const second = sourceRecord("second", "sap", ["entity-1"], "Material", "Movement record.");
    const outOfScope = sourceRecord("other", "windchill", ["entity-2"], "Dimension", "Dimensions.");
    mocks.project.mockReturnValue({ ...projection, records: [first, second, outOfScope] });

    const response = await POST(request({
      sourceApplications: ["sap"],
      relevantEntityIds: ["entity-1"],
      exactIdentifiers: [],
      questionWorkloadPlan: {
        categories: ["source-passage"],
        fieldIds: [],
        sourceApplications: [],
        concepts: ["unmatched phrase"],
        temporalFields: [],
        explicitOnePerApplication: false,
      },
    }), context);

    await expect(response.json()).resolves.toMatchObject({ records: [first, second] });
  });

  it("keeps legacy filter-only requests broad within their supplied scope", async () => {
    const records = [
      sourceRecord("first", "sap", ["entity-1"], "Material", "Inventory record."),
      sourceRecord("second", "sap", ["entity-1"], "Stock", "Stock record."),
    ];
    mocks.project.mockReturnValue({ ...projection, records });

    const response = await POST(request({
      sourceApplications: [],
      relevantEntityIds: [],
      exactIdentifiers: [],
    }), context);

    await expect(response.json()).resolves.toMatchObject({ records });
  });

  it("ignores malformed optional question needs and broadens instead of rejecting", async () => {
    const records = [sourceRecord("first", "sap", ["entity-1"], "Material", "Inventory record.")];
    mocks.project.mockReturnValue({ ...projection, records });

    const response = await POST(request({
      sourceApplications: [],
      relevantEntityIds: [],
      exactIdentifiers: [],
      originalQuestion: { unexpected: true },
      questionWorkloadPlan: { concepts: "not-an-array" },
    }), context);

    expect(response.status).toBe(200);
    await expect(response.json()).resolves.toMatchObject({ records });
  });
});
