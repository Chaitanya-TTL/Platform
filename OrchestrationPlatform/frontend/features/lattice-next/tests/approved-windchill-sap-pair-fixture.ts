import { existsSync, readFileSync } from "node:fs";
import type {
  EngineeringIntelligenceInvestigationV1,
  EngineeringProvenance,
  IntelligenceEntity,
  IntelligenceRelationship,
  TemporalContext,
} from "../contracts/intelligence-v1";
import { isEngineeringIntelligenceInvestigationV1 } from "../contracts/intelligence-v1";

export const APPROVED_WINDCHILL_NATIVE_ID = "OR:wt.part.WTPart:1717121";
export const APPROVED_SAP_NATIVE_ID = "MAT7893";
export const APPROVED_SAP_MATERIAL_ID = "sap:material:mat7893";

const fallbackTemporal: TemporalContext = {
  capturedAt: "2026-12-07T10:00:00Z",
  assembledAt: "2026-12-07T10:05:00Z",
  freshness: "current",
};

const fallbackCapturedAt = "2026-12-07T10:00:00Z";
const fallbackAssembledAt = "2026-12-07T10:05:00Z";

const fallbackProvenance = (
  source: "windchill" | "sap",
  nativeId: string,
  provider: string,
): EngineeringProvenance => ({
  source,
  provider,
  nativeId,
  observedAt: fallbackTemporal.capturedAt ?? fallbackCapturedAt,
  authority: "source-authoritative",
});

function fallbackUnrelatedMaterial(): IntelligenceEntity {
  return {
    id: "sap:material:mat9999",
    kind: "source-representation",
    displayName: "MAT9999",
    identityQuality: "native",
    assertion: "fact",
    properties: {
      materialNumber: { type: "text", text: "MAT9999" },
    },
    provenance: fallbackProvenance("sap", "MAT9999", "sap-approved-pair-fixture"),
    temporal: fallbackTemporal,
  };
}

function fallbackCanonical(investigationId: string): EngineeringIntelligenceInvestigationV1 {
  const windchillProvenance = fallbackProvenance(
    "windchill",
    APPROVED_WINDCHILL_NATIVE_ID,
    "windchill-approved-pair-fixture",
  );
  const sapProvenance = fallbackProvenance(
    "sap",
    APPROVED_SAP_NATIVE_ID,
    "sap-approved-pair-fixture",
  );
  const windchill: IntelligenceEntity = {
    id: "windchill:0:0000003874/0000003874#0",
    kind: "part-occurrence",
    displayName: "Steering",
    identityQuality: "native",
    assertion: "fact",
    properties: {
      "Part ID": { type: "text", text: APPROVED_WINDCHILL_NATIVE_ID },
    },
    provenance: windchillProvenance,
    temporal: fallbackTemporal,
  };
  const material: IntelligenceEntity = {
    id: APPROVED_SAP_MATERIAL_ID,
    kind: "source-representation",
    displayName: "MAT7893",
    identityQuality: "native",
    assertion: "fact",
    properties: {
      materialNumber: { type: "text", text: APPROVED_SAP_NATIVE_ID },
      preferredProductId: { type: "text", text: APPROVED_SAP_NATIVE_ID },
    },
    provenance: sapProvenance,
    temporal: fallbackTemporal,
  };
  const blockedStock: IntelligenceEntity = {
    id: "sap:stock-metric:blocked-stock",
    kind: "stock-metric",
    displayName: "Blocked stock",
    identityQuality: "native",
    assertion: "fact",
    properties: {
      value: { type: "number", number: 0 },
      plant: { type: "text", text: "1001" },
      unit: { type: "text", text: "EA" },
      recordKind: { type: "text", text: "stock-metric" },
    },
    provenance: {
      ...sapProvenance,
      nativeId: "MAT7893:Blocked stock",
      artifactReference: "sap:stock-metric:blocked-stock",
    },
    temporal: fallbackTemporal,
  };

  return {
    contractVersion: "1.0",
    investigationId,
    subject: {
      id: windchill.id,
      displayName: "Steering",
      candidateIds: [windchill.id, material.id],
      confidence: "verified",
      reasons: ["Approved pair-specific canonical fixture"],
      provenance: windchillProvenance,
      temporal: fallbackTemporal,
    },
    entities: [windchill, material, fallbackUnrelatedMaterial(), blockedStock],
    relationships: [],
    evidence: [],
    findings: [],
    sources: [
      { entityId: windchill.id, source: "windchill", status: "available", provenance: windchillProvenance },
      { entityId: material.id, source: "sap", status: "available", provenance: sapProvenance },
    ],
    identityClusters: [],
    temporal: fallbackTemporal,
    summary: {
      entityCount: 4,
      relationshipCount: 0,
      evidenceCount: 0,
      findingCount: 0,
      availableSourceCount: 2,
      partialSourceCount: 0,
      status: "success",
    },
  };
}

