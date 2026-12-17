import { describe, expect, it } from "vitest";
import type { IntelligenceEntity, IntelligenceProperty } from "./intelligence-v1";
import {
  buildRelationshipResolutionResultV1,
  buildRelationshipResultEnvelopeV1,
} from "./relationship-result-v1";
import {
  resolveWindchillSapMaterial,
  type WindchillSapMaterialResolution,
  type WindchillSapMaterialResolverConfig,
} from "../copilot/factual-retrieval/windchill-sap-material-resolver";
import { WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION } from "../plm-brain/universal/catalog/windchill-sap-relationship-catalog";

const config: WindchillSapMaterialResolverConfig = {
  ruleId: "WC_SAP_PART_MATERIAL",
  relationshipType: "REPRESENTS_SAME_PRODUCT",
  relationshipBasis: "approved-project-assumption",
  sourceCanonicalKinds: ["part", "part-occurrence"],
  targetCanonicalKinds: ["material", "source-representation"],
  exactIdentityFieldPairs: [{ sourceProperty: "partNumber", targetProperty: "materialNumber" }],
  preferredProductIdProperty: "preferredProductId",
  fuzzyIdentityFieldPairs: [{ sourceProperty: "partNumber", targetProperty: "materialNumber" }],
  minimumFuzzyScore: 0.92,
  ambiguityScoreDelta: 0.03,
};

const property = (text: string): IntelligenceProperty => ({ type: "text", text });

const entity = (
  id: string,
  application: "windchill" | "sap",
  nativeId: string,
  kind: string,
  properties: Record<string, IntelligenceProperty> = {},
): IntelligenceEntity => ({
  id,
  kind,
  displayName: id,
  identityQuality: "native",
  assertion: "fact",
  properties,
  provenance: {
    source: application,
    provider: `${application}-fixture`,
    nativeId,
    observedAt: "2026-12-04T00:00:00Z",
    authority: "source-authoritative",
  },
  temporal: {
    assembledAt: "2026-12-04T00:00:00Z",
    capturedAt: "2026-12-04T00:00:00Z",
    freshness: "current",
  },
});

const source = entity("windchill:part:42", "windchill", "OR:wt.part.WTPart:42", "part", {
  partNumber: property("PART-42"),
  preferredProductId: property("PRODUCT-42"),
});
const firstTarget = entity("sap:material:42", "sap", "SAP-MAT-42", "material", {
  materialNumber: property("PART-42"),
  preferredProductId: property("PRODUCT-42"),
});
const secondTarget = entity("sap:material:43", "sap", "SAP-MAT-43", "material", {
  materialNumber: property("PART-43"),
  preferredProductId: property("PRODUCT-43"),
});
const targetReference = (target: IntelligenceEntity) => ({
  application: "sap",
  canonicalKind: target.kind,
  canonicalId: target.id,
  nativeId: target.provenance.nativeId,
});

function envelope(
  resolution: WindchillSapMaterialResolution,
  options: {
    sourceEntity?: IntelligenceEntity;
    targets?: readonly IntelligenceEntity[];
    targetFactEntities?: readonly { targetEntityId: string; factEntityIds: readonly string[] }[];
    facts?: readonly { factId: string; sourceEntityId: string; fieldId: string }[];
    requestedFieldIds?: readonly string[];
    structuralEdgeReferences?: readonly {
      edgeId: string;
      sourceEntityId: string;
      targetEntityId: string;
      relationshipKind: string;
      evidenceIds: readonly string[];
    }[];
    stockMetricChildIds?: readonly string[];
  } = {},
) {
  const sourceEntity = options.sourceEntity ?? source;
  const targets = options.targets ?? [firstTarget, secondTarget];
  return buildRelationshipResultEnvelopeV1({
    source: {
      application: "windchill",
      canonicalKind: sourceEntity.kind,
      canonicalId: sourceEntity.id,
      nativeId: sourceEntity.provenance.nativeId,
    },
    relationship: {
      canonicalType: "REPRESENTS_SAME_PRODUCT",
      direction: "windchill-to-sap",
      catalogRuleId: config.ruleId,
      catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
      basis: "approved-project-assumption",
      policyEvidenceIds: resolution.resolutionMethod === "accepted-relationship-evidence"
        ? resolution.supportingEvidenceIds
        : [],
    },
    candidateTargets: targets.map(targetReference),
    resolution,
    pathTemplateId: config.ruleId,
    structuralEdgeReferences: options.structuralEdgeReferences ?? [],
    stockMetricChildIds: options.stockMetricChildIds ?? [],
    investigationId: "investigation-42",
    snapshotRevision: 7,
    authorizationDecisionId: "decision-42",
    targetFactEntities: options.targetFactEntities ?? [],
    requestedFieldIds: options.requestedFieldIds ?? [],
    facts: options.facts ?? [],
  });
}

