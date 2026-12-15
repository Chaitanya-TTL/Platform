import { describe, expect, it } from "vitest";
import {
  APPROVED_SAP_MATERIAL_ID,
  APPROVED_SAP_NATIVE_ID,
  APPROVED_WINDCHILL_NATIVE_ID,
  buildApprovedPairFixture,
} from "./approved-windchill-sap-pair-fixture";
import { serverClock, serverKernel } from "../kernel/server/server-kernel-runtime";
import {
  asCorrelationId,
  asExecutionId,
  asInvestigationId,
  type ExecutionIdentity,
} from "../kernel/contracts/investigation-identity";
import type { SourceOperationResult } from "../kernel/contracts/source-operation-result";
import type { EngineeringIntelligenceInvestigationV1 } from "../contracts/intelligence-v1";

async function publishApprovedPairThroughKernel() {
  const investigationId = asInvestigationId(`lattice-approved-pair-${crypto.randomUUID()}`);
  const fixture = buildApprovedPairFixture({ investigationId: String(investigationId) });
  const canonical = fixture.canonical;

  await serverKernel.dispatch({
    type: "create",
    investigationId,
    subjectLabel: "Approved Windchill-SAP pair",
    query: "Publish approved pair",
    selections: [
      { source: "windchill", nativeId: APPROVED_WINDCHILL_NATIVE_ID, displayName: "Approved Windchill Part" },
      { source: "sap", nativeId: APPROVED_SAP_NATIVE_ID, displayName: "Approved SAP Material" },
    ],
    occurredAt: serverClock.now(),
  });
  await serverKernel.dispatch({ type: "begin", investigationId, occurredAt: serverClock.now() });

  for (const [source, nativeId] of [
    ["windchill", APPROVED_WINDCHILL_NATIVE_ID],
    ["sap", APPROVED_SAP_NATIVE_ID],
  ] as const) {
    const identity: ExecutionIdentity = {
      investigationId,
      revision: 1,
      executionEpoch: 1,
      executionId: asExecutionId(`approved-pair-${source}-${crypto.randomUUID()}`),
      correlationId: asCorrelationId(`approved-pair-${source}-${crypto.randomUUID()}`),
      source,
      operation: "gather-intelligence",
      attempt: 1,
    };
    await serverKernel.dispatch({ type: "source-requested", identity, occurredAt: serverClock.now() });
    await serverKernel.dispatch({ type: "source-started", identity, occurredAt: serverClock.now() });
    const result: SourceOperationResult = {
      identity,
      status: "succeeded",
      startedAt: serverClock.now(),
      completedAt: serverClock.now(),
      durationMs: 1,
      evidence: {
        envelopeVersion: "1.0",
        identity,
        authority: "source-authoritative",
        observedAt: canonical.temporal.assembledAt,
        freshness: "current",
        validation: { status: "accepted", schemaVersion: "1.0", issues: [] },
        warnings: [],
        payload: { nativeId, canonicalEvidence: true },
      },
      warnings: [],
    };
    await serverKernel.dispatch({ type: "source-completed", result, occurredAt: serverClock.now() });
  }

  await serverKernel.dispatch({ type: "request-assembly", investigationId, occurredAt: serverClock.now() });
  return serverKernel.dispatch({
    type: "publish-canonical",
    investigationId,
    revision: 1,
    canonical,
    occurredAt: serverClock.now(),
  });
}