function findApprovedWindchillPart(
  canonical: EngineeringIntelligenceInvestigationV1,
): IntelligenceEntity | undefined {
  return canonical.entities.find((entity) =>
    entity.provenance.source === "windchill" &&
    (entity.kind === "part" || entity.kind === "part-occurrence") &&
    (entity.provenance.nativeId === APPROVED_WINDCHILL_NATIVE_ID ||
      entity.properties["Part ID"]?.text === APPROVED_WINDCHILL_NATIVE_ID ||
      entity.properties.partNumber?.text === APPROVED_WINDCHILL_NATIVE_ID));
}

function findApprovedSapMaterial(
  canonical: EngineeringIntelligenceInvestigationV1,
): IntelligenceEntity | undefined {
  return canonical.entities.find((entity) =>
    entity.provenance.source === "sap" &&
    (entity.provenance.nativeId === APPROVED_SAP_NATIVE_ID ||
      entity.properties.materialNumber?.text === APPROVED_SAP_NATIVE_ID ||
      entity.properties.preferredProductId?.text === APPROVED_SAP_NATIVE_ID));
}

function findBlockedStock(
  canonical: EngineeringIntelligenceInvestigationV1,
): IntelligenceEntity | undefined {
  return canonical.entities.find((entity) =>
    entity.provenance.source === "sap" &&
    entity.kind === "stock-metric" &&
    entity.properties.recordKind?.text === "stock-metric" &&
    entity.properties.plant?.text === "1001" &&
    entity.properties.unit?.text === "EA" &&
    entity.properties.value?.number === 0 &&
    (entity.id.includes("blocked-stock") || entity.properties.attribute?.text === "Blocked stock"));
}