function resolve(
  sourceEntity: IntelligenceEntity,
  targets: IntelligenceEntity[],
  evidence: Parameters<typeof resolveWindchillSapMaterial>[2] = [],
): WindchillSapMaterialResolution {
  return resolveWindchillSapMaterial(sourceEntity, targets, evidence, config);
}

describe("RelationshipResultEnvelopeV1", () => {
  it("returns a deterministic, fact-independent resolution result for one-to-many targets", () => {
    const targets = [secondTarget, firstTarget];
    const resolution = resolve(source, targets, targets.map((target) => ({
      sourceEntityId: source.id,
      targetEntityId: target.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
    })));
    const result = buildRelationshipResolutionResultV1({
      source: {
        application: "windchill",
        canonicalKind: source.kind,
        canonicalId: source.id,
        nativeId: source.provenance.nativeId,
      },
      relationship: {
        canonicalType: config.relationshipType,
        direction: "windchill-to-sap",
        catalogRuleId: config.ruleId,
        catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
        basis: config.relationshipBasis,
      },
      candidateTargets: targets.map(targetReference),
      resolution,
      investigationId: "investigation-42",
      snapshotRevision: 7,
      sourceVersion: "7",
      ontologyVersion: "1.2.0",
      authorizationDecisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    });

    expect(result).toMatchObject({
      contractVersion: "1.0",
      status: "resolved",
      recordResolution: {
        status: "resolved",
        selectedTargetIds: ["sap:material:42", "sap:material:43"],
      },
      targets: [
        { canonicalId: "sap:material:42" },
        { canonicalId: "sap:material:43" },
      ],
      binding: {
        investigationId: "investigation-42",
        snapshotRevision: 7,
        sourceVersion: "7",
        ontologyVersion: "1.2.0",
        authorizationDecisionId: "decision-42",
        requestId: "request-42",
        traceId: "trace-42",
      },
    });
    expect(result.relationship).not.toHaveProperty("policyEvidenceIds");
  });

  it("uses explicit ambiguous and not-found statuses without material targets", () => {
    const ambiguousSource = entity("wc-ambiguous", "windchill", "WC-A", "part", {
      partNumber: property("PART-IDENTITY-000042"),
    });
    const ambiguousTargets = [
      entity("near-1", "sap", "SAP-1", "material", {
        materialNumber: property("PART-IDENTITY-00004A"),
      }),
      entity("near-2", "sap", "SAP-2", "material", {
        materialNumber: property("PART-IDENTITY-00004B"),
      }),
    ];
    const ambiguousResolution = resolve(ambiguousSource, ambiguousTargets);
    const notFoundResolution = resolve(source, [secondTarget]);
    const build = (
      sourceEntity: IntelligenceEntity,
      resolution: WindchillSapMaterialResolution,
      targets: IntelligenceEntity[],
    ) =>
      buildRelationshipResolutionResultV1({
        source: {
          application: "windchill",
          canonicalKind: sourceEntity.kind,
          canonicalId: sourceEntity.id,
          nativeId: sourceEntity.provenance.nativeId,
        },
        relationship: {
          canonicalType: config.relationshipType,
          direction: "windchill-to-sap",
          catalogRuleId: config.ruleId,
          catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
          basis: config.relationshipBasis,
        },
        candidateTargets: targets.map(targetReference),
        resolution,
        investigationId: "investigation-42",
        snapshotRevision: 7,
        sourceVersion: "7",
        ontologyVersion: "1.2.0",
        authorizationDecisionId: "decision-42",
        requestId: "request-42",
        traceId: "trace-42",
      });

    expect(build(ambiguousSource, ambiguousResolution, ambiguousTargets)).toMatchObject({
      status: "ambiguous",
      targets: [],
    });
    expect(build(source, notFoundResolution, [secondTarget])).toMatchObject({
      status: "not-found",
      targets: [],
    });
  });

  it("composes accepted relationship evidence separately from record-resolution evidence", () => {
    const resolution = resolve(source, [firstTarget, secondTarget], [{
      sourceEntityId: source.id,
      targetEntityId: secondTarget.id,
      relationshipType: "REPRESENTS_SAME_PRODUCT",
      relationshipBasis: "approved-project-assumption",
      evidenceIds: ["approved-link-43"],
    }]);

    expect(envelope(resolution)).toMatchObject({
      source: {
        application: "windchill",
        canonicalKind: "part",
        canonicalId: "windchill:part:42",
        nativeId: "OR:wt.part.WTPart:42",
      },
      relationship: {
        canonicalType: "REPRESENTS_SAME_PRODUCT",
        direction: "windchill-to-sap",
        catalogRuleId: "WC_SAP_PART_MATERIAL",
        catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
        basis: "approved-project-assumption",
        policyEvidenceIds: ["approved-link-43"],
      },
      targets: [{
        application: "sap",
        canonicalKind: "material",
        canonicalId: "sap:material:43",
        nativeId: "SAP-MAT-43",
      }],
      recordResolution: {
        method: "accepted-relationship-evidence",
        selectedTargetIds: ["sap:material:43"],
        score: null,
        policyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
        candidates: [
          { targetEntityId: "sap:material:43", disposition: "selected" },
          {
            targetEntityId: "sap:material:42",
            disposition: "rejected",
            rejectionReason: "no-accepted-relationship-evidence",
          },
        ],
      },
    });
    expect(resolution.supportingEvidenceIds).toEqual(["approved-link-43"]);
  });

  it.each([
    ["exact identity", "exact-identity-field", "PART-42", "PRODUCT-OTHER"],
    ["preferred product ID", "exact-preferred-product-id", "PART-OTHER", "PRODUCT-42"],
    ["fuzzy identity", "fuzzy-identity-field", "PART-IDENTITY-00004Z", "PRODUCT-OTHER"],
  ] as const)("preserves %s metadata and distinct source/target IDs", (_label, method, partNumber, productId) => {
    const sourcePartNumber = method === "fuzzy-identity-field"
      ? "PART-IDENTITY-000042"
      : "PART-42";
    const sourceEntity = entity("wc-id", "windchill", "WC-NATIVE", "part", {
      partNumber: property(sourcePartNumber),
      preferredProductId: property("PRODUCT-42"),
    });
    const target = entity("sap-id", "sap", "SAP-NATIVE", "material", {
      materialNumber: property(partNumber),
      preferredProductId: property(productId),
    });
    const result = envelope(resolve(sourceEntity, [target]), {
      sourceEntity,
      targets: [target],
    });

    expect(result.source.canonicalId).toBe("wc-id");
    expect(result.targets[0].canonicalId).toBe("sap-id");
    expect(result.recordResolution).toMatchObject({
      method,
      selectedTargetIds: ["sap-id"],
      policyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
      candidates: [{
        targetEntityId: "sap-id",
        disposition: "selected",
        matchedFieldPair: { sourceProperty: expect.any(String), targetProperty: expect.any(String) },
      }],
    });
    expect(result.completeness.status).toBe("no-fact");
  });

  it("returns no targets for ambiguous and unresolved resolution and never represents a missing fact as zero", () => {
    const ambiguousSource = entity("wc-ambiguous", "windchill", "WC-A", "part", {
      partNumber: property("PART-IDENTITY-000042"),
    });
    const nearTargets = [
      entity("sap-near-1", "sap", "SAP-1", "material", {
        materialNumber: property("PART-IDENTITY-00004A"),
      }),
      entity("sap-near-2", "sap", "SAP-2", "material", {
        materialNumber: property("PART-IDENTITY-00004B"),
      }),
    ];
    const ambiguous = envelope(resolve(ambiguousSource, nearTargets), { targets: nearTargets });
    const unresolved = envelope(resolve(ambiguousSource, [
      entity("sap-unrelated", "sap", "SAP-3", "material", {
        materialNumber: property("UNRELATED"),
      }),
    ]));

    expect(ambiguous.targets).toEqual([]);
    expect(ambiguous.recordResolution.selectedTargetIds).toEqual([]);
    expect(ambiguous.completeness).toMatchObject({
      status: "ambiguous",
      reason: "resolution-ambiguous",
      continuationAvailable: false,
    });
    expect(ambiguous.recordResolution.candidates.every(
      (candidate) => candidate.disposition !== "selected",
    )).toBe(true);
    expect(unresolved.targets).toEqual([]);
    expect(unresolved.completeness).toMatchObject({
      status: "unresolved",
      reason: "no-target-match",
    });

    const acceptedWithoutFacts = envelope(resolve(source, [firstTarget], [{
      sourceEntityId: source.id,
      targetEntityId: firstTarget.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
    }]));
    expect(acceptedWithoutFacts.completeness).toMatchObject({
      status: "no-fact",
      matchedTargetCount: 1,
      returnedFactCount: 0,
      reason: "no-returned-facts",
    });
  });

  it("associates each stock child fact with only its owning Material across plants", () => {
    const targets = [firstTarget, secondTarget];
    const associations = [
      { targetEntityId: firstTarget.id, factEntityIds: ["stock-42-plant-a", "stock-42-plant-b"] },
      { targetEntityId: secondTarget.id, factEntityIds: ["stock-43-plant-a", "stock-43-plant-b"] },
    ];
    const edges = associations.flatMap((association) =>
      association.factEntityIds.map((childId) => ({
        edgeId: `edge-${childId}`,
        sourceEntityId: association.targetEntityId,
        targetEntityId: childId,
        relationshipKind: "has-stock-record",
        evidenceIds: [`evidence-${childId}`],
      })),
    );
    const facts = associations.flatMap((association) =>
      association.factEntityIds.map((childId, plantIndex) => ({
        factId: `fact-${childId}`,
        sourceEntityId: childId,
        fieldId: `sap.stock.plant-${plantIndex}`,
      })),
    );
    const resolution = resolve(source, targets, [
      ...targets.map((target) => ({
        sourceEntityId: source.id,
        targetEntityId: target.id,
        relationshipType: config.relationshipType,
        relationshipBasis: config.relationshipBasis,
        evidenceIds: [`policy-${target.id}`],
      })),
    ]);

    const result = envelope(resolution, {
      targets,
      targetFactEntities: associations,
      structuralEdgeReferences: edges,
      stockMetricChildIds: edges.map((edge) => edge.targetEntityId),
      facts,
    });

    expect(result.targets.map((target) => target.canonicalId))
      .toEqual(["sap:material:42", "sap:material:43"]);
    expect(result.traversal.structuralEdgeReferences).toEqual(edges);
    expect(result.traversal.stockMetricChildIds).toEqual([
      "stock-42-plant-a",
      "stock-42-plant-b",
      "stock-43-plant-a",
      "stock-43-plant-b",
    ]);
    expect(result.retrievedFactIds).toEqual([
      {
        factId: "fact-stock-42-plant-a",
        ownerEntityId: "stock-42-plant-a",
        fieldId: "sap.stock.plant-0",
        materialEntityId: "sap:material:42",
        stockMetricEntityId: "stock-42-plant-a",
      },
      {
        factId: "fact-stock-42-plant-b",
        ownerEntityId: "stock-42-plant-b",
        fieldId: "sap.stock.plant-1",
        materialEntityId: "sap:material:42",
        stockMetricEntityId: "stock-42-plant-b",
      },
      {
        factId: "fact-stock-43-plant-a",
        ownerEntityId: "stock-43-plant-a",
        fieldId: "sap.stock.plant-0",
        materialEntityId: "sap:material:43",
        stockMetricEntityId: "stock-43-plant-a",
      },
      {
        factId: "fact-stock-43-plant-b",
        ownerEntityId: "stock-43-plant-b",
        fieldId: "sap.stock.plant-1",
        materialEntityId: "sap:material:43",
        stockMetricEntityId: "stock-43-plant-b",
      },
    ]);
    expect(result.completeness).toMatchObject({
      status: "complete",
      matchedTargetCount: 2,
      returnedTargetCount: 2,
      matchedFactCount: 4,
      returnedFactCount: 4,
      continuationAvailable: false,
    });
  });

  it("marks a resolved one-to-many result partial when one target has no returned facts", () => {
    const result = envelope(resolve(source, [firstTarget, secondTarget], [
      ...[firstTarget, secondTarget].map((target) => ({
        sourceEntityId: source.id,
        targetEntityId: target.id,
        relationshipType: config.relationshipType,
        relationshipBasis: config.relationshipBasis,
      })),
    ]), {
      targetFactEntities: [{ targetEntityId: firstTarget.id, factEntityIds: [firstTarget.id] }],
      facts: [{ factId: "fact-42", sourceEntityId: firstTarget.id, fieldId: "sap.stock.value" }],
    });

    expect(result.completeness).toMatchObject({
      status: "partial",
      matchedTargetCount: 2,
      returnedTargetCount: 2,
      reason: "requested-facts-missing-for-some-targets",
      continuationAvailable: false,
    });
  });

  it("marks a target partial when only some requested fields have facts", () => {
    const result = envelope(resolve(source, [firstTarget], [{
      sourceEntityId: source.id,
      targetEntityId: firstTarget.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
    }]), {
      targetFactEntities: [{ targetEntityId: firstTarget.id, factEntityIds: [firstTarget.id] }],
      requestedFieldIds: ["sap.stock.value", "sap.stock.unit"],
      facts: [{
        factId: "fact-value",
        sourceEntityId: firstTarget.id,
        fieldId: "sap.stock.value",
      }],
    });

    expect(result.completeness).toMatchObject({
      status: "partial",
      reason: "requested-facts-missing-for-some-targets",
      matchedFactCount: 1,
      returnedFactCount: 1,
    });
  });
});