describe("approved Windchill-SAP pair publication fixture", () => {
  it("publishes an approved same-product edge only for the exact canonical pair", () => {
    const result = buildApprovedPairFixture({
      investigationId: "lattice-test-approved-pair",
    });

    expect(result.canonical.entities).toEqual(expect.arrayContaining([
      expect.objectContaining({
        provenance: expect.objectContaining({
          source: "windchill",
          nativeId: APPROVED_WINDCHILL_NATIVE_ID,
        }),
      }),
      expect.objectContaining({
        id: APPROVED_SAP_MATERIAL_ID,
        provenance: expect.objectContaining({
          source: "sap",
          nativeId: APPROVED_SAP_NATIVE_ID,
        }),
      }),
    ]));
    const windchill = result.canonical.entities.find((entity) =>
      entity.provenance.source === "windchill" &&
      (entity.kind === "part" || entity.kind === "part-occurrence") &&
      (entity.provenance.nativeId === APPROVED_WINDCHILL_NATIVE_ID ||
        entity.properties["Part ID"]?.text === APPROVED_WINDCHILL_NATIVE_ID ||
        entity.properties.partNumber?.text === APPROVED_WINDCHILL_NATIVE_ID));
    expect(windchill).toBeDefined();
    expect(result.canonical.relationships).toEqual(expect.arrayContaining([
      expect.objectContaining({
        kind: "REPRESENTS_SAME_PRODUCT",
        family: "project-assumption",
        targetEntityId: APPROVED_SAP_MATERIAL_ID,
      }),
    ]));

    const pairRelationship = result.canonical.relationships.find(
      (relationship) =>
        relationship.kind === "REPRESENTS_SAME_PRODUCT" &&
        relationship.targetEntityId === APPROVED_SAP_MATERIAL_ID,
    );
    if (!pairRelationship) throw new Error("Approved pair relationship was not published.");
    expect(pairRelationship).toMatchObject({
      family: "project-assumption",
      sourceEntityId: windchill?.id,
      targetEntityId: APPROVED_SAP_MATERIAL_ID,
      evidenceIds: ["approved-wc-sap-assumption"],
      properties: {
        relationshipBasis: {
          type: "text",
          text: "approved-project-assumption",
        },
        approvedSourceEntityId: {
          type: "text",
          text: pairRelationship.sourceEntityId,
        },
      },
    });
    expect(result.canonical.evidence).toEqual(expect.arrayContaining([
      expect.objectContaining({
        id: "approved-wc-sap-assumption",
        kind: "approved-project-assumption",
        summary: expect.stringContaining("REPRESENTS_SAME_PRODUCT"),
      }),
    ]));
    const unrelatedMaterialIds = result.canonical.entities
      .filter((entity) =>
        entity.provenance.source === "sap" &&
        (entity.kind === "material" || entity.kind === "source-representation") &&
        entity.id !== APPROVED_SAP_MATERIAL_ID)
      .map((entity) => entity.id);
    expect(unrelatedMaterialIds.length).toBeGreaterThan(0);
    for (const targetId of unrelatedMaterialIds) {
      expect(result.canonical.relationships).not.toEqual(
        expect.arrayContaining([
          expect.objectContaining({
            kind: "REPRESENTS_SAME_PRODUCT",
            sourceEntityId: pairRelationship.sourceEntityId,
            targetEntityId: targetId,
          }),
        ]),
      );
    }

    const blockedStock = result.canonical.entities.find((entity) =>
      entity.id === "sap:stock-metric:blocked-stock" &&
      entity.provenance.source === "sap" &&
      entity.kind === "stock-metric" &&
      entity.properties.plant?.text === "1001" &&
      entity.properties.unit?.text === "EA" &&
      entity.properties.value?.number === 0);
    if (!blockedStock) throw new Error("Approved pair blocked-stock child was not found.");
    expect(result.canonical.entities).toEqual(expect.arrayContaining([
      expect.objectContaining({
        id: blockedStock.id,
        kind: "stock-metric",
        properties: expect.objectContaining({
          value: { type: "number", number: 0 },
          plant: { type: "text", text: "1001" },
          unit: { type: "text", text: "EA" },
        }),
      }),
    ]));
    expect(result.canonical.relationships).toEqual(
      expect.arrayContaining([
        expect.objectContaining({
          kind: "has-stock-record",
          sourceEntityId: APPROVED_SAP_MATERIAL_ID,
          targetEntityId: blockedStock.id,
        }),
      ]),
    );
    expect(result.canonical.evidence).toEqual(
      expect.arrayContaining([
        expect.objectContaining({
          id: "sap-mat7893-blocked-stock-evidence",
        }),
      ]),
    );
  });

  it("publishes the exact pair through the normal canonical-published event path", async () => {
    const published = await publishApprovedPairThroughKernel();
    expect(published.identity.revision).toBe(1);
    expect(published.lifecycle).toBe("ready");
    expect(published.acceptedEvidenceIds).toContain("approved-wc-sap-assumption");
    expect(published.canonical?.revision).toBe(published.identity.revision);
    expect(published.canonical?.value).toBeDefined();

    const canonical = published.canonical?.value as EngineeringIntelligenceInvestigationV1;
    expect(canonical.investigationId).toBe(String(published.identity.investigationId));

    const windchill = canonical.entities.find((entity) =>
      entity.provenance.source === "windchill" &&
      (entity.kind === "part" || entity.kind === "part-occurrence") &&
      (entity.provenance.nativeId === APPROVED_WINDCHILL_NATIVE_ID ||
        entity.properties["Part ID"]?.text === APPROVED_WINDCHILL_NATIVE_ID));
    const sapMaterial = canonical.entities.find((entity) =>
      entity.id === APPROVED_SAP_MATERIAL_ID &&
      entity.provenance.source === "sap" &&
      entity.provenance.nativeId === APPROVED_SAP_NATIVE_ID);
    expect(windchill).toBeDefined();
    expect(sapMaterial).toMatchObject({
      id: APPROVED_SAP_MATERIAL_ID,
      provenance: {
        source: "sap",
        nativeId: APPROVED_SAP_NATIVE_ID,
        authority: "source-authoritative",
      },
      properties: {
        materialNumber: { type: "text", text: APPROVED_SAP_NATIVE_ID },
      },
    });

    const pairRelationship = canonical.relationships.find((relationship) =>
      relationship.kind === "REPRESENTS_SAME_PRODUCT" &&
      relationship.targetEntityId === APPROVED_SAP_MATERIAL_ID);
    expect(pairRelationship).toMatchObject({
      family: "project-assumption",
      sourceEntityId: windchill?.id,
      targetEntityId: APPROVED_SAP_MATERIAL_ID,
      evidenceIds: ["approved-wc-sap-assumption"],
      properties: {
        relationshipBasis: { type: "text", text: "approved-project-assumption" },
        approvedSourceEntityId: { type: "text", text: windchill?.id },
      },
    });
    expect(canonical.evidence).toEqual(expect.arrayContaining([
      expect.objectContaining({
        id: "approved-wc-sap-assumption",
        kind: "approved-project-assumption",
        source: "windchill",
        summary: expect.stringContaining("REPRESENTS_SAME_PRODUCT"),
      }),
    ]));

    const blockedStock = canonical.entities.find((entity) =>
      entity.id === "sap:stock-metric:blocked-stock");
    expect(blockedStock).toMatchObject({
      kind: "stock-metric",
      provenance: {
        source: "sap",
        nativeId: "MAT7893:Blocked stock",
        authority: "source-authoritative",
      },
      properties: {
        recordKind: { type: "text", text: "stock-metric" },
        plant: { type: "text", text: "1001" },
        unit: { type: "text", text: "EA" },
        value: { type: "number", number: 0 },
      },
    });
    expect(canonical.relationships).toEqual(expect.arrayContaining([
      expect.objectContaining({
        kind: "has-stock-record",
        sourceEntityId: APPROVED_SAP_MATERIAL_ID,
        targetEntityId: blockedStock?.id,
      }),
    ]));

    const unrelatedMaterials = canonical.entities
      .filter((entity) =>
        entity.provenance.source === "sap" &&
        (entity.kind === "material" || entity.kind === "source-representation") &&
        entity.id !== APPROVED_SAP_MATERIAL_ID);
    expect(unrelatedMaterials.length).toBeGreaterThan(0);
    for (const unrelated of unrelatedMaterials) {
      expect(canonical.relationships).not.toEqual(
        expect.arrayContaining([
          expect.objectContaining({
            kind: "REPRESENTS_SAME_PRODUCT",
            sourceEntityId: windchill?.id,
            targetEntityId: unrelated.id,
          }),
        ]),
      );
    }
  });
});