export function buildApprovedPairFixture(options: {
  investigationId: string;
}): { canonical: EngineeringIntelligenceInvestigationV1 } {
  const snapshotUrl = new URL(
    "../../../.lattice-data/investigations/lattice-01e91f4c-e411-463a-b320-7f9d65662961/snapshot.json",
    import.meta.url,
  );
  let sourceCanonical: EngineeringIntelligenceInvestigationV1 =
    fallbackCanonical(options.investigationId);

  if (existsSync(snapshotUrl)) {
    try {
      const snapshotJson: unknown = JSON.parse(readFileSync(snapshotUrl, "utf8"));
      if (snapshotJson && typeof snapshotJson === "object" && "canonical" in snapshotJson) {
        const canonicalSnapshot = (snapshotJson as { canonical?: unknown }).canonical;
        if (canonicalSnapshot && typeof canonicalSnapshot === "object" && "value" in canonicalSnapshot) {
          const candidate = (canonicalSnapshot as { value: unknown }).value;
          if (isEngineeringIntelligenceInvestigationV1(candidate)) {
            sourceCanonical = candidate;
          }
        }
      }
    } catch {
      sourceCanonical = fallbackCanonical(options.investigationId);
    }
  }

  if (
    !findApprovedWindchillPart(sourceCanonical) ||
    !findApprovedSapMaterial(sourceCanonical) ||
    !findBlockedStock(sourceCanonical)
  ) {
    sourceCanonical = fallbackCanonical(options.investigationId);
  }
  const windchillEntity = findApprovedWindchillPart(sourceCanonical);
  const sapMaterial = findApprovedSapMaterial(sourceCanonical);
  const blockedStock = findBlockedStock(sourceCanonical);
  if (!windchillEntity || !sapMaterial || !blockedStock) {
    throw new Error("Approved pair fixture could not locate the canonical Part, Material, or blocked-stock child.");
  }
  const hasUnrelatedSapMaterial = sourceCanonical.entities.some((entity) =>
    entity.provenance.source === "sap" &&
    (entity.kind === "material" || entity.kind === "source-representation") &&
    entity.id !== sapMaterial.id);
  const entities = hasUnrelatedSapMaterial
    ? sourceCanonical.entities
    : [...sourceCanonical.entities, fallbackUnrelatedMaterial()];

  const temporal: TemporalContext = {
    capturedAt: blockedStock.temporal.capturedAt ?? fallbackCapturedAt,
    assembledAt: blockedStock.temporal.assembledAt ?? fallbackAssembledAt,
    freshness: "current",
  };
  const relationship: IntelligenceRelationship = {
    id: "approved-wc-sap-same-product",
    kind: "REPRESENTS_SAME_PRODUCT",
    family: "project-assumption",
    sourceEntityId: windchillEntity.id,
    targetEntityId: sapMaterial.id,
    assertion: "fact",
    evidenceIds: ["approved-wc-sap-assumption"],
    properties: {
      relationshipBasis: { type: "text", text: "approved-project-assumption" },
      approvedSourceEntityId: { type: "text", text: windchillEntity.id },
    },
    provenance: {
      source: "windchill",
      provider: "approved-project-assumption-fixture",
      nativeId: APPROVED_WINDCHILL_NATIVE_ID,
      observedAt: temporal.capturedAt ?? fallbackCapturedAt,
      authority: "backend-derived",
    },
    temporal,
  };
  const stockOwnershipRelationship: IntelligenceRelationship = {
    id: "sap-material-mat7893-blocked-stock",
    kind: "has-stock-record",
    family: "structure",
    sourceEntityId: sapMaterial.id,
    targetEntityId: blockedStock.id,
    assertion: "fact",
    evidenceIds: ["sap-mat7893-blocked-stock-evidence"],
    properties: {},
    provenance: blockedStock.provenance,
    temporal,
  };
  const relationships = [
    ...sourceCanonical.relationships.filter((edge) =>
      edge.id !== relationship.id &&
      edge.id !== stockOwnershipRelationship.id),
    relationship,
    stockOwnershipRelationship,
  ];
  const evidence = [
    ...sourceCanonical.evidence,
    {
      id: "approved-wc-sap-assumption",
      kind: "approved-project-assumption",
      summary: "Approved project assumption: Windchill Part represents the same product as SAP Material (REPRESENTS_SAME_PRODUCT).",
      source: "windchill",
      provenance: relationship.provenance,
      temporal,
    },
    {
      id: "sap-mat7893-blocked-stock-evidence",
      kind: "source-field",
      summary: "SAP MAT7893 blocked stock is 0 EA at plant 1001.",
      source: "sap",
      fieldId: "sap.stock.blocked",
      sourceFieldName: "value",
      provenance: blockedStock.provenance,
      temporal,
    },
  ];
  const uniqueEvidence = [...new Map(evidence.map((item) => [item.id, item])).values()];

  return {
    canonical: {
      ...sourceCanonical,
      investigationId: options.investigationId,
      subject: {
        ...sourceCanonical.subject,
        candidateIds: [...new Set([
          ...sourceCanonical.subject.candidateIds,
          windchillEntity.id,
          sapMaterial.id,
        ])],
        confidence: "verified",
        reasons: ["Approved pair-specific canonical fixture"],
        provenance: windchillEntity.provenance,
        temporal,
      },
      entities,
      relationships,
      evidence: uniqueEvidence,
      temporal,
      summary: {
        ...sourceCanonical.summary,
        entityCount: entities.length,
        relationshipCount: relationships.length,
        evidenceCount: uniqueEvidence.length,
      },
    },
  };
}
