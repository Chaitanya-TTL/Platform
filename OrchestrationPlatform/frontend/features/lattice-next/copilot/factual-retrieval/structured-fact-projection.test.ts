import { describe, expect, it, vi } from "vitest";
import type {
  EngineeringIntelligenceInvestigationV1,
  EngineeringProvenance,
  IntelligenceEntity,
  IntelligenceSourceFieldMetadata,
  IntelligenceRelationship,
} from "../../contracts/intelligence-v1";
import { isEngineeringIntelligenceInvestigationV1 } from "../../contracts/intelligence-v1";
import {
  asCorrelationId,
  asExecutionId,
  asInvestigationId,
} from "../../kernel/contracts/investigation-identity";
import type { InvestigationSnapshot } from "../../kernel/contracts/investigation-snapshot";
import type { SourceOperationStatus } from "../../kernel/contracts/source-operation";
import { ensureInvestigationKnowledgeGraph } from "../../plm-brain/universal/ensure-investigation-knowledge-graph";
import {
  projectApplicationParticipation,
  projectStructuredFacts,
} from "./structured-fact-projection";
import { createFactualEvidenceService } from "./factual-evidence-service";
import { windchillCodebeamerRelationshipCatalog } from "./windchill-codebeamer-relationship-catalog";
import {
  APPROVED_SAP_MATERIAL_ID,
  APPROVED_SAP_NATIVE_ID,
  buildApprovedPairFixture,
} from "../../tests/approved-windchill-sap-pair-fixture";
import steeringSnapshot from "../../plm-brain/lattice-downloaded-jsons/steering-lattice-2026-10-23T04-55-26-968Z.json";

vi.mock("server-only", () => ({}));

const capturedAt = "2026-11-18T10:00:00Z";
const assembledAt = "2026-11-19T10:00:00Z";
const investigationId = asInvestigationId("investigation-42");
const sourceProvenance: EngineeringProvenance = {
  source: "codebeamer",
  provider: "codebeamer-synthetic-fixture",
  nativeId: "REQ-42",
  nativeRevision: "R7",
  artifactReference: "codebeamer-req-42",
  observedAt: capturedAt,
  authority: "source-authoritative",
};

type FactualEvidenceService = ReturnType<typeof createFactualEvidenceService>;
type FactEvidencePlan = Parameters<FactualEvidenceService["retrieveFacts"]>[1];
type FactSnapshotBinding = Parameters<FactualEvidenceService["retrieveFacts"]>[2];
type FactAuthorization = Parameters<FactualEvidenceService["retrieveFacts"]>[3];

function sourceEntity(): IntelligenceEntity {
  return {
    id: "codebeamer-req-42",
    kind: "requirement",
    displayName: "Synthetic requirement",
    identityQuality: "native",
    assertion: "fact",
    properties: {},
    sourceFieldMetadata: {
      title: [{
        sourceValue: " Exact source title ",
        sourceFieldName: "requirement.name",
        sourceTransformations: [{
          ruleId: "trim-display",
          ruleVersion: "1",
          operation: "display-normalization",
          reversible: true,
        }],
        candidateId: "title-candidate-1",
        displayValue: "Exact source title",
        sourceProvenance,
        sourceAuthority: "source-authoritative",
        observedAt: capturedAt,
        extractedAt: assembledAt,
        effectiveAt: "2026-11-18T00:00:00Z",
        validFrom: "2026-11-18T00:00:00Z",
        validTo: "2026-12-18T00:00:00Z",
        freshness: "current",
        completeness: "partial",
        citationIds: ["evidence-42"],
        sourceScope: {
          revision: "R7",
          dimensions: [{
            dimensionId: "configuration",
            label: "Configuration",
            exactValue: "US",
            valueType: "text",
          }],
        },
      }],
    },
    provenance: sourceProvenance,
    temporal: { assembledAt, capturedAt, freshness: "current" },
  };
}

function snapshot(options: {
  revision?: number;
  canonicalRevision?: number;
  lifecycle?: InvestigationSnapshot["lifecycle"];
  completeness?: InvestigationSnapshot["completeness"]["overall"];
  operationStatus?: SourceOperationStatus;
  acceptedEvidenceIds?: readonly string[];
  selectedNativeId?: string;
} = {}): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const revision = options.revision ?? 7;
  const entity = sourceEntity();
  const temporal = { assembledAt, capturedAt, freshness: "current" as const };
  const canonical: EngineeringIntelligenceInvestigationV1 = {
    contractVersion: "1.0",
    investigationId,
    subject: {
      id: "subject-42",
      displayName: "Synthetic subject",
      candidateIds: [],
      confidence: "verified",
      reasons: [],
      provenance: {
        provider: "synthetic-fixture",
        observedAt: assembledAt,
        authority: "backend-derived",
      },
      temporal,
    },
    entities: [entity],
    relationships: [],
    evidence: [{
      id: "evidence-42",
      kind: "source-field",
      summary: "Synthetic field evidence",
      source: "codebeamer",
      provenance: {
        ...sourceProvenance,
        artifactReference: entity.id,
      },
      temporal,
    }],
    findings: [],
    sources: [{
      entityId: entity.id,
      source: "codebeamer",
      status: "partial",
      provenance: sourceProvenance,
    }],
    identityClusters: [],
    temporal,
    summary: {
      entityCount: 1,
      relationshipCount: 0,
      evidenceCount: 1,
      findingCount: 0,
      availableSourceCount: 0,
      partialSourceCount: 1,
      status: "partial",
    },
  };
  const operationStatus = options.operationStatus ?? "partial";
  const executionIdentity = {
    investigationId,
    revision,
    executionEpoch: 1,
    executionId: asExecutionId("exec-codebeamer-gather"),
    correlationId: asCorrelationId("corr-codebeamer-gather"),
    source: "codebeamer",
    operation: "gather-intelligence",
    attempt: 1,
  } as const;

  return {
    identity: { investigationId, revision, executionEpoch: 1 },
    lifecycle: options.lifecycle ?? "partial",
    subjectLabel: "Synthetic subject",
    query: "Synthetic fixture query",
    selections: [{
      source: "codebeamer",
      nativeId: options.selectedNativeId ?? "REQ-42",
      displayName: "Synthetic requirement",
    }],
    executions: {
      "codebeamer:gather-intelligence": {
        identity: executionIdentity,
        status: operationStatus,
        capturedAt,
        freshness: "current",
        warnings: [],
      },
    },
    acceptedEvidenceIds: options.acceptedEvidenceIds ?? ["evidence-42"],
    completeness: {
      overall: options.completeness ?? "partial",
      requestedSources: ["codebeamer"],
      successfulSources: [],
      partialSources: ["codebeamer"],
      failedSources: [],
      pendingSources: [],
      limitations: [],
    },
    canonical: {
      revision: options.canonicalRevision ?? revision,
      publishedAt: assembledAt,
      value: canonical,
    },
    warnings: [],
    createdAt: assembledAt,
    updatedAt: assembledAt,
  };
}

function windchillSnapshot(): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = snapshot();
  const canonicalSnapshot = base.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
  const provenance: EngineeringProvenance = {
    source: "windchill",
    provider: "windchill-synthetic-fixture",
    nativeId: "WT-PART-17",
    nativeRevision: "A",
    artifactReference: "windchill-part-17",
    observedAt: capturedAt,
    authority: "source-authoritative",
  };
  const entity: IntelligenceEntity = {
    ...sourceEntity(),
    id: "windchill-part-17",
    kind: "part",
    sourceFieldMetadata: {
      weight: [{
        sourceValue: { Value: 5.2, Unit: "kg" },
        sourceFieldName: "requirements.part.customAttributes.weight",
        candidateId: "weight-candidate-17",
        sourceProvenance: provenance,
        sourceAuthority: "source-authoritative",
        observedAt: capturedAt,
        freshness: "current",
        citationIds: ["evidence-17"],
        sourceScope: {
          revision: "A",
          dimensions: [{
            dimensionId: "plant",
            label: "Plant",
            exactValue: "plant-7",
            valueType: "identifier",
          }],
        },
        sourceAdapterMetadata: {
          adapterId: "windchill-part-facts",
          schemaVersion: "1.0",
          metadata: { representation: "value-unit-v1" },
        },
      }],
    },
    provenance,
  };
  const evidence = {
    id: "evidence-17",
    kind: "source-field",
    summary: "Synthetic weight evidence",
    source: "windchill",
    fieldId: "windchill.part.weight",
    sourceFieldName: "requirements.part.customAttributes.weight",
    provenance,
    temporal: { assembledAt, capturedAt, freshness: "current" as const },
  };
  const priorExecution = base.executions["codebeamer:gather-intelligence"];

  return {
    ...base,
    selections: [{
      source: "windchill",
      nativeId: "WT-PART-17",
      displayName: "Synthetic part",
    }],
    executions: {
      "windchill:gather-intelligence": {
        ...priorExecution,
        identity: { ...priorExecution.identity, source: "windchill" },
      },
    },
    acceptedEvidenceIds: ["evidence-17"],
    completeness: {
      ...base.completeness,
      requestedSources: ["windchill"],
      successfulSources: [],
      partialSources: ["windchill"],
    },
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonicalSnapshot.value,
        entities: [entity],
        evidence: [evidence],
        sources: [{
          entityId: entity.id,
          source: "windchill",
          status: "partial",
          provenance,
        }],
      },
    },
  };
}

function configitSnapshot(): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = snapshot();
  const canonicalSnapshot = base.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
  const provenance: EngineeringProvenance = {
    source: "configit",
    provider: "configit-synthetic-fixture",
    nativeId: "PM-17",
    nativeRevision: "R2",
    artifactReference: "configit-product-model-17",
    observedAt: capturedAt,
    authority: "source-authoritative",
  };
  const entity: IntelligenceEntity = {
    ...sourceEntity(),
    id: "configit-product-model-17",
    kind: "product-model",
    sourceFieldMetadata: {
      description: [{
        sourceValue: "Product model description",
        sourceFieldName: "productModel.description",
        nativeRecordKind: "product-model",
        candidateId: "description-candidate-17",
        sourceProvenance: provenance,
        sourceAuthority: "source-authoritative",
        observedAt: capturedAt,
        freshness: "current",
        citationIds: ["evidence-configit-17"],
        sourceScope: {
          revision: "R2",
          dimensions: [{
            dimensionId: "product-line",
            label: "Product line",
            exactValue: "industrial",
            valueType: "text",
          }],
        },
      }],
    },
    provenance,
  };
  const evidence = {
    id: "evidence-configit-17",
    kind: "source-field",
    summary: "Synthetic product-model evidence",
    source: "configit",
    fieldId: "configit.product-model.description",
    sourceFieldName: "productModel.description",
    provenance,
    temporal: { assembledAt, capturedAt, freshness: "current" as const },
  };
  const priorExecution = base.executions["codebeamer:gather-intelligence"];

  return {
    ...base,
    selections: [{
      source: "configit",
      nativeId: "PM-17",
      displayName: "Synthetic product model",
    }],
    executions: {
      "configit:gather-intelligence": {
        ...priorExecution,
        identity: { ...priorExecution.identity, source: "configit" },
      },
    },
    acceptedEvidenceIds: ["evidence-configit-17"],
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonicalSnapshot.value,
        entities: [entity],
        evidence: [evidence],
        sources: [{
          entityId: entity.id,
          source: "configit",
          status: "available",
          provenance,
        }],
      },
    },
  };
}

function sapSnapshot(options: {
  kind?: string;
  displayName?: string;
  sourceFieldName?: string;
  nativeRecordKind?: string;
} = {}): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = snapshot();
  const canonicalSnapshot = base.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
  const provenance: EngineeringProvenance = {
    source: "sap",
    provider: "sap-synthetic-fixture",
    nativeId: "000000000000000042",
    nativeRevision: "2026-11",
    artifactReference: "sap-material-42",
    observedAt: capturedAt,
    authority: "source-authoritative",
  };
  const entity: IntelligenceEntity = {
    ...sourceEntity(),
    id: "sap-material-42",
    kind: options.kind ?? "material-master",
    displayName: options.displayName ?? "Synthetic material",
    sourceFieldMetadata: {
      stock: [{
        sourceValue: 0,
        sourceFieldName: options.sourceFieldName ?? "custom.stockAvailable",
        nativeRecordKind: options.nativeRecordKind ?? "material-master",
        candidateId: "sap-stock-candidate-42",
        sourceProvenance: provenance,
        sourceAuthority: "source-authoritative",
        observedAt: capturedAt,
        freshness: "current",
        citationIds: ["evidence-sap-42"],
        sourceScope: {
          revision: "2026-11",
          dimensions: [{
            dimensionId: "plant",
            label: "Plant",
            exactValue: "1000",
            valueType: "identifier",
          }, {
            dimensionId: "unit",
            label: "Unit",
            exactValue: "EA",
            valueType: "text",
            unit: "EA",
          }],
        },
      }],
    },
    provenance,
  };
  const evidence = {
    id: "evidence-sap-42",
    kind: "source-field",
    summary: "Synthetic SAP stock evidence",
    source: "sap",
    sourceFieldName: options.sourceFieldName ?? "custom.stockAvailable",
    provenance: { ...provenance, artifactReference: entity.id },
    temporal: { assembledAt, capturedAt, freshness: "current" as const },
  };
  const priorExecution = base.executions["codebeamer:gather-intelligence"];

  return {
    ...base,
    selections: [{
      source: "sap",
      nativeId: "000000000000000042",
      displayName: "Synthetic material",
    }],
    executions: {
      "sap:gather-intelligence": {
        ...priorExecution,
        identity: { ...priorExecution.identity, source: "sap" },
      },
    },
    acceptedEvidenceIds: ["evidence-sap-42"],
    completeness: {
      ...base.completeness,
      requestedSources: ["sap"],
      successfulSources: ["sap"],
      partialSources: [],
    },
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonicalSnapshot.value,
        entities: [entity],
        evidence: [evidence],
        sources: [{
          entityId: entity.id,
          source: "sap",
          status: "available",
          provenance,
        }],
      },
    },
  };
}

function crossSystemSnapshot(
  sapOptions: Parameters<typeof sapSnapshot>[0] = {},
): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const snapshots = [snapshot(), configitSnapshot(), sapSnapshot(sapOptions), windchillSnapshot()];
  const base = snapshots[0];
  if (!base.canonical) throw new Error("Fixture requires a canonical snapshot.");

  const canonicalValues = snapshots.map((item) => {
    if (!item.canonical) throw new Error("Fixture requires a canonical snapshot.");
    return item.canonical.value;
  });
  const acceptedEvidenceIds = snapshots.flatMap((item) => item.acceptedEvidenceIds);
  return {
    ...base,
    selections: snapshots.flatMap((item) => item.selections),
    executions: Object.assign({}, ...snapshots.map((item) => item.executions)),
    acceptedEvidenceIds,
    completeness: {
      ...base.completeness,
      requestedSources: ["codebeamer", "configit", "sap", "windchill"],
      successfulSources: ["codebeamer", "sap"],
      partialSources: ["configit", "windchill"],
    },
    canonical: {
      ...base.canonical,
      value: {
        ...base.canonical.value,
        entities: canonicalValues.flatMap((value) => value.entities),
        evidence: canonicalValues.flatMap((value) => value.evidence),
        sources: canonicalValues.flatMap((value) => value.sources),
      },
    },
  };
}

type RelationshipTestField = {
  name: string;
  value: unknown;
  recordKind?: string;
  dimensions?: readonly {
    dimensionId: string;
    label: string;
    exactValue: string | number;
    valueType: "identifier" | "number" | "text";
  }[];
};

type RelationshipTestEntity = {
  id: string;
  source: "windchill" | "sap" | "codebeamer" | "configit";
  kind: string;
  nativeId: string;
  fields: readonly RelationshipTestField[];
};

function windchillSapRelationshipSnapshot(
  entries: readonly RelationshipTestEntity[],
): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = snapshot();
  const canonicalSnapshot = base.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");

  const evidence = entries.flatMap((entry) => entry.fields.map((field, index) => {
    const evidenceId = `relationship-evidence:${entry.id}:${index}`;
    const provenance: EngineeringProvenance = {
      source: entry.source,
      provider: `${entry.source}-relationship-fixture`,
      nativeId: entry.nativeId,
      artifactReference: entry.id,
      observedAt: capturedAt,
      authority: "source-authoritative",
    };
    return {
      id: evidenceId,
      kind: "source-field" as const,
      summary: `${entry.id} ${field.name}`,
      source: entry.source,
      fieldId: `metadata.${entry.source}.${field.recordKind ?? entry.kind}.${field.name}`,
      sourceFieldName: field.name,
      provenance,
      temporal: { assembledAt, capturedAt, freshness: "current" as const },
    };
  }));
  const entities: IntelligenceEntity[] = entries.map((entry) => {
    const provenance: EngineeringProvenance = {
      source: entry.source,
      provider: `${entry.source}-relationship-fixture`,
      nativeId: entry.nativeId,
      artifactReference: entry.id,
      observedAt: capturedAt,
      authority: "source-authoritative",
    };
    const sourceFieldMetadata: Record<string, IntelligenceSourceFieldMetadata[]> = {};
    const properties: IntelligenceEntity["properties"] = {};
    entry.fields.forEach((field, index) => {
      const evidenceId = `relationship-evidence:${entry.id}:${index}`;
      const candidate: IntelligenceSourceFieldMetadata = {
        sourceValue: field.value,
        sourceFieldName: field.name,
        ...(field.recordKind ? { nativeRecordKind: field.recordKind } : {}),
        candidateId: `${entry.id}:${field.name}:${index}`,
        sourceProvenance: provenance,
        sourceAuthority: "source-authoritative",
        observedAt: capturedAt,
        freshness: "current",
        citationIds: [`cite:evidence:${encodeURIComponent(evidenceId)}`],
        ...(field.dimensions
          ? {
              sourceScope: {
                revision: "source-r1",
                dimensions: field.dimensions,
              },
            }
          : {}),
      };
      sourceFieldMetadata[field.name] ??= [];
      sourceFieldMetadata[field.name].push(candidate);
      if (["number", "partNumber", "materialNumber", "preferredProductId", "recordKind"].includes(field.name) &&
          typeof field.value === "string") {
        properties[field.name] = { type: "text", text: field.value };
      }
      if (field.name === "title" && typeof field.value === "string") {
        properties.title = { type: "text", text: field.value };
      }
      if (["windchillResourceUri", "oslcTraceLinkTargetUris", "externalReferences"].includes(field.name)) {
        if (typeof field.value === "string") {
          properties[field.name] = { type: "text", text: field.value };
        } else if (Array.isArray(field.value)) {
          properties[field.name] = { type: "list", items: field.value.map(String) };
        }
      }
    });
    return {
      id: entry.id,
      kind: entry.kind,
      displayName: entry.id,
      identityQuality: "native",
      assertion: "fact",
      properties,
      sourceFieldMetadata,
      provenance,
      temporal: { assembledAt, capturedAt, freshness: "current" },
    };
  });
  const sources = entities.map((entity) => ({
    entityId: entity.id,
    source: entity.provenance.source!,
    status: "available" as const,
    provenance: entity.provenance,
  }));
  const priorExecution = base.executions["codebeamer:gather-intelligence"];
  const executions = Object.fromEntries([...new Set(entries.map((entry) => entry.source))].map((source) => [
    `${source}:gather-intelligence`,
    {
      ...priorExecution,
      identity: { ...priorExecution.identity, source },
    },
  ]));

  return {
    ...base,
    selections: entries.map((entry) => ({
      source: entry.source,
      nativeId: entry.nativeId,
      displayName: entry.id,
    })),
    executions,
    acceptedEvidenceIds: evidence.map((item) => item.id),
    completeness: {
      ...base.completeness,
      requestedSources: [...new Set(entries.map((entry) => entry.source))],
      successfulSources: [...new Set(entries.map((entry) => entry.source))],
      partialSources: [],
    },
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonicalSnapshot.value,
        knowledgeGraph: undefined,
        entities,
        evidence,
        sources,
        summary: {
          ...canonicalSnapshot.value.summary,
          entityCount: entities.length,
          relationshipCount: 0,
          evidenceCount: evidence.length,
          availableSourceCount: sources.length,
          partialSourceCount: 0,
          status: "complete",
        },
      },
    },
  };
}

function approvedPairSnapshot(options: {
  includeBlockedStockFact?: boolean;
} = {}): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = crossSystemSnapshot();
  if (!base.canonical) throw new Error("Fixture requires a canonical snapshot.");

  const pairCanonical = buildApprovedPairFixture({
    investigationId: String(investigationId),
  }).canonical;
  const material = pairCanonical.entities.find((entity) =>
    entity.id === APPROVED_SAP_MATERIAL_ID);
  const blockedStock = pairCanonical.entities.find((entity) =>
    entity.id === "sap:stock-metric:blocked-stock");
  if (!material || !blockedStock) {
    throw new Error("Fixture requires the approved SAP Material and blocked-stock child.");
  }

  const blockedStockProperties = { ...blockedStock.properties };
  delete blockedStockProperties.value;
  const blockedStockWithFact: IntelligenceEntity = {
    ...blockedStock,
    properties: blockedStockProperties,
    sourceFieldMetadata: options.includeBlockedStockFact === false
      ? {}
      : {
          stock: [{
            sourceValue: 0,
            sourceFieldName: "value",
            nativeRecordKind: "stock-metric",
            candidateId: "sap-mat7893-blocked-stock-candidate",
            sourceProvenance: blockedStock.provenance,
            sourceAuthority: "source-authoritative",
            observedAt: blockedStock.provenance.observedAt,
            freshness: "current",
            citationIds: ["sap-mat7893-blocked-stock-evidence"],
            sourceScope: {
              dimensions: [
                { dimensionId: "plant", label: "Plant", exactValue: "1001", valueType: "identifier" },
                { dimensionId: "unit", label: "Unit", exactValue: "EA", valueType: "text", unit: "EA" },
              ],
            },
          }],
        },
  };
  const duplicateIdentityMaterial: IntelligenceEntity = {
    ...material,
    id: "sap:material:mat7893-decoy",
    provenance: {
      ...material.provenance,
      nativeId: `${APPROVED_SAP_NATIVE_ID}-DECOY`,
      artifactReference: "sap:material:mat7893-decoy",
    },
  };
  const canonical: EngineeringIntelligenceInvestigationV1 = {
    ...pairCanonical,
    knowledgeGraph: undefined,
    entities: [
      ...pairCanonical.entities
        .filter((entity) => entity.id !== blockedStock.id),
      blockedStockWithFact,
      duplicateIdentityMaterial,
    ],
    summary: {
      ...pairCanonical.summary,
      entityCount: pairCanonical.entities.length + 1,
    },
  };

  return {
    ...base,
    acceptedEvidenceIds: [
      ...new Set([
        ...base.acceptedEvidenceIds,
        "approved-wc-sap-assumption",
        "sap-mat7893-blocked-stock-evidence",
      ]),
    ],
    canonical: {
      ...base.canonical,
      value: canonical,
    },
  };
}

function approvedPairSnapshotWithInvalidRelationshipEvidence(
  failure: "dangling" | "unaccepted" | "wrong-kind" | "missing-edge-evidence",
): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const input = approvedPairSnapshot();
  const canonicalSnapshot = input.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");

  const canonical = canonicalSnapshot.value;
  const evidenceId = "approved-wc-sap-assumption";
  const sourceEntityId = canonical.relationships.find((relationship) =>
    relationship.id === "approved-wc-sap-same-product")?.sourceEntityId;
  if (!sourceEntityId) throw new Error("Fixture requires an approved Windchill source.");
  return {
    ...input,
    acceptedEvidenceIds: failure === "unaccepted"
      ? input.acceptedEvidenceIds.filter((id) => id !== evidenceId)
      : input.acceptedEvidenceIds,
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonical,
        subject: {
          ...canonical.subject,
          candidateIds: [sourceEntityId],
          confidence: "unverified",
        },
        entities: canonical.entities.map((entity) =>
          entity.id === sourceEntityId
            ? { ...entity, properties: {} }
            : entity),
        evidence: failure === "dangling"
          ? canonical.evidence.filter((evidence) => evidence.id !== evidenceId)
          : failure === "wrong-kind"
            ? canonical.evidence.map((evidence) => evidence.id === evidenceId
              ? { ...evidence, kind: "source-field" }
              : evidence)
            : canonical.evidence,
        relationships: canonical.relationships.map((relationship) =>
          relationship.id === "approved-wc-sap-same-product" &&
            failure === "missing-edge-evidence"
            ? { ...relationship, evidenceIds: [] }
            : relationship),
      },
    },
  };
}

async function retrieveApprovedPairFacts(
  input: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1>,
  requestedFieldId: string,
) {
  const sourceId = input.canonical?.value.relationships.find((relationship) =>
    relationship.id === "approved-wc-sap-same-product")?.sourceEntityId;
  if (!sourceId) throw new Error("Fixture requires an approved Windchill source.");
  return resolveThenRetrieveFacts(
    input,
    {
      requested: true,
      linkedEntityIds: [],
      sourceApplications: [],
      fieldIds: [],
      exactIdentifiers: [],
      reasonCode: "relationship-stock",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceEntityId: sourceId,
        sourceEntityType: "part",
        sourceApplication: "windchill",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: [requestedFieldId],
      },
    },
    undefined,
    { decisionId: "approved-pair-decision", requestId: "request-42", traceId: "trace-42" },
  );
}

async function resolveThenRetrieveFacts(
  input: InvestigationSnapshot,
  plan: FactEvidencePlan,
  binding: FactSnapshotBinding,
  authorization: FactAuthorization,
) {
  const traversal = plan.relationshipTraversal;
  if (!traversal) throw new Error("Fixture requires a relationship traversal plan.");
  const service = createFactualEvidenceService(async () => input);
  const relationshipResponse = await service.resolveRelationship(
    String(investigationId),
    traversal,
    binding,
    authorization,
  );
  if (relationshipResponse.result.status !== "resolved") {
    return { relationship: relationshipResponse.result };
  }
  const response = await service.retrieveFacts(
    String(investigationId),
    {
      ...plan,
      relationshipTraversal: {
        ...traversal,
        resolvedTargetEntityIds: relationshipResponse.result.targets.map((target) =>
          target.canonicalId),
      },
    },
    binding,
    authorization,
  );
  return { relationship: relationshipResponse.result, response };
}

function windchillSapRelationshipIntegrationSnapshotFixture(options: {
  sourceStorageKind?: "part-occurrence" | "source-representation";
  sourceAuthority?: "source-authoritative" | "backend-derived";
  sourcePartNumber?: string;
  sourceMaterialReference?: string;
  stockSourceValue?: number;
  targetMaterialNumbers?: readonly string[];
  includeStockRelationship?: boolean;
  acceptedRelationshipTargetId?: string;
  acceptedRelationshipStatus?: "confirmed" | "source-explicit";
  acceptedRelationshipMechanism?: "windchill-esi-material-publication" | "governed-enterprise-identity" | "domain-owner-approved-pilot";
} = {}): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const result = crossSystemSnapshot();
  const canonicalSnapshot = result.canonical;
  if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");

  const canonical = canonicalSnapshot.value;
  const source = canonical.entities.find((entity) => entity.id === "windchill-part-17");
  const originalTarget = canonical.entities.find((entity) => entity.id === "sap-material-42");
  if (!source || !originalTarget) throw new Error("Fixture requires Windchill and SAP entities.");

  source.kind = options.sourceStorageKind ?? "part-occurrence";
  source.provenance = {
    ...source.provenance,
    authority: options.sourceAuthority ?? source.provenance.authority,
  };
  source.properties = {
    ...(options.sourcePartNumber
      ? { partNumber: { type: "text", text: options.sourcePartNumber } }
      : {}),
    ...(options.sourceMaterialReference
      ? { esiMaterialNumber: { type: "text", text: options.sourceMaterialReference } }
      : {}),
  };

  const originalStockCandidate = originalTarget.sourceFieldMetadata?.stock?.[0];
  if (!originalStockCandidate) throw new Error("Fixture requires a SAP stock candidate.");
  originalTarget.kind = "source-representation";
  originalTarget.properties = {
    materialNumber: {
      type: "text",
      text: options.targetMaterialNumbers?.[0] ?? "SAP-MATERIAL-42",
    },
  };
  originalTarget.sourceFieldMetadata = {};

  const targets = (options.targetMaterialNumbers ?? ["SAP-MATERIAL-42"]).map(
    (materialNumber, index) => {
      if (index === 0) return originalTarget;
      const targetId = `sap-material-${index + 42}`;
      const provenance = {
        ...originalTarget.provenance,
        nativeId: `SAP-${index + 42}`,
        artifactReference: targetId,
      };
      return {
        ...originalTarget,
        id: targetId,
        properties: { materialNumber: { type: "text", text: materialNumber } },
        provenance,
        sourceFieldMetadata: {},
      };
    },
  );
  const stockMetricEntities = targets.map((target, index) => {
    const stockMetricId = `sap-stock-metric-${index + 42}`;
    const provenance = {
      ...target.provenance,
      nativeId: `SAP-STOCK-${index + 42}`,
      artifactReference: stockMetricId,
    };
    const stockEvidenceId = `evidence-sap-stock-${index + 42}`;
    const stockCandidate = {
      ...originalStockCandidate,
      sourceValue: (options.stockSourceValue ?? 12.5) + index,
      sourceFieldName: "value",
      nativeRecordKind: "stock-metric",
      candidateId: `sap-stock-candidate-${index + 42}`,
      sourceProvenance: provenance,
        capturedAt,
        extractedAt: assembledAt,
      citationIds: [stockEvidenceId],
      sourceScope: {
        ...originalStockCandidate.sourceScope,
        dimensions: [
          { dimensionId: "plant", label: "Plant", exactValue: "1000", valueType: "identifier" },
          { dimensionId: "unit", label: "Unit", exactValue: "EA", valueType: "text", unit: "EA" },
          { dimensionId: "currency", label: "Currency", exactValue: "USD", valueType: "text" },
        ],
      },
    };
    const currencyCandidate = {
      ...stockCandidate,
      sourceValue: "USD",
      sourceFieldName: "currency",
      candidateId: `sap-currency-candidate-${index + 42}`,
    };
    return {
      entity: {
        ...target,
        id: stockMetricId,
        kind: "stock-metric",
        displayName: "Unrestricted stock",
        properties: {},
        provenance,
        sourceFieldMetadata: {
          stock: [stockCandidate],
          currency: [currencyCandidate],
        },
      },
      relationship: {
        id: `sap-material-stock-${index + 42}`,
        kind: "has-stock-record",
        family: "structure",
        sourceEntityId: target.id,
        targetEntityId: stockMetricId,
        assertion: "fact" as const,
        evidenceIds: [stockEvidenceId],
        properties: {},
        provenance: target.provenance,
        temporal: target.temporal,
      },
      evidence: {
        id: stockEvidenceId,
        kind: "source-field",
        summary: "Synthetic SAP stock evidence",
        source: "sap",
        fieldId: "sap.stock.unrestricted",
        sourceFieldName: "value",
        provenance: { ...provenance },
        temporal: target.temporal,
      },
    };
  });
  const entities = canonical.entities
    .filter((entity) => !entity.id.startsWith("sap-material-"))
    .concat(targets, stockMetricEntities.map((item) => item.entity));
  const relationships = [
    ...canonical.relationships,
    ...(options.includeStockRelationship === false
      ? []
      : stockMetricEntities.map((item) => item.relationship)),
  ];
  const evidence = stockMetricEntities.map((item) => item.evidence);
  const universalRelationshipEvidence = options.acceptedRelationshipTargetId
    ? [{
        id: "accepted-windchill-sap-link-42",
        ruleId: "WC_PART_TO_SAP_MATERIAL" as const,
        status: options.acceptedRelationshipStatus ?? "confirmed" as const,
        mechanism: options.acceptedRelationshipMechanism ?? "windchill-esi-material-publication",
        approvalBasis: "domain-owner-confirmed" as const,
        reason: "Accepted synthetic Part-to-Material evidence.",
        source: {
          entityId: source.id,
          application: "windchill",
          attributePath: "properties.esiMaterialNumber",
          value: options.sourceMaterialReference ?? "accepted-link",
          provider: source.provenance.provider,
          observedAt: source.provenance.observedAt,
        },
        target: {
          entityId: options.acceptedRelationshipTargetId,
          application: "sap",
          attributePath: "properties.materialNumber",
          value: "accepted-link",
          provider: originalTarget.provenance.provider,
          observedAt: originalTarget.provenance.observedAt,
        },
        technicalContext: {
          integrationName: "Windchill ESI to SAP",
          protocol: "Windchill ESI / ERP Connector",
          direction: "windchill-to-sap",
          sourceObjectType: "WTPart",
          targetObjectType: "Material Master",
          documentation: [],
        },
        evaluatedAt: capturedAt,
      }]
    : [];

  return {
    ...result,
    acceptedEvidenceIds: [
      ...result.acceptedEvidenceIds,
      ...stockMetricEntities.map((item) => item.evidence.id),
      ...(options.acceptedRelationshipTargetId
        ? ["accepted-windchill-sap-link-42"]
        : []),
    ],
    canonical: {
      ...canonicalSnapshot,
      value: {
        ...canonical,
        entities,
        relationships,
        evidence: [...canonical.evidence, ...evidence],
        universalRelationshipEvidence,
      },
    },
  };
}

function rawSourcePropertySnapshot(): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const base = snapshot();
  if (!base.canonical) throw new Error("Fixture requires a canonical snapshot.");

  const sourceEntity = (
    id: string,
    source: NonNullable<EngineeringProvenance["source"]>,
    kind: string,
    nativeId: string,
    properties: IntelligenceEntity["properties"],
  ): IntelligenceEntity => ({
    id,
    kind,
    displayName: `Synthetic ${kind}`,
    identityQuality: "native",
    assertion: "fact",
    properties,
    provenance: {
      source,
      provider: `${source}-raw-property-fixture`,
      nativeId,
      nativeRevision: "R7",
      artifactReference: id,
      observedAt: capturedAt,
      authority: "source-authoritative",
    },
    temporal: { assembledAt, capturedAt, freshness: "current" },
  });

  const entities = [
    sourceEntity("windchill-weight", "windchill", "physical-attribute", "WT-PART-17", {
      attributeKey: { type: "text", text: "weight" },
      value: { type: "text", text: "2.50 KG" },
    }),
    sourceEntity("configit-rule", "configit", "configuration-rule", "RULE-17", {
      expression: { type: "text", text: "if STYPE.LCSTYPE then not ORIENTATION.[05]" },
    }),
    sourceEntity("codebeamer-parent", "codebeamer", "requirement", "1187", {
      title: { type: "text", text: "Steering requirement" },
    }),
    sourceEntity("codebeamer-detail", "codebeamer", "requirement-detail", "1187", {
      ownerRequirementId: { type: "text", text: "codebeamer-parent" },
      fieldKey: { type: "text", text: "description" },
      value: { type: "text", text: "Steering system shall support the specified load." },
    }),
    sourceEntity("sap-stock", "sap", "inventory-balance", "MAT-42", {
      availableQuantity: { type: "number", number: 5000 },
      unit: { type: "text", text: "EA" },
    }),
  ];
  entities[3].provenance.nativeId = undefined;

  const sources = [...new Set(entities
    .map((entity) => entity.provenance.source)
    .filter((source): source is NonNullable<EngineeringProvenance["source"]> =>
      Boolean(source)))];
  const priorExecution = base.executions["codebeamer:gather-intelligence"];
  const executions = Object.fromEntries(sources.map((source) => [
    `${source}:gather-intelligence`,
    {
      ...priorExecution,
      identity: {
        ...priorExecution.identity,
        source,
        executionId: asExecutionId(`exec-${source}-gather`),
        correlationId: asCorrelationId(`corr-${source}-gather`),
      },
    },
  ]));

  return {
    ...base,
    executions,
    acceptedEvidenceIds: ["exec-windchill-gather", "exec-configit-gather"],
    completeness: {
      ...base.completeness,
      requestedSources: sources,
      successfulSources: sources,
      partialSources: [],
    },
    canonical: {
      ...base.canonical,
      value: {
        ...base.canonical.value,
        entities,
        evidence: [],
        sources: entities.map((entity) => ({
          entityId: entity.id,
          source: entity.provenance.source!,
          status: "available",
          provenance: entity.provenance,
        })),
        summary: {
          ...base.canonical.value.summary,
          entityCount: entities.length,
          evidenceCount: 0,
          availableSourceCount: sources.length,
        },
      },
    },
  };
}

describe("structured snapshot projection", () => {
  it("preserves exact fact values, lineage, dimensions, and accepted revision", () => {
    const input = snapshot();
    const result = projectStructuredFacts(input);

    expect(result.snapshotRevision).toBe(7);
    expect(result).toEqual(projectStructuredFacts(input));
    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      investigationRevision: 7,
      exactSourceValue: " Exact source title ",
      normalizedValue: "Exact source title",
      displayLabel: "Title",
      fieldId: "requirement.title",
      sourceFieldName: "requirement.name",
      effectiveAt: "2026-11-18T00:00:00Z",
      validFrom: "2026-11-18T00:00:00Z",
      validTo: "2026-12-18T00:00:00Z",
      dimensions: [{
        dimensionId: "source-revision",
        exactValue: "R7",
      }],
      citationIds: expect.arrayContaining([
        "evidence-42",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
      completeness: "partial",
      freshness: "current",
    });
    expect(result.facts[0].transformationTrace).toEqual([{
      ruleId: "trim-display",
      ruleVersion: "1",
      operation: "display-normalization",
      reversible: true,
    }]);
  });

  it("keeps Product 360 participation tied to source entities and operation evidence", () => {
    const input = snapshot();
    const candidates = projectApplicationParticipation(input);

    expect(candidates).toEqual(projectApplicationParticipation(input));
    expect(candidates).toHaveLength(1);
    expect(candidates[0]).toMatchObject({
      sourceApplication: "codebeamer",
      canonicalEntityIds: ["codebeamer-req-42"],
      sourceOperation: "gather-intelligence",
      sourceOperationStatus: "partial",
      completeness: "partial",
      evidenceIds: expect.arrayContaining([
        "evidence-42",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationIds: expect.arrayContaining([
        "evidence-42",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
    });
    expect(candidates[0]).not.toHaveProperty("authorizationDecisionId");
    expect(candidates[0]).not.toHaveProperty("relationships");
    expect(projectApplicationParticipation({ ...input, selections: [] })).toEqual(candidates);
  });

  it("preserves explicit Windchill quantity units and dimensions", () => {
    const result = projectStructuredFacts(windchillSnapshot());

    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      exactSourceValue: { Value: 5.2, Unit: "kg" },
      unit: "kg",
      dimensions: [{
        dimensionId: "plant",
        exactValue: "plant-7",
      }],
      citationIds: expect.arrayContaining([
        "evidence-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
    });
  });

  it("projects registered Configit facts with their source dimensions", () => {
    const result = projectStructuredFacts(configitSnapshot());

    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      sourceApplication: "configit",
      exactSourceValue: "Product model description",
      fieldId: "configit.product-model.description",
      evidenceIds: expect.arrayContaining([
        "evidence-configit-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      dimensions: [{
        dimensionId: "product-line",
        exactValue: "industrial",
      }],
      citationIds: expect.arrayContaining([
        "evidence-configit-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
    });
  });

  it("does not attribute source-field candidates without field-specific provenance", () => {
    const input = snapshot();
    const canonicalSnapshot = input.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const [entity] = canonicalSnapshot.value.entities;
    const field = entity.sourceFieldMetadata?.title?.[0];
    if (!field) throw new Error("Fixture requires source-field metadata.");
    const metadata = {
      ...field,
      sourceProvenance: undefined,
      sourceAuthority: undefined,
    };
    const unlineagedCustomField = {
      ...field,
      sourceFieldName: "tracker.customFields.unlineaged",
      candidateId: "unlineaged-custom-field",
      sourceProvenance: undefined,
      sourceAuthority: undefined,
    };
    const unauthoritativeCustomField = {
      ...field,
      sourceFieldName: "tracker.customFields.unauthoritative",
      candidateId: "unauthoritative-custom-field",
      sourceAuthority: undefined,
    };
    const changedEntity: IntelligenceEntity = {
      ...entity,
      sourceFieldMetadata: {
        title: [metadata],
        custom: [unlineagedCustomField],
        unauthoritative: [unauthoritativeCustomField],
      },
    };
    const changedSnapshot = {
      ...input,
      canonical: {
        ...canonicalSnapshot,
        value: { ...canonicalSnapshot.value, entities: [changedEntity] },
      },
    };

    const result = projectStructuredFacts(changedSnapshot);

    expect(result.facts).toEqual([]);
    expect(result.diagnostics).toContainEqual(
      expect.objectContaining({ code: "missing-provenance" }),
    );
    expect(result.omissions).toContainEqual(
      expect.objectContaining({ reasonCode: "missing-provenance" }),
    );
    expect(result.diagnostics).toContainEqual(
      expect.objectContaining({
        code: "missing-provenance",
        sourceFieldName: "tracker.customFields.unlineaged",
      }),
    );
    expect(result.omissions).toContainEqual(
      expect.objectContaining({
        reasonCode: "missing-provenance",
        sourceFieldName: "tracker.customFields.unlineaged",
      }),
    );
    expect(result.diagnostics).toContainEqual(
      expect.objectContaining({
        code: "missing-source-authority",
        sourceFieldName: "tracker.customFields.unauthoritative",
      }),
    );
    expect(result.omissions).toContainEqual(
      expect.objectContaining({
        reasonCode: "missing-source-authority",
        sourceFieldName: "tracker.customFields.unauthoritative",
      }),
    );
  });

  it("retains operation status and cites source fields from the accepted canonical snapshot", () => {
    const input = snapshot({
      operationStatus: "empty",
      acceptedEvidenceIds: [],
    });
    const candidate = projectApplicationParticipation(input)[0];
    const fact = projectStructuredFacts(input).facts[0];

    expect(candidate.sourceOperationStatus).toBe("empty");
    expect(candidate.evidenceIds).toEqual([
      expect.stringMatching(/^source-evidence:/),
    ]);
    expect(candidate.citationIds).toEqual([
      expect.stringMatching(/^source-evidence:/),
    ]);
    expect(candidate.citationEligible).toBe(true);
    expect(fact.exactSourceValue).toBe(" Exact source title ");
    expect(fact.citationIds).toEqual([
      expect.stringMatching(/^source-evidence:/),
    ]);
    expect(fact.citationEligible).toBe(true);
  });

  it("does not project facts from an unaccepted snapshot revision", () => {
    const input = snapshot({ revision: 8, canonicalRevision: 7 });

    expect(projectStructuredFacts(input).facts).toEqual([]);
    expect(projectApplicationParticipation(input)).toEqual([]);
    expect(projectStructuredFacts(input).diagnostics).toContainEqual(
      expect.objectContaining({ code: "snapshot-not-accepted" }),
    );
  });

  it("projects an unregistered source field and does not duplicate registered facts", () => {
    const input = snapshot();
    const canonicalSnapshot = input.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const [entity] = canonicalSnapshot.value.entities;
    const sourceField = entity.sourceFieldMetadata?.title?.[0];
    if (!sourceField) throw new Error("Fixture requires source-field metadata.");
    const changedEntity: IntelligenceEntity = {
      ...entity,
      sourceFieldMetadata: {
        ...entity.sourceFieldMetadata,
        customWeight: [{
          ...sourceField,
          sourceValue: 17.4,
          sourceFieldName: "tracker.customFields.vehicleWeight",
          candidateId: "custom-weight-42",
          freshness: "stale",
          completeness: "complete",
          sourceScope: {
            revision: "R7",
            effectiveAt: "2026-11-18T00:00:00Z",
            validFrom: "2026-11-18T00:00:00Z",
            validTo: "2026-12-18T00:00:00Z",
            dimensions: [{
              dimensionId: "measurement-system",
              label: "Measurement system",
              exactValue: "metric",
              valueType: "text",
            }],
          },
        }],
      },
    };
    const changedSnapshot = {
      ...input,
      canonical: {
        ...canonicalSnapshot,
        value: { ...canonicalSnapshot.value, entities: [changedEntity] },
      },
    };

    const result = projectStructuredFacts(changedSnapshot);

    expect(result.facts).toHaveLength(2);
    expect(result.facts.filter((fact) => fact.fieldId === "requirement.title")).toHaveLength(1);
    expect(result.facts).toContainEqual(expect.objectContaining({
      sourceApplication: "codebeamer",
      exactSourceValue: 17.4,
      sourceValueType: "scalar",
      valueType: "scalar",
      fieldId: "metadata.codebeamer.requirement.tracker.customFields.vehicleWeight",
      sourceFieldName: "tracker.customFields.vehicleWeight",
      displayLabel: "tracker.customFields.vehicleWeight",
      dimensions: [{
        dimensionId: "measurement-system",
        label: "Measurement system",
        exactValue: "metric",
        valueType: "text",
      }],
      citationIds: expect.arrayContaining([
        "evidence-42",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
      sourceAuthority: "source-authoritative",
      freshness: "stale",
      completeness: "complete",
    }));
    expect(result.facts.find((fact) =>
      fact.fieldId === "metadata.codebeamer.requirement.tracker.customFields.vehicleWeight",
    )?.provenance).toMatchObject({
      entity: {
        source: "codebeamer",
        nativeId: "REQ-42",
      },
      sourceFieldName: "tracker.customFields.vehicleWeight",
      candidateId: "custom-weight-42",
      sourceScope: {
        revision: "R7",
        effectiveAt: "2026-11-18T00:00:00Z",
        validFrom: "2026-11-18T00:00:00Z",
        validTo: "2026-12-18T00:00:00Z",
      },
    });
  });

  it("keeps unregistered SAP fields on the metadata-backed fallback path", () => {
    const result = projectStructuredFacts(sapSnapshot());

    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      sourceApplication: "sap",
      sourceEntityId: "sap-material-42",
      sourceNativeId: "000000000000000042",
      nativeRecordKind: "material-master",
      exactSourceValue: 0,
      sourceValueType: "scalar",
      valueType: "scalar",
      fieldId: "metadata.sap.material-master.custom.stockAvailable",
      sourceFieldName: "custom.stockAvailable",
      displayLabel: "custom.stockAvailable",
      dimensions: [{
        dimensionId: "plant",
        exactValue: "1000",
      }, {
        dimensionId: "unit",
        exactValue: "EA",
        unit: "EA",
      }],
      citationIds: expect.arrayContaining([
        "evidence-sap-42",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationEligible: true,
    });
  });

  it("projects registered SAP stock values through the SAP adapter", () => {
    const result = projectStructuredFacts(sapSnapshot({
      kind: "stock-metric",
      displayName: "Unrestricted stock",
      sourceFieldName: "value",
      nativeRecordKind: "stock-metric",
    }));

    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      sourceApplication: "sap",
      fieldId: "sap.stock.unrestricted",
      displayLabel: "Unrestricted stock",
      exactSourceValue: 0,
      sourceFieldName: "value",
      citationEligible: true,
    });
  });

  it("keeps field-level citations when operation-level evidence IDs do not match", () => {
    const input = sapSnapshot();
    const result = projectStructuredFacts({
      ...input,
      acceptedEvidenceIds: [],
    });

    expect(result.facts).toHaveLength(1);
    expect(result.facts[0]).toMatchObject({
      exactSourceValue: 0,
      citationIds: [expect.stringMatching(/^source-evidence:/)],
      citationEligible: true,
    });
  });

  it("does not cite accepted evidence that names a different source field", () => {
    const input = sapSnapshot();
    const canonicalSnapshot = input.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const changedSnapshot = {
      ...input,
      canonical: {
        ...canonicalSnapshot,
        value: {
          ...canonicalSnapshot.value,
          evidence: canonicalSnapshot.value.evidence.map((evidence) => ({
            ...evidence,
            sourceFieldName: "custom.differentField",
          })),
        },
      },
    };

    const fact = projectStructuredFacts(changedSnapshot).facts[0];

    expect(fact.citationIds).toEqual([expect.stringMatching(/^source-evidence:/)]);
    expect(fact.citationEligible).toBe(true);
  });

  it("serves exact facts only from the accepted, request-bound snapshot provenance", async () => {
    const enriched = ensureInvestigationKnowledgeGraph(configitSnapshot());
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => configitSnapshot());
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["configit"],
        fieldIds: ["configit.product-model.description"],
        exactIdentifiers: [],
        reasonCode: "exact-fact",
      },
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).toHaveLength(1);
    expect(response.evidence.facts[0]).toMatchObject({
      exactSourceValue: "Product model description",
      sourceNativeId: "PM-17",
      evidenceIds: expect.arrayContaining([
        "evidence-configit-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      authorizationDecisionId: "decision-42",
      provenance: {
        source: "configit",
        nativeId: "PM-17",
      },
    });
    expect(response.evidence).toMatchObject({
      investigationId: String(investigationId),
      sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
      ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      authoritativeEntityIds: ["configit-product-model-17"],
      requestId: "request-42",
      traceId: "trace-42",
    });
  });

  it("resolves a unique accepted same-subject SAP representative before identity matching", async () => {
    const base = windchillSapRelationshipIntegrationSnapshotFixture();
    const published = base.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");
    const source = published.value.entities.find((entity) =>
      entity.id === "windchill-part-17");
    const target = published.value.entities.find((entity) =>
      entity.id === "sap-material-42");
    if (!source || !target) throw new Error("Fixture requires Windchill and SAP representatives.");
    const input = {
      ...base,
      canonical: {
        ...published,
        value: {
          ...published.value,
          subject: {
            ...published.value.subject,
            candidateIds: [source.id, target.id],
            confidence: "verified",
          },
        },
      },
    };
    const enriched = ensureInvestigationKnowledgeGraph(input);
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => enriched);
    const relationshipTraversal = {
      ruleId: "WC_SAP_PART_MATERIAL",
      sourceEntityId: source.id,
      sourceEntityType: "part" as const,
      sourceApplication: "windchill" as const,
      targetApplication: "sap" as const,
      targetEntityType: "material" as const,
      requestedFieldIds: ["sap.stock.unrestricted"],
    };
    const relationshipResolution = await service.resolveRelationship(
      String(investigationId),
      relationshipTraversal,
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [source.id],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: [source.provenance.nativeId ?? ""],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ...relationshipTraversal,
          resolvedTargetEntityIds:
            relationshipResolution.result.targets.map((resolvedTarget) =>
              resolvedTarget.canonicalId),
        },
      },
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId))
      .toEqual(["sap-stock-metric-42"]);
    expect(relationshipResolution.result).toMatchObject({
      status: "resolved",
      targets: [{ canonicalId: target.id }],
      recordResolution: {
        method: "shared-subject-representative",
        selectedTargetIds: [target.id],
      },
    });
  });

  it("does not identity-break a multi-Material same-subject representative ambiguity", async () => {
    const base = windchillSapRelationshipIntegrationSnapshotFixture({
      sourcePartNumber: "MATCH-ONE-MATERIAL",
      targetMaterialNumbers: ["MATCH-ONE-MATERIAL", "SECOND-MATERIAL"],
    });
    const published = base.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");
    const source = published.value.entities.find((entity) =>
      entity.id === "windchill-part-17");
    const targets = published.value.entities.filter((entity) =>
      entity.id.startsWith("sap-material-"));
    if (!source || targets.length !== 2) {
      throw new Error("Fixture requires one Windchill Part and two SAP Materials.");
    }
    const input = {
      ...base,
      canonical: {
        ...published,
        value: {
          ...published.value,
          subject: {
            ...published.value.subject,
            candidateIds: [source.id, ...targets.map((target) => target.id)],
            confidence: "verified",
          },
        },
      },
    };
    const enriched = ensureInvestigationKnowledgeGraph(input);
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => enriched);
    const relationshipTraversal = {
      ruleId: "WC_SAP_PART_MATERIAL",
      sourceEntityId: source.id,
      sourceEntityType: "part" as const,
      sourceApplication: "windchill" as const,
      targetApplication: "sap" as const,
      targetEntityType: "material" as const,
      requestedFieldIds: ["sap.stock.unrestricted"],
    };
    const relationshipResolution = await service.resolveRelationship(
      String(investigationId),
      relationshipTraversal,
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(relationshipResolution.result).toMatchObject({
      status: "ambiguous",
      recordResolution: {
        method: "shared-subject-representative",
        selectedTargetIds: [],
      },
    });
  });

  it("integration fixture resolves linked stock from a canonical Part-to-Material snapshot", async () => {
    const input = ensureInvestigationKnowledgeGraph(windchillSapRelationshipIntegrationSnapshotFixture({
      sourceStorageKind: "source-representation",
      sourceMaterialReference: "SAP-MATERIAL-42",
      targetMaterialNumbers: ["SAP-MATERIAL-42", "UNRELATED-MATERIAL"],
    }));
    const canonical = input.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: ["windchill-part-17"],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: ["WT-PART-17"],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("A resolved Material should permit fact retrieval.");

    expect(response.evidence.facts).toHaveLength(1);
    expect(response.evidence.facts[0]).toMatchObject({
      sourceApplication: "sap",
      sourceEntityId: "sap-stock-metric-42",
      fieldId: "sap.stock.unrestricted",
      exactSourceValue: 12.5,
      dimensions: expect.arrayContaining([
        expect.objectContaining({ dimensionId: "plant", exactValue: "1000" }),
        expect.objectContaining({ dimensionId: "unit", exactValue: "EA", unit: "EA" }),
        expect.objectContaining({ dimensionId: "currency", exactValue: "USD" }),
      ]),
      observedAt: capturedAt,
      capturedAt,
      extractedAt: assembledAt,
      freshness: "current",
      evidenceIds: expect.arrayContaining([expect.stringMatching(/^source-evidence:/)]),
      citationIds: expect.arrayContaining([expect.stringMatching(/^source-evidence:/)]),
      authorizationDecisionId: "decision-42",
    });
    expect(relationship).toMatchObject({
      status: "resolved",
      relationship: {
        canonicalType: "REPRESENTS_SAME_PRODUCT",
        direction: "windchill-to-sap",
        catalogRuleId: "WC_SAP_PART_MATERIAL",
        catalogVersion: "windchill-sap-v2",
        basis: "approved-project-assumption",
      },
      targets: [{
        application: "sap",
        canonicalKind: "material",
        canonicalId: "sap-material-42",
        nativeId: "000000000000000042",
      }],
      recordResolution: {
        method: "exact-identity-field",
        selectedTargetIds: ["sap-material-42"],
        matchFields: [{
          sourceProperty: "esiMaterialNumber",
          targetProperty: "materialNumber",
        }],
        score: 1,
        ambiguityStatus: "not-ambiguous",
        policyVersion: "windchill-sap-v2",
      },
    });
    expect(response.evidence).toMatchObject({
      investigationId: String(investigationId),
      sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
      ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      authorizationDecisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    });
  });

  it("keeps an unrelated source representation unresolved", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceStorageKind: "source-representation",
      sourceMaterialReference: "SAP-MATERIAL-42",
    });
    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: ["windchill-part-17"],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: ["WT-PART-17"],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "document",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(relationship).toMatchObject({
      status: "not-found",
      targets: [],
      recordResolution: { selectedTargetIds: [] },
    });
    expect(response).toBeUndefined();
  });

  it("prefers accepted same-endpoint relationship evidence and preserves its evidence ID", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceMaterialReference: "NO-IDENTITY-MATCH",
      targetMaterialNumbers: ["MATERIAL-42", "MATERIAL-43"],
      acceptedRelationshipTargetId: "sap-material-43",
      acceptedRelationshipStatus: "source-explicit",
    });

    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: ["windchill-part-17"],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("Accepted relationship evidence should resolve a Material.");

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual(["sap-stock-metric-43"]);
    expect(relationship).toMatchObject({
      status: "resolved",
      targets: [expect.objectContaining({ canonicalId: "sap-material-43" })],
      recordResolution: {
        method: "accepted-relationship-evidence",
        selectedTargetIds: ["sap-material-43"],
        candidates: expect.arrayContaining([
          expect.objectContaining({
            targetEntityId: "sap-material-43",
            supportingEvidenceIds: expect.arrayContaining(["accepted-windchill-sap-link-42"]),
          }),
        ]),
      },
    });
    expect(input.canonical?.value.universalRelationshipEvidence?.[0].approvalBasis)
      .toBe("domain-owner-confirmed");
  });

  it("resolves a backend-derived source only through an accepted project-assumption edge", async () => {
    const base = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceStorageKind: "source-representation",
      sourceAuthority: "backend-derived",
      targetMaterialNumbers: ["MATERIAL-42", "MATERIAL-43"],
    });
    const canonical = base.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical)) {
      throw new Error("Fixture requires a canonical investigation.");
    }

    const source = canonical.entities.find((entity) =>
      entity.id === "windchill-part-17");
    const target = canonical.entities.find((entity) =>
      entity.id === "sap-material-42");
    if (!source || !target) {
      throw new Error("Fixture requires the Windchill source and selected Material.");
    }

    const evidenceId = "approved-project-assumption-42";
    const provenance: EngineeringProvenance = {
      provider: "user-approved-project-assumption",
      observedAt: assembledAt,
      authority: "backend-derived",
    };
    const temporal = { assembledAt, freshness: "not-applicable" as const };
    const relationship: EngineeringIntelligenceInvestigationV1["relationships"][number] = {
      id: "approved-windchill-sap-relationship-42",
      kind: "REPRESENTS_SAME_PRODUCT",
      family: "project-assumption",
      sourceEntityId: source.id,
      targetEntityId: target.id,
      assertion: "fact",
      evidenceIds: [evidenceId],
      properties: {
        relationshipBasis: {
          type: "text",
          text: "approved-project-assumption",
        },
      },
      provenance,
      temporal,
    };
    const assumption: EngineeringIntelligenceInvestigationV1["evidence"][number] = {
      id: evidenceId,
      kind: "approved-project-assumption",
      summary: "User-approved project fact: the Windchill Part represents the same product as the selected SAP Material.",
      source: "user-approved-project-assumption",
      provenance,
      temporal,
    };
    const input: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> = {
      ...base,
      acceptedEvidenceIds: [...base.acceptedEvidenceIds, evidenceId],
      canonical: {
        ...base.canonical!,
        value: {
          ...canonical,
          knowledgeGraph: undefined,
          relationships: [...canonical.relationships, relationship],
          evidence: [...canonical.evidence, assumption],
        },
      },
    };

    const { relationship: relationshipResolution, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: [source.id],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: source.id,
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("The accepted assumption edge should resolve a Material.");

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId))
      .toEqual(["sap-stock-metric-42"]);
    expect(relationshipResolution).toMatchObject({
      status: "resolved",
      source: {
        canonicalKind: "part",
        canonicalId: source.id,
      },
      relationship: {
        canonicalType: "REPRESENTS_SAME_PRODUCT",
        basis: "approved-project-assumption",
      },
      recordResolution: {
        method: "accepted-relationship-evidence",
        selectedTargetIds: [target.id],
        matchFields: [],
        policyVersion: "windchill-sap-v2",
      },
      targets: [expect.objectContaining({ canonicalId: target.id })],
    });
  });

  it("resolves a verified subject mapping when candidate IDs are Windchill and SAP native IDs", async () => {
    const base = snapshot();
    const published = base.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");

    const temporal = { assembledAt, capturedAt, freshness: "current" as const };
    const source: IntelligenceEntity = {
      id: "subject:steering",
      kind: "source-representation",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: { preferredProductId: { type: "text", text: "Steering" } },
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "OR:wt.part.WTPart:1717121",
        observedAt: capturedAt,
        authority: "source-authoritative",
      },
      temporal,
    };
    const target: IntelligenceEntity = {
      id: "sap:material:mat7893",
      kind: "source-representation",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: {
        materialNumber: { type: "text", text: "MAT7893" },
        preferredProductId: { type: "text", text: "MAT7893" },
      },
      provenance: {
        source: "sap",
        provider: "sap-fixture",
        nativeId: "MAT7893",
        observedAt: capturedAt,
        authority: "source-authoritative",
      },
      temporal,
    };
    const input: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> = {
      ...base,
      canonical: {
        ...published,
        value: {
          ...published.value,
          subject: {
            ...published.value.subject,
            id: "investigation-subject:steering",
            displayName: "Steering",
            candidateIds: [
              "OR:wt.part.WTPart:1717121",
              "MAT7893",
            ],
            confidence: "verified",
            reasons: ["Accepted cross-application product subject"],
            provenance: source.provenance,
            temporal,
          },
          entities: [source, target],
          relationships: [],
          evidence: [],
          sources: [],
          identityClusters: [],
          knowledgeGraph: undefined,
        },
      },
    };
    const service = createFactualEvidenceService(async () => input);

    const response = await service.resolveRelationship(
      String(investigationId),
      {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceEntityId: source.id,
        sourceEntityType: "part",
        sourceApplication: "windchill",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: [],
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.result).toMatchObject({
      status: "resolved",
      source: { canonicalId: source.id },
      recordResolution: {
        method: "shared-subject-representative",
        selectedTargetIds: [target.id],
      },
    });
    expect(response.result.targets.map((entity) => entity.canonicalId)).toEqual([target.id]);
  });

  it("resolves the exact canonical approved pair and returns MAT7893 blocked stock zero", async () => {
    const input = approvedPairSnapshot();
    const { relationship, response } = await retrieveApprovedPairFacts(
      input,
      "sap.stock.blocked",
    );
    if (!response) throw new Error("The accepted pair should resolve before fact retrieval.");
    const approvedEdge = input.canonical?.value.relationships.find(
      (relationship) => relationship.id === "approved-wc-sap-same-product",
    );

    expect(approvedEdge).toMatchObject({
      kind: "REPRESENTS_SAME_PRODUCT",
      family: "project-assumption",
      sourceEntityId: relationship.source.canonicalId,
      targetEntityId: APPROVED_SAP_MATERIAL_ID,
      evidenceIds: ["approved-wc-sap-assumption"],
      properties: {
        relationshipBasis: { type: "text", text: "approved-project-assumption" },
      },
    });
    expect(relationship).toMatchObject({
      status: "resolved",
      relationship: {
        canonicalType: "REPRESENTS_SAME_PRODUCT",
        basis: "approved-project-assumption",
      },
      recordResolution: {
        method: "accepted-relationship-evidence",
        selectedTargetIds: [APPROVED_SAP_MATERIAL_ID],
        candidates: expect.arrayContaining([
          expect.objectContaining({
            targetEntityId: "sap:material:mat7893-decoy",
            disposition: "rejected",
          }),
        ]),
      },
    });
    expect(relationship.targets.map((target) => target.canonicalId))
      .toEqual([APPROVED_SAP_MATERIAL_ID]);
    expect(response.evidence.facts).toHaveLength(1);
    expect(response.evidence.facts[0]).toMatchObject({
      fieldId: "sap.stock.blocked",
      sourceEntityId: "sap:stock-metric:blocked-stock",
      sourceNativeId: "MAT7893:Blocked stock",
      exactSourceValue: 0,
      dimensions: expect.arrayContaining([
        expect.objectContaining({ dimensionId: "plant", exactValue: "1001" }),
        expect.objectContaining({ dimensionId: "unit", exactValue: "EA" }),
      ]),
      authorizationDecisionId: "approved-pair-decision",
    });
    expect(input.canonical?.value.entities.find((entity) =>
      entity.id === "sap:stock-metric:blocked-stock")?.properties).toMatchObject({
      plant: { type: "text", text: "1001" },
      unit: { type: "text", text: "EA" },
    });
    expect(response.evidence).toMatchObject({
      investigationId: String(investigationId),
      sourceVersion: String(response.evidence.snapshotRevision),
      authorizationDecisionId: "approved-pair-decision",
    });
  });

  it("projects plant and unit from fields on the same stock record", async () => {
    const base = approvedPairSnapshot();
    const canonicalSnapshot = base.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");

    const canonical = canonicalSnapshot.value;
    const stock = canonical.entities.find((entity) =>
      entity.id === "sap:stock-metric:blocked-stock");
    const valueCandidate = stock?.sourceFieldMetadata?.stock?.[0];
    if (!stock || !valueCandidate?.sourceProvenance) {
      throw new Error("Fixture requires an evidenced blocked-stock value.");
    }
    const stockProvenance = valueCandidate.sourceProvenance;

    const dimensionFields = [
      { fieldName: "plant", value: "1001", evidenceId: "sap-blocked-stock-plant-evidence" },
      { fieldName: "unit", value: "EA", evidenceId: "sap-blocked-stock-unit-evidence" },
    ] as const;
    const dimensionCandidates = Object.fromEntries(dimensionFields.map((field) => [
      field.fieldName,
      [{
        sourceValue: field.value,
        sourceFieldName: field.fieldName,
        nativeRecordKind: "stock-metric",
        candidateId: `sap-blocked-stock-${field.fieldName}`,
        sourceProvenance: stockProvenance,
        sourceAuthority: "source-authoritative" as const,
        citationIds: [field.evidenceId],
      }],
    ]));
    const stockWithoutValueDimensions: IntelligenceEntity = {
      ...stock,
      sourceFieldMetadata: {
        ...stock.sourceFieldMetadata,
        stock: [{ ...valueCandidate, sourceScope: undefined }],
        ...dimensionCandidates,
      },
    };
    const supportingEvidence = dimensionFields.map((field) => ({
      id: field.evidenceId,
      kind: "source-field" as const,
      summary: `SAP blocked stock ${field.fieldName}`,
      source: "sap" as const,
      fieldId: `metadata.sap.stock-metric.${field.fieldName}`,
      sourceFieldName: field.fieldName,
      provenance: stockProvenance,
      temporal: stock.temporal,
    }));
    const input: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> = {
      ...base,
      acceptedEvidenceIds: [
        ...base.acceptedEvidenceIds,
        ...dimensionFields.map((field) => field.evidenceId),
      ],
      canonical: {
        ...canonicalSnapshot,
        value: {
          ...canonical,
          entities: canonical.entities.map((entity) =>
            entity.id === stock.id ? stockWithoutValueDimensions : entity),
          evidence: [...canonical.evidence, ...supportingEvidence],
        },
      },
    };

    const { response } = await retrieveApprovedPairFacts(input, "sap.stock.blocked");
    if (!response) throw new Error("The accepted pair should resolve before fact retrieval.");
    const fact = response.evidence.facts[0];

    expect(fact).toMatchObject({
      sourceEntityId: stock.id,
      exactSourceValue: 0,
      dimensions: expect.arrayContaining([
        expect.objectContaining({ dimensionId: "plant", exactValue: "1001" }),
        expect.objectContaining({ dimensionId: "unit", exactValue: "EA" }),
      ]),
      citationIds: expect.arrayContaining(dimensionFields.map((field) => field.evidenceId)),
    });
  });

  it.each([
    "dangling",
    "unaccepted",
    "wrong-kind",
    "missing-edge-evidence",
  ] as const)(
    "does not select a target from %s canonical relationship evidence",
    async (failure) => {
      const input = approvedPairSnapshotWithInvalidRelationshipEvidence(failure);
      const { relationship, response } = await retrieveApprovedPairFacts(
        input,
        "sap.stock.blocked",
      );

      expect(relationship).toMatchObject({
        status: "not-found",
        targets: [],
        recordResolution: { selectedTargetIds: [] },
      });
      expect(response).toBeUndefined();
    },
  );

  it("keeps a missing MAT7893 blocked-stock fact distinct from exact zero", async () => {
    const input = approvedPairSnapshot({ includeBlockedStockFact: false });
    const { relationship, response } = await retrieveApprovedPairFacts(input, "sap.stock.blocked");

    expect(relationship).toMatchObject({
      status: "resolved",
      targets: [expect.objectContaining({ canonicalId: APPROVED_SAP_MATERIAL_ID })],
    });
    if (!response) throw new Error("The accepted pair should resolve before fact retrieval.");
    expect(response.evidence.facts).toEqual([]);
  });

  it("uses a fallback blocked-stock value by SAP native ID despite stale metadata and no stock edge", async () => {
    const base = snapshot();
    const published = base.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");

    const temporal = { assembledAt, capturedAt, freshness: "stale" as const };
    const source: IntelligenceEntity = {
      id: "subject:steering",
      kind: "source-representation",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "OR:wt.part.WTPart:1717121",
        observedAt: "2026-09-02T08:52:12.742Z",
        authority: "source-authoritative",
      },
      temporal,
    };
    const material: IntelligenceEntity = {
      id: "sap:material:mat7893",
      kind: "source-representation",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: {
        materialNumber: { type: "text", text: "MAT7893" },
      },
      provenance: {
        source: "sap",
        provider: "sap-fixture",
        nativeId: "MAT7893",
        observedAt: "2026-09-02T08:52:12.742Z",
        authority: "source-authoritative",
      },
      temporal,
    };
    const stock: IntelligenceEntity = {
      id: "sap:stock-metric:blocked-stock",
      kind: "stock-metric",
      displayName: "Blocked stock",
      identityQuality: "native",
      assertion: "fact",
      properties: {
        value: { type: "number", number: 0 },
        plant: { type: "text", text: "1001" },
        unit: { type: "text", text: "EA" },
        dataSource: { type: "text", text: "fallback-snapshot" },
        fallbackActive: { type: "boolean", boolean: true },
      },
      sourceFieldMetadata: {
        value: [{
          sourceValue: 0,
          sourceFieldName: "value",
          nativeRecordKind: "stock-metric",
          candidateId: "blocked-stock-fallback-value",
          sourceProvenance: {
            source: "sap",
            provider: "sap-fixture",
            nativeId: "MAT7893:Blocked stock",
            observedAt: "2026-09-02T08:52:12.742Z",
            authority: "source-authoritative",
          },
          sourceAuthority: "source-authoritative",
          freshness: "stale",
          citationIds: ["unaccepted-blocked-stock-source"],
          sourceScope: {
            dimensions: [
              { dimensionId: "plant", label: "Plant", exactValue: "1001", valueType: "identifier" },
              { dimensionId: "unit", label: "Unit", exactValue: "EA", valueType: "text", unit: "EA" },
            ],
          },
        }],
      },
      provenance: {
        source: "sap",
        provider: "sap-fixture",
        nativeId: "MAT7893:Blocked stock",
        observedAt: "2026-09-02T08:52:12.742Z",
        authority: "source-authoritative",
      },
      temporal,
    };
    const input: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> = {
      ...base,
      canonical: {
        ...published,
        value: {
          ...published.value,
          subject: {
            ...published.value.subject,
            displayName: "Steering",
            candidateIds: [
              source.provenance.nativeId!,
              material.provenance.nativeId!,
            ],
            confidence: "verified",
            provenance: source.provenance,
            temporal,
          },
          entities: [source, material, stock],
          relationships: [],
          evidence: [],
          sources: [],
          identityClusters: [],
          knowledgeGraph: undefined,
        },
      },
    };
    const service = createFactualEvidenceService(async () => input);
    const traversal = {
      ruleId: "WC_SAP_PART_MATERIAL",
      sourceEntityId: source.id,
      sourceEntityType: "part",
      sourceApplication: "windchill",
      targetApplication: "sap",
      targetEntityType: "material",
      requestedFieldIds: ["sap.stock.blocked"],
    } as const;
    const authorization = {
      decisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    };
    const relationship = await service.resolveRelationship(
      String(investigationId),
      traversal,
      undefined,
      authorization,
    );
    expect(relationship.result.status).toBe("resolved");

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ...traversal,
          resolvedTargetEntityIds: relationship.result.targets.map((target) =>
            target.canonicalId),
        },
      },
      {
        sourceVersion: relationship.result.binding.sourceVersion,
        ontologyVersion: relationship.result.binding.ontologyVersion,
      },
      authorization,
    );

    expect(response.evidence.facts).toEqual([
      expect.objectContaining({
        sourceEntityId: stock.id,
        fieldId: "sap.stock.blocked",
        exactSourceValue: 0,
        freshness: "current",
        derivationStatus: "fallback",
        dimensions: expect.arrayContaining([
          expect.objectContaining({ dimensionId: "plant", exactValue: "1001" }),
          expect.objectContaining({ dimensionId: "unit", exactValue: "EA" }),
        ]),
      }),
    ]);
  });

  it("returns an evidenced zero as a fact while keeping absent fields as no-fact", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceMaterialReference: "SAP-MATERIAL-42",
      stockSourceValue: 0,
    });
    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("The shared identity should resolve a Material.");

    expect(response.evidence.facts).toHaveLength(1);
    expect(response.evidence.facts[0].exactSourceValue).toBe(0);
    expect(relationship).toMatchObject({
      status: "resolved",
      targets: [expect.objectContaining({ canonicalId: "sap-material-42" })],
    });
  });

  it("does not treat sole-candidate pilot co-membership as record-resolution evidence", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourcePartNumber: "WINDCHILL-MATERIAL-001",
      targetMaterialNumbers: ["WINDCHILL-MATERIAL-002", "WINDCHILL-MATERIAL-003"],
      acceptedRelationshipTargetId: "sap-material-42",
      acceptedRelationshipMechanism: "domain-owner-approved-pilot",
    });
    const { relationship } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(relationship).toMatchObject({
      status: "ambiguous",
      recordResolution: {
        method: "fuzzy-identity-field",
        ambiguityStatus: "ambiguous",
        selectedTargetIds: [],
      },
    });
    expect(relationship.recordResolution.candidates).toHaveLength(2);
  });

  it("does not broaden unresolved traversal to unrelated SAP facts", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourcePartNumber: "NO-MATCHING-PART-IDENTITY",
      targetMaterialNumbers: ["UNRELATED-MATERIAL", "SECOND-UNRELATED-MATERIAL"],
    });
    const loadSnapshot = vi.fn(async () => input);
    const service = createFactualEvidenceService(loadSnapshot);
    const relationshipResponse = await service.resolveRelationship(
      String(investigationId),
      {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceEntityId: "windchill-part-17",
        sourceEntityType: "part",
        sourceApplication: "windchill",
        targetApplication: "sap",
        targetEntityType: "material",
        requestedFieldIds: ["sap.stock.unrestricted"],
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(loadSnapshot).toHaveBeenCalledTimes(1);
    expect(relationshipResponse.result).toMatchObject({
      status: "not-found",
      targets: [],
      recordResolution: { selectedTargetIds: [] },
    });
  });

  it("returns no fact when the resolved Material has no requested field", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceMaterialReference: "SAP-MATERIAL-42",
    });

    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.value"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("The part-to-material relation should resolve.");

    expect(relationship.status).toBe("resolved");
    expect(response.evidence.facts).toEqual([]);
  });

  it("does not include unlinked stock facts in target facts", async () => {
    const input = windchillSapRelationshipIntegrationSnapshotFixture({
      sourceMaterialReference: "SAP-MATERIAL-42",
      includeStockRelationship: false,
    });
    const { relationship, response } = await resolveThenRetrieveFacts(
      input,
      {
        requested: true,
        linkedEntityIds: ["windchill-part-17"],
        sourceApplications: ["windchill"],
        fieldIds: [],
        exactIdentifiers: ["WT-PART-17"],
        reasonCode: "relationship-stock",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "windchill-part-17",
          sourceEntityType: "part",
          sourceApplication: "windchill",
          targetApplication: "sap",
          targetEntityType: "material",
          requestedFieldIds: ["sap.stock.unrestricted"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    if (!response) throw new Error("The part-to-material relation should resolve.");

    expect(response.evidence.facts).toHaveLength(0);
    expect(relationship).toMatchObject({
      status: "resolved",
      targets: [expect.objectContaining({ canonicalId: "sap-material-42" })],
    });
  });

  it("binds unversioned exact facts to the accepted snapshot and preserves stock dimensions", async () => {
    const snapshot = sapSnapshot({
      kind: "stock-metric",
      displayName: "Unrestricted stock",
      sourceFieldName: "value",
      nativeRecordKind: "stock-metric",
    });
    const canonical = ensureInvestigationKnowledgeGraph(snapshot).canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }
    const graph = canonical.knowledgeGraph;
    const service = createFactualEvidenceService(async () => snapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["sap"],
        fieldIds: ["sap.stock.unrestricted"],
        exactIdentifiers: [],
        reasonCode: "exact-fact",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence).toMatchObject({
      sourceVersion: String(graph.snapshotRevision),
      ontologyVersion: graph.ontologyVersion,
      authorizationDecisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    });
    expect(response.evidence.facts).toHaveLength(1);
    expect(response.evidence.facts[0]).toMatchObject({
      fieldId: "sap.stock.unrestricted",
      exactSourceValue: 0,
      dimensions: expect.arrayContaining([
        expect.objectContaining({ label: "Plant", exactValue: "1000" }),
        expect.objectContaining({ label: "Unit", exactValue: "EA" }),
      ]),
      freshness: "current",
      citationEligible: true,
      citationIds: expect.arrayContaining([expect.stringMatching(/^source-evidence:/)]),
    });
  });

  it("rejects fact retrieval when the requested graph snapshot is stale", async () => {
    const service = createFactualEvidenceService(async () => configitSnapshot());

    await expect(service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: [],
        reasonCode: "broad-overview",
      },
      { sourceVersion: "stale", ontologyVersion: "stale" },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    )).rejects.toMatchObject({ status: 409 });
  });

  it("applies explicit source identifiers without narrowing unrequested facts", async () => {
    const enriched = ensureInvestigationKnowledgeGraph(configitSnapshot());
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => configitSnapshot());
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: [],
        fieldIds: [],
        exactIdentifiers: ["PM-17"],
        reasonCode: "exact-identifier",
      },
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceNativeId)).toEqual(["PM-17"]);
  });

  it("serves selected-application participation with accepted evidence lineage", async () => {
    const enriched = ensureInvestigationKnowledgeGraph(configitSnapshot());
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => configitSnapshot());
    const response = await service.retrieveApplicationContext(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["configit"],
        reasonCode: "application-summary",
      },
      {
        sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
        ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
      },
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.participations).toHaveLength(1);
    expect(response.evidence.participations[0]).toMatchObject({
      sourceApplication: "configit",
      canonicalEntityIds: ["configit-product-model-17"],
      evidenceIds: expect.arrayContaining([
        "evidence-configit-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      citationIds: expect.arrayContaining([
        "evidence-configit-17",
        expect.stringMatching(/^source-evidence:/),
      ]),
      authorizationDecisionId: "decision-42",
    });
    expect(response.evidence.authoritativeEntityIds).toEqual(["configit-product-model-17"]);
  });

  it("serves unbound application-context participation from the accepted snapshot", async () => {
    const enriched = ensureInvestigationKnowledgeGraph(configitSnapshot());
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => configitSnapshot());
    const response = await service.retrieveApplicationContext(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["configit"],
        reasonCode: "application-summary",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.sourceVersion).toBe(String(canonical.knowledgeGraph.snapshotRevision));
    expect(response.evidence.ontologyVersion).toBe(canonical.knowledgeGraph.ontologyVersion);
    expect(response.evidence.participations).toHaveLength(1);
  });

  it("serves broad cross-system facts and application participation from the full accepted snapshot", async () => {
    const acceptedSnapshot = crossSystemSnapshot();
    const enriched = ensureInvestigationKnowledgeGraph(acceptedSnapshot);
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const binding = {
      sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
      ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
    };
    const authorization = {
      decisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    };
    const [factResponse, applicationResponse] = await Promise.all([
      service.retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [],
          sourceApplications: [],
          fieldIds: [],
          exactIdentifiers: [],
          reasonCode: "broad-overview",
        },
        binding,
        authorization,
      ),
      service.retrieveApplicationContext(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [],
          sourceApplications: [],
          reasonCode: "broad-overview",
        },
        binding,
        authorization,
      ),
    ]);

    expect(new Set(factResponse.evidence.facts.map((fact) => fact.sourceApplication))).toEqual(
      new Set(["codebeamer", "configit", "sap", "windchill"]),
    );
    expect(new Set(applicationResponse.evidence.participations.map((item) => item.sourceApplication))).toEqual(
      new Set(["codebeamer", "configit", "sap", "windchill"]),
    );
  });

  it("serves exact raw source-property facts and citations from all four applications", async () => {
    const acceptedSnapshot = rawSourcePropertySnapshot();
    const enriched = ensureInvestigationKnowledgeGraph(acceptedSnapshot);
    const canonical = enriched.canonical?.value;
    if (!isEngineeringIntelligenceInvestigationV1(canonical) || !canonical.knowledgeGraph) {
      throw new Error("Fixture requires a graph-bound accepted snapshot.");
    }

    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const binding = {
      sourceVersion: String(canonical.knowledgeGraph.snapshotRevision),
      ontologyVersion: canonical.knowledgeGraph.ontologyVersion,
    };
    const authorization = {
      decisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    };
    const [factResponse, applicationResponse] = await Promise.all([
      service.retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [],
          sourceApplications: [],
          fieldIds: [],
          exactIdentifiers: [],
          reasonCode: "broad-overview",
        },
        binding,
        authorization,
      ),
      service.retrieveApplicationContext(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [],
          sourceApplications: [],
          reasonCode: "broad-overview",
        },
        binding,
        authorization,
      ),
    ]);

    const expectedFacts = [
      ["windchill", "weight", "2.50 KG"],
      ["configit", "expression", "if STYPE.LCSTYPE then not ORIENTATION.[05]"],
      ["codebeamer", "description", "Steering system shall support the specified load."],
      ["sap", "availableQuantity", 5000],
      ["sap", "unit", "EA"],
    ] as const;
    for (const [source, fieldName, value] of expectedFacts) {
      expect(factResponse.evidence.facts).toEqual(expect.arrayContaining([
        expect.objectContaining({
          sourceApplication: source,
          sourceFieldName: fieldName,
          exactSourceValue: value,
          citationIds: expect.arrayContaining([expect.any(String)]),
          citationEligible: true,
        }),
      ]));
    }
    expect(new Set(applicationResponse.evidence.participations.map((item) => item.sourceApplication))).toEqual(
      new Set(["codebeamer", "configit", "sap", "windchill"]),
    );
    expect(applicationResponse.evidence.participations.every((item) =>
      item.evidenceIds.length > 0 && item.citationIds.length > 0)).toBe(true);
  });

  it("retrieves only evidence-linked SAP stock facts and preserves every plant row", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "OR:wt.part.WTPart:1717121",
        fields: [{ name: "partNumber", value: "P-100" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-100",
        fields: [
          { name: "materialNumber", value: "P-100" },
          {
            name: "Blocked stock",
            value: 12.5,
            dimensions: [{
              dimensionId: "plant",
              label: "Plant",
              exactValue: "1000",
              valueType: "identifier",
            }],
          },
          {
            name: "Blocked stock",
            value: 7,
            dimensions: [{
              dimensionId: "plant",
              label: "Plant",
              exactValue: "2000",
              valueType: "identifier",
            }],
          },
        ],
      },
      {
        id: "sap-material-2",
        source: "sap",
        kind: "material",
        nativeId: "MAT-101",
        fields: [
          { name: "materialNumber", value: "P-100" },
          {
            name: "Blocked stock",
            value: 3,
            dimensions: [{
              dimensionId: "plant",
              label: "Plant",
              exactValue: "3000",
              valueType: "identifier",
            }],
          },
        ],
      },
      {
        id: "sap-material-unrelated",
        source: "sap",
        kind: "material",
        nativeId: "MAT-999",
        fields: [
          { name: "materialNumber", value: "UNRELATED" },
          { name: "Blocked stock", value: 88 },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.material.Blocked stock"],
        exactIdentifiers: ["OR:wt.part.WTPart:1717121"],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual([
      "sap-material-1",
      "sap-material-1",
      "sap-material-2",
    ]);
    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([12.5, 7, 3]);
    expect(response.evidence.facts.flatMap((fact) => fact.dimensions.map((dimension) =>
      dimension.exactValue))).toEqual(["1000", "2000", "3000"]);
    expect(response.evidence.relationshipMappings).toHaveLength(2);
    expect(response.evidence.relationshipMappings[0]).toMatchObject({
      sourceEntityId: "windchill-part-1",
      targetEntityId: "sap-material-1",
      resolutionMethod: "identity-exact",
    });
    expect(response.evidence.relationshipResolution).toMatchObject({
      resolutionState: "resolved",
      candidateEntityIds: ["sap-material-1", "sap-material-2"],
    });
  });

  it("labels a direct Part-to-Material identity mapping with the identity rule", async () => {
    const partId = "OR:wt.part.WTPart:1717121";
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-occurrence-1",
        source: "windchill",
        kind: "part-occurrence",
        nativeId: "0000003874/0000003874#0",
        fields: [
          { name: "Part ID", value: partId },
          { name: "partNumber", value: "P-100" },
        ],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "source-representation",
        nativeId: "MAT-100",
        fields: [{ name: "materialNumber", value: "P-100" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["windchill.part.identity", "sap.material.material-number"],
        exactIdentifiers: [partId],
        reasonCode: "cross-application-identity",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual(["P-100"]);
    expect(response.evidence.relationshipMappings).toHaveLength(1);
    expect(response.evidence.relationshipMappings[0]).toMatchObject({
      ruleId: "WC_SAP_PART_MATERIAL",
      sourceEntityId: "windchill-part-occurrence-1",
      targetEntityId: "sap-material-1",
      resolutionMethod: "identity-exact",
    });
  });

  it("resolves a Windchill part occurrence to a SAP source representation by source identity", async () => {
    const partId = "OR:wt.part.WTPart:1717121";
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-occurrence-1",
        source: "windchill",
        kind: "part-occurrence",
        nativeId: "0000003874/0000003874#0",
        fields: [
          { name: "Part ID", value: partId },
          { name: "partNumber", value: "P-100" },
        ],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "source-representation",
        nativeId: "MAT-100",
        fields: [
          { name: "materialNumber", value: "P-100" },
          {
            name: "Blocked stock",
            value: 12.5,
            dimensions: [{
              dimensionId: "plant",
              label: "Plant",
              exactValue: "1000",
              valueType: "identifier",
            }],
          },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.source-representation.Blocked stock"],
        exactIdentifiers: [partId],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([12.5]);
    expect(response.evidence.relationshipMappings).toHaveLength(1);
    expect(response.evidence.relationshipMappings[0]).toMatchObject({
      sourceEntityId: "windchill-part-occurrence-1",
      targetEntityId: "sap-material-1",
      resolutionMethod: "identity-exact",
      sourceValue: "P-100",
      targetValue: "P-100",
    });
    expect(response.evidence.relationshipResolution).toMatchObject({
      resolutionState: "resolved",
      candidateEntityIds: ["sap-material-1"],
    });
  });

  it("resolves the selected Part through its source-authoritative part-revision record", async () => {
    const partId = "OR:wt.part.WTPart:1717121";
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-revision-1",
        source: "windchill",
        kind: "change-task",
        nativeId: partId,
        fields: [
          { name: "recordKind", value: "part-revision" },
          { name: "number", value: "0000003874" },
        ],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "source-representation",
        nativeId: "MAT7893",
        fields: [{ name: "materialNumber", value: "MAT7893" }],
      },
      {
        id: "sap-stock-1",
        source: "sap",
        kind: "stock-metric",
        nativeId: "MAT7893:Unrestricted stock",
        fields: [{
          name: "Unrestricted stock",
          value: 10,
          recordKind: "stock-metric",
          dimensions: [
            {
              dimensionId: "plant",
              label: "Plant",
              exactValue: "1001",
              valueType: "identifier",
            },
            {
              dimensionId: "unit",
              label: "Unit",
              exactValue: "EA",
              valueType: "text",
            },
          ],
        }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["sap.stock.unrestricted", "sap.stock.plant", "sap.stock.unit"],
        exactIdentifiers: [partId],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([10]);
    expect(response.evidence.facts[0]).toMatchObject({
      sourceEntityId: "sap-stock-1",
      dimensions: expect.arrayContaining([
        expect.objectContaining({ dimensionId: "plant", exactValue: "1001" }),
        expect.objectContaining({ dimensionId: "unit", exactValue: "EA" }),
      ]),
    });
    expect(response.evidence.relationshipMappings).toEqual(expect.arrayContaining([
      expect.objectContaining({
        ruleId: "WC_SAP_PART_TO_STOCK",
        sourceEntityId: "windchill-part-revision-1",
        targetEntityId: "sap-material-1",
        resolutionMethod: "fuzzy-field-mapping",
        sourceValue: "0000003874",
        targetValue: "MAT7893",
        sourceEvidenceIds: expect.arrayContaining([
          "relationship-evidence:windchill-part-revision-1:1",
        ]),
        targetCitationIds: expect.arrayContaining([
          "cite:evidence:relationship-evidence%3Asap-material-1%3A0",
        ]),
      }),
      expect.objectContaining({
        ruleId: "WC_SAP_PART_TO_STOCK",
        sourceEntityId: "windchill-part-revision-1",
        targetEntityId: "sap-stock-1",
      }),
    ]));
  });

  it("retrieves Windchill part number and revision values from accepted source fields", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-occurrence-1",
        source: "windchill",
        kind: "part-occurrence",
        nativeId: "0000003874/0000003874#0",
        fields: [{ name: "partNumber", value: "0000003874" }],
      },
      {
        id: "windchill-part-revision-1",
        source: "windchill",
        kind: "change-task",
        nativeId: "OR:wt.part.WTPart:1717121",
        fields: [
          { name: "recordKind", value: "part-revision", recordKind: "part-revision" },
          { name: "number", value: "0000003874", recordKind: "part-revision" },
          { name: "revision", value: "A", recordKind: "part-revision" },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill"],
        fieldIds: ["windchill.part.number", "windchill.part.revision"],
        exactIdentifiers: [],
        reasonCode: "requested-part-attributes",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).toEqual(expect.arrayContaining([
      expect.objectContaining({
        sourceApplication: "windchill",
        sourceEntityId: "windchill-part-occurrence-1",
        fieldId: "windchill.part.number",
        exactSourceValue: "0000003874",
        citationEligible: true,
      }),
      expect.objectContaining({
        sourceApplication: "windchill",
        sourceEntityId: "windchill-part-revision-1",
        fieldId: "windchill.part.revision",
        exactSourceValue: "A",
        citationEligible: true,
      }),
    ]));
  });

  it("expands the SAP target set through exact shared preferredProductId", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "preferredProductId", value: "PRODUCT-77" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [
          { name: "preferredProductId", value: "PRODUCT-77" },
          { name: "Blocked stock", value: 4 },
        ],
      },
      {
        id: "sap-material-2",
        source: "sap",
        kind: "material",
        nativeId: "MAT-2",
        fields: [
          { name: "preferredProductId", value: "OTHER-PRODUCT" },
          { name: "Blocked stock", value: 9 },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.material.Blocked stock"],
        exactIdentifiers: [],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual(["sap-material-1"]);
    expect(response.evidence.relationshipMappings[0]).toMatchObject({
      targetEntityId: "sap-material-1",
      resolutionMethod: "preferred-product-id",
    });
  });

  it("retrieves a differently named Material through the registered identity fields", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "partNumber", value: "PUMP-1001" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [
          { name: "materialNumber", value: "PUMP-1002" },
          { name: "Blocked stock", value: 4 },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.material.Blocked stock"],
        exactIdentifiers: [],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).toHaveLength(1);
    const sapMapping = response.evidence.relationshipMappings.find((mapping) =>
      mapping.targetApplication === "sap",
    );
    expect(sapMapping).toMatchObject({
      targetEntityId: "sap-material-1",
      resolutionMethod: "fuzzy-field-mapping",
      fuzzyScore: expect.any(Number),
    });
    if (sapMapping && "fuzzyScore" in sapMapping && sapMapping.fuzzyScore !== undefined) {
      expect(sapMapping.fuzzyScore).toBeCloseTo(8 / 9);
    }
  });

  it("retrieves all fuzzy Part-to-Material candidates without ranking or thresholds", async () => {
    const lowConfidenceSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "partNumber", value: "MOTOR-17" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [
          { name: "materialNumber", value: "PUMP-42" },
          { name: "Blocked stock", value: 4 },
        ],
      },
    ]);
    const lowService = createFactualEvidenceService(async () => lowConfidenceSnapshot);
    const plan = {
      requested: true,
      linkedEntityIds: ["windchill-part-1"],
      sourceApplications: ["windchill", "sap"],
      fieldIds: ["metadata.sap.material.Blocked stock"],
      exactIdentifiers: [],
      reasonCode: "cross-application-stock",
    };
    const authorization = {
      decisionId: "decision-42",
      requestId: "request-42",
      traceId: "trace-42",
    };
    const lowResponse = await lowService.retrieveFacts(
      String(investigationId),
      plan,
      undefined,
      authorization,
    );

    expect(lowResponse.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([4]);
    expect(lowResponse.evidence.relationshipResolution).toMatchObject({
      resolutionState: "resolved",
      candidateEntityIds: ["sap-material-1"],
    });
    expect(lowResponse.evidence.relationshipMappings[0].resolutionMethod)
      .toBe("fuzzy-field-mapping");

    const ambiguousSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "partNumber", value: "BRACKET-100" }],
      },
      ...["BRACKET-101", "BRACKET-102"].map((materialNumber, index) => ({
        id: `sap-material-${index + 1}`,
        source: "sap" as const,
        kind: "material",
        nativeId: `MAT-${index + 1}`,
        fields: [
          { name: "materialNumber", value: materialNumber },
          { name: "Blocked stock", value: index + 1 },
        ],
      })),
    ]);
    const ambiguousService = createFactualEvidenceService(async () => ambiguousSnapshot);
    const ambiguousResponse = await ambiguousService.retrieveFacts(
      String(investigationId),
      plan,
      undefined,
      authorization,
    );

    expect(ambiguousResponse.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([1, 2]);
    expect(ambiguousResponse.evidence.relationshipResolution).toMatchObject({
      resolutionState: "resolved",
      candidateEntityIds: ["sap-material-1", "sap-material-2"],
    });
    expect(ambiguousResponse.evidence.relationshipMappings.map((mapping) =>
      mapping.targetEntityId)).toEqual(["sap-material-1", "sap-material-2"]);
  });

  it("retrieves SAP stock-metric facts when the generic unit alias also matches movement fields", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "partNumber", value: "PUMP-1001" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "PUMP-1002",
        fields: [{ name: "materialNumber", value: "PUMP-1002" }],
      },
      {
        id: "sap-stock-1",
        source: "sap",
        kind: "stock-metric",
        nativeId: "PUMP-1002:Blocked stock",
        fields: [{ name: "Blocked stock", value: 4, recordKind: "stock-metric" }],
      },
      {
        id: "sap-stock-unrelated",
        source: "sap",
        kind: "stock-metric",
        nativeId: "UNRELATED:Blocked stock",
        fields: [{ name: "Blocked stock", value: 99, recordKind: "stock-metric" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: [
          "sap.stock.blocked",
          "sap.stock.plant",
          "sap.stock.unit",
          "sap.material-movement.unit",
          "sap.accounting-line.unit",
        ],
        exactIdentifiers: [],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([4]);
    expect(response.evidence.facts[0].sourceEntityId).toBe("sap-stock-1");
    expect(response.evidence.relationshipMappings[0]).toMatchObject({
      targetEntityId: "sap-material-1",
      resolutionMethod: "fuzzy-field-mapping",
    });
    expect(response.evidence.relationshipMappings).toEqual(expect.arrayContaining([
      expect.objectContaining({
        ruleId: "WC_SAP_PART_TO_STOCK",
        sourceEntityId: "windchill-part-1",
        targetEntityId: "sap-stock-1",
        targetEvidenceIds: expect.arrayContaining(["relationship-evidence:sap-stock-1:0"]),
      }),
    ]));
  });

  it("uses the registered fuzzy field mapping when no calibration is configured", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "partNumber", value: "PUMP-1001" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [
          { name: "materialNumber", value: "PUMP-1002" },
          { name: "Blocked stock", value: 4 },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.material.Blocked stock"],
        exactIdentifiers: [],
        reasonCode: "cross-application-stock",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([4]);
    expect(response.evidence.relationshipResolution).toMatchObject({
      resolutionState: "resolved",
      candidateEntityIds: ["sap-material-1"],
    });
    expect(response.evidence.relationshipMappings[0].resolutionMethod)
      .toBe("fuzzy-field-mapping");
  });

  it("infers change-to-movement causality only across affected-part and material evidence", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-change-1",
        source: "windchill",
        kind: "change-notice",
        nativeId: "CN-1",
        fields: [{ name: "affectedParts", value: ["windchill-part-1"] }],
      },
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [
          { name: "partNumber", value: "PART-100" },
          { name: "preferredProductId", value: "PRODUCT-77" },
        ],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [
          { name: "materialNumber", value: "MAT-456" },
          { name: "preferredProductId", value: "PRODUCT-77" },
        ],
      },
      {
        id: "sap-movement-1",
        source: "sap",
        kind: "material-movement",
        nativeId: "DOC-1",
        fields: [
          { name: "materialNumber", value: "MAT-456" },
          { name: "quantityDelta", value: "-1 EA", recordKind: "material-movement" },
        ],
      },
      {
        id: "sap-movement-unrelated",
        source: "sap",
        kind: "material-movement",
        nativeId: "DOC-2",
        fields: [
          { name: "materialNumber", value: "M-UNRELATED" },
          { name: "quantityDelta", value: "-99 EA", recordKind: "material-movement" },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-change-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["sap.material-movement.quantity-delta"],
        exactIdentifiers: [],
        reasonCode: "change-movement-causality",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual(["sap-movement-1"]);
    const causalMapping = response.evidence.relationshipMappings.find((mapping) =>
      mapping.ruleId === "WC_CHANGE_TO_SAP_MOVEMENT",
    );
    expect(causalMapping).toMatchObject({
      sourceEntityId: "windchill-change-1",
      targetEntityId: "sap-movement-1",
      resolutionMethod: "causal-inference",
      targetValue: "MAT-456",
      targetFieldPath: "preferredProductId -> materialNumber -> materialNumber",
    });
    expect(causalMapping?.targetEvidenceIds).toContain("relationship-evidence:sap-material-1:0");
    expect(causalMapping?.targetCitationIds).toContain(
      "cite:evidence:relationship-evidence%3Asap-material-1%3A0",
    );
    expect(causalMapping?.evidenceIds.length).toBeGreaterThan(0);
    expect(causalMapping?.citationIds.length).toBeGreaterThan(0);
  });

  it("matches a Change Notice number directly to SAP materialDocument", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-change-42",
        source: "windchill",
        kind: "change-notice",
        nativeId: "OR:wt.change2.WTChangeOrder2:42",
        fields: [{ name: "number", value: "00042" }],
      },
      {
        id: "sap-movement-42",
        source: "sap",
        kind: "material-movement",
        nativeId: "00042",
        fields: [
          { name: "materialDocument", value: "00042" },
          { name: "movementType", value: "261" },
          { name: "postingDate", value: "2026-12-01" },
          { name: "quantityDelta", value: -3 },
          { name: "inventoryValueDelta", value: -75 },
          { name: "unit", value: "EA" },
          { name: "currency", value: "INR" },
        ],
      },
      {
        id: "sap-movement-unrelated",
        source: "sap",
        kind: "material-movement",
        nativeId: "00043",
        fields: [
          { name: "materialDocument", value: "00043" },
          { name: "quantityDelta", value: -99 },
        ],
      },
    ]);
    const projectedFacts = projectStructuredFacts(acceptedSnapshot).facts;
    expect(projectedFacts).toEqual(expect.arrayContaining([
      expect.objectContaining({
        sourceEntityId: "windchill-change-42",
        fieldId: "metadata.windchill.change-notice.number",
        sourceFieldName: "number",
        exactSourceValue: "00042",
      }),
      expect.objectContaining({
        sourceEntityId: "sap-movement-42",
        fieldId: "sap.material-movement.material-document",
        exactSourceValue: "00042",
      }),
    ]));
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "sap"],
        fieldIds: [
          "sap.material-movement.material-document",
          "sap.material-movement.movement-type",
          "sap.material-movement.posting-date",
          "sap.material-movement.quantity-delta",
          "sap.material-movement.inventory-value-delta",
          "sap.material-movement.unit",
          "sap.material-movement.currency",
        ],
        exactIdentifiers: ["00042"],
        reasonCode: "change-to-movement-direct-match",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId))
      .toEqual(Array(7).fill("sap-movement-42"));
    expect(response.evidence.facts.map((fact) => fact.fieldId)).toEqual(expect.arrayContaining([
      "sap.material-movement.material-document",
      "sap.material-movement.movement-type",
      "sap.material-movement.posting-date",
      "sap.material-movement.quantity-delta",
      "sap.material-movement.inventory-value-delta",
      "sap.material-movement.unit",
      "sap.material-movement.currency",
    ]));
    expect(response.evidence.facts.find((fact) =>
      fact.fieldId === "sap.material-movement.quantity-delta",
    )?.exactSourceValue).toBe(-3);
    const directMapping = response.evidence.relationshipMappings.find((mapping) =>
      mapping.sourceEntityId === "windchill-change-42",
    );
    expect(directMapping).toMatchObject({
      ruleId: "WC_CHANGE_TO_SAP_MOVEMENT",
      targetEntityId: "sap-movement-42",
      resolutionMethod: "identity-exact",
      sourceFieldPath: "number",
      targetFieldPath: "materialDocument",
      sourceValue: "00042",
      targetValue: "00042",
    });
    expect(directMapping?.sourceEvidenceIds.length).toBeGreaterThan(0);
    expect(directMapping?.targetEvidenceIds.length).toBeGreaterThan(0);
    expect(directMapping?.sourceCitationIds.length).toBeGreaterThan(0);
    expect(directMapping?.targetCitationIds.length).toBeGreaterThan(0);
    expect(response.evidence.relationshipResolution.resolutionState).toBe("resolved");
  });

  it("returns every evidenced Windchill Part and marks reverse SAP resolution ambiguous", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      { id: "windchill-part-a", source: "windchill", kind: "part", nativeId: "WT-A", fields: [{ name: "number", value: "P-A" }] },
      { id: "windchill-part-b", source: "windchill", kind: "part", nativeId: "WT-B", fields: [{ name: "number", value: "P-B" }] },
      { id: "sap-material-42", source: "sap", kind: "material", nativeId: "MAT-42", fields: [{ name: "materialNumber", value: "P-42" }] },
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    canonicalSnapshot.value.universalRelationshipEvidence = [
      ...["windchill-part-a", "windchill-part-b"].map((sourceEntityId, index) => ({
        id: `accepted-windchill-sap-${index}`,
        ruleId: "WC_PART_TO_SAP_MATERIAL" as const,
        status: "confirmed" as const,
        mechanism: "governed-enterprise-identity" as const,
        approvalBasis: "domain-owner-confirmed" as const,
        reason: "Accepted SAP edge",
        source: { entityId: sourceEntityId, application: "windchill" as const, attributePath: "properties.partNumber", value: index === 0 ? "P-A" : "P-B", provider: "fixture", observedAt: capturedAt },
        target: { entityId: "sap-material-42", application: "sap" as const, attributePath: "properties.materialNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
        technicalContext: { integrationName: "fixture", protocol: "fixture", direction: "windchill-to-sap", sourceObjectType: "WTPart", targetObjectType: "Material", documentation: [] },
        evaluatedAt: capturedAt,
      })),
    ];
    acceptedSnapshot.acceptedEvidenceIds = [
      ...acceptedSnapshot.acceptedEvidenceIds,
      "accepted-windchill-sap-0",
      "accepted-windchill-sap-1",
    ];
    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["sap-material-42"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["windchill.part.identity", "sap.material.material-number"],
        exactIdentifiers: [],
        reasonCode: "ambiguous-reverse-sap",
        relationshipTraversal: {
          ruleId: "WC_SAP_PART_MATERIAL",
          sourceEntityId: "sap-material-42",
          sourceEntityType: "material",
          sourceApplication: "sap",
          targetApplication: "windchill",
          targetEntityType: "part",
          requestedFieldIds: ["windchill.part.identity", "sap.material.material-number"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(response.evidence.relationshipResolution.resolutionState).toBe("ambiguous");
    expect(response.evidence.relationshipMappings.map((mapping) => mapping.sourceEntityId))
      .toEqual(expect.arrayContaining(["windchill-part-a", "windchill-part-b"]));
    expect(response.evidence.relationshipMappings.map((mapping) =>
      [mapping.sourceEntityId, mapping.sourceValue],
    )).toEqual([
      ["windchill-part-a", "P-A"],
      ["windchill-part-b", "P-B"],
    ]);
  });

  it("does not map or return counterpart facts for a missing or unaccepted relationship edge", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      { id: "windchill-part-42", source: "windchill", kind: "part", nativeId: "WT-42", fields: [{ name: "number", value: "P-42" }] },
      { id: "codebeamer-requirement-42", source: "codebeamer", kind: "requirement", nativeId: "REQ-42", fields: [{ name: "title", value: "Candidate title" }] },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["codebeamer-requirement-42"],
        sourceApplications: ["windchill", "codebeamer"],
        fieldIds: ["windchill.part.identity", "requirement.title"],
        exactIdentifiers: [],
        reasonCode: "missing-accepted-edge",
        relationshipTraversal: {
          ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
          sourceEntityId: "codebeamer-requirement-42",
          sourceEntityType: "requirement",
          sourceApplication: "codebeamer",
          targetApplication: "windchill",
          targetEntityType: "part",
          requestedFieldIds: ["windchill.part.identity", "requirement.title"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(response.evidence.windchillCodebeamerRelationshipMappings).toEqual([]);
    expect(response.evidence.facts.filter((fact) => fact.sourceApplication === "windchill")).toEqual([]);
  });

  it("does not infer a cross-pair relationship through a shared Windchill endpoint", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      { id: "windchill-part-42", source: "windchill", kind: "part", nativeId: "WT-42", fields: [{ name: "number", value: "P-42" }] },
      { id: "sap-material-42", source: "sap", kind: "material", nativeId: "MAT-42", fields: [{ name: "materialNumber", value: "P-42" }] },
      { id: "configit-work-item-42", source: "configit", kind: "work-item", nativeId: "CFG-42", fields: [{ name: "expression", value: "Not directly linked" }] },
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    canonicalSnapshot.value.universalRelationshipEvidence = [{
      id: "accepted-windchill-sap-only",
      ruleId: "WC_PART_TO_SAP_MATERIAL",
      status: "confirmed",
      mechanism: "governed-enterprise-identity",
      approvalBasis: "domain-owner-confirmed",
      reason: "SAP edge only",
      source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.partNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
      target: { entityId: "sap-material-42", application: "sap", attributePath: "properties.materialNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
      technicalContext: { integrationName: "fixture", protocol: "fixture", direction: "windchill-to-sap", sourceObjectType: "WTPart", targetObjectType: "Material", documentation: [] },
      evaluatedAt: capturedAt,
    }];
    acceptedSnapshot.acceptedEvidenceIds = [...acceptedSnapshot.acceptedEvidenceIds, "accepted-windchill-sap-only"];
    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["configit-work-item-42"],
        sourceApplications: ["configit", "codebeamer"],
        fieldIds: ["configit.rule.expression"],
        exactIdentifiers: [],
        reasonCode: "cross-pair-no-transitive",
        relationshipTraversal: {
          ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
          sourceEntityId: "configit-work-item-42",
          sourceEntityType: "work-item",
          sourceApplication: "configit",
          targetApplication: "windchill",
          targetEntityType: "part",
          requestedFieldIds: ["configit.rule.expression"],
        },
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(response.evidence.windchillCodebeamerRelationshipMappings).toEqual([]);
    expect(response.evidence.relationshipMappings).not.toContainEqual(
      expect.objectContaining({ sourceApplication: "windchill", targetApplication: "codebeamer" }),
    );
  });

  it("returns only complete verified Windchill-mediated mappings for cross-application pairs", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      ...[42, 43].flatMap((suffix) => [
        {
          id: `windchill-change-${suffix}`,
          source: "windchill" as const,
          kind: "change-notice",
          nativeId: `CN-${suffix}`,
          fields: [
            { name: "number", value: `CN-${suffix}` },
            { name: "affectedParts", value: [`windchill-part-${suffix}`] },
          ],
        },
        {
          id: `windchill-part-${suffix}`,
          source: "windchill" as const,
          kind: "part",
          nativeId: `WT-${suffix}`,
          fields: [
            { name: "partNumber", value: `P-${suffix}` },
            { name: "windchillResourceUri", value: `https://windchill.example/part/${suffix}` },
          ],
        },
        {
          id: `sap-material-${suffix}`,
          source: "sap" as const,
          kind: "material",
          nativeId: `MAT-${suffix}`,
          fields: [{ name: "materialNumber", value: `P-${suffix}` }],
        },
        {
          id: `configit-work-item-${suffix}`,
          source: "configit" as const,
          kind: "work-item",
          nativeId: `CFG-${suffix}`,
          fields: [
            { name: "plmComponentReferences", value: [`P-${suffix}`] },
            { name: "expression", value: `Expression ${suffix}` },
          ],
        },
        {
          id: `codebeamer-requirement-${suffix}`,
          source: "codebeamer" as const,
          kind: "requirement",
          nativeId: `REQ-${suffix}`,
          fields: [
            { name: "oslcTraceLinkTargetUris", value: [`https://windchill.example/part/${suffix}`] },
            { name: "title", value: `Requirement ${suffix}` },
          ],
        },
        {
          id: `sap-movement-${suffix}`,
          source: "sap" as const,
          kind: "material-movement",
          nativeId: `DOC-${suffix}`,
          fields: [
            { name: "materialNumber", value: `MAT-${suffix}` },
            { name: "quantityDelta", value: "-1 EA", recordKind: "material-movement" },
          ],
        },
      ]),
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const edgeDefinitions = [
      {
        app: "sap",
        ruleId: "WC_PART_TO_SAP_MATERIAL",
        mechanism: "governed-enterprise-identity",
        sourcePath: "properties.partNumber",
        targetPath: "properties.materialNumber",
        sourceValue: (suffix: number) => `P-${suffix}`,
        targetValue: (suffix: number) => `P-${suffix}`,
      },
      {
        app: "configit",
        ruleId: "WC_PART_TO_CONFIGIT_MODEL",
        mechanism: "configit-plm-component-reference",
        sourcePath: "properties.partNumber",
        targetPath: "properties.plmComponentReferences",
        sourceValue: (suffix: number) => `P-${suffix}`,
        targetValue: (suffix: number) => `P-${suffix}`,
      },
      {
        app: "codebeamer",
        ruleId: "WC_PART_TO_CB_REQUIREMENT",
        mechanism: "codebeamer-oslc-trace-link",
        sourcePath: "properties.windchillResourceUri",
        targetPath: "properties.oslcTraceLinkTargetUris",
        sourceValue: (suffix: number) => `https://windchill.example/part/${suffix}`,
        targetValue: (suffix: number) => `https://windchill.example/part/${suffix}`,
      },
    ] as const;
    const acceptedEdges = [42, 43].flatMap((suffix) =>
      edgeDefinitions.map((definition) => ({
        id: `accepted-${definition.app}-${suffix}`,
        ruleId: definition.ruleId,
        status: definition.app === "codebeamer" ? "source-explicit" as const : "confirmed" as const,
        mechanism: definition.mechanism,
        approvalBasis: "domain-owner-confirmed" as const,
        reason: `Accepted ${definition.app} mapping`,
        source: {
          entityId: `windchill-part-${suffix}`,
          application: "windchill" as const,
          attributePath: definition.sourcePath,
          value: definition.sourceValue(suffix),
          provider: "fixture",
          observedAt: capturedAt,
        },
        target: {
          entityId: `${definition.app}-${definition.app === "sap" ? "material" : definition.app === "configit" ? "work-item" : "requirement"}-${suffix}`,
          application: definition.app,
          attributePath: definition.targetPath,
          value: definition.targetValue(suffix),
          provider: "fixture",
          observedAt: capturedAt,
        },
        technicalContext: {
          integrationName: "Cross-application path fixture",
          protocol: "fixture",
          direction: "windchill-to-partner",
          sourceObjectType: "WTPart",
          targetObjectType: "Partner record",
          documentation: [],
        },
        evaluatedAt: capturedAt,
      })),
    );
    canonicalSnapshot.value.universalRelationshipEvidence = acceptedEdges;
    acceptedSnapshot.acceptedEvidenceIds = [
      ...acceptedSnapshot.acceptedEvidenceIds,
      ...acceptedEdges.map((edge) => edge.id),
    ];
    const pairs = [
      ["sap", "configit", "sap.material.material-number", "configit.rule.expression", "sap-material", "configit-work-item", "MAT", "CFG"],
      ["sap", "codebeamer", "sap.material.material-number", "requirement.title", "sap-material", "codebeamer-requirement", "MAT", "REQ"],
      ["configit", "codebeamer", "configit.rule.expression", "requirement.title", "configit-work-item", "codebeamer-requirement", "CFG", "REQ"],
    ] as const;
    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    for (const [leftApp, rightApp, leftField, rightField, leftPrefix, rightPrefix, leftNative, rightNative] of pairs) {
      for (const [firstApp, secondApp, firstPrefix, firstNative, secondField] of [
        [leftApp, rightApp, leftPrefix, leftNative, rightField],
        [rightApp, leftApp, rightPrefix, rightNative, leftField],
      ] as const) {
        for (const exact of [false, true]) {
          const response = await service.retrieveFacts(
            String(investigationId),
            {
              requested: true,
              linkedEntityIds: exact ? [`${firstPrefix}-42`] : [],
              sourceApplications: [firstApp, secondApp],
              fieldIds: ["windchill.part.identity", leftField, rightField, secondField, "sap.material-movement.quantity-delta"],
              exactIdentifiers: exact ? [`${firstNative}-42`] : [],
              reasonCode: exact ? "exact-cross-application-path" : "broad-cross-application-path",
            },
            undefined,
            { decisionId: "decision-path", requestId: "request-path", traceId: "trace-path" },
          );
          const mappings = response.evidence.relationshipMappings.filter((mapping) =>
            [firstApp, secondApp].includes(mapping.sourceApplication) ||
            [firstApp, secondApp].includes(mapping.targetApplication),
          );
          expect(mappings).toHaveLength(exact ? 2 : 4);
          expect(mappings.every((mapping) =>
            mapping.sourceApplication === "windchill" &&
            [firstApp, secondApp].includes(mapping.targetApplication) &&
            mapping.evidenceIds.length > 0 &&
            mapping.citationIds.length > 0 &&
            mapping.sourceCitationIds.length > 0 &&
            mapping.targetCitationIds.length > 0,
          )).toBe(true);
          expect(response.evidence.relationshipMappings.map((mapping) => mapping.ruleId)).not.toContain(
            "WC_CHANGE_TO_SAP_MOVEMENT",
          );
          expect(response.evidence.relationshipMappings.map((mapping) => mapping.sourceEntityId))
            .not.toContain("windchill-change-42");
          expect(response.evidence.relationshipMappings.map((mapping) => mapping.targetEntityId))
            .not.toContain("sap-movement-42");
          expect(new Set(mappings.map((mapping) => mapping.sourceEntityId)).size).toBe(exact ? 1 : 2);
        }
      }
    }

    const mismatchedAnchors = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["configit-work-item-43", "codebeamer-requirement-42"],
        sourceApplications: ["configit", "codebeamer"],
        fieldIds: ["windchill.part.identity", "configit.rule.expression", "requirement.title"],
        exactIdentifiers: ["CFG-43", "REQ-42"],
        reasonCode: "mismatched-cross-application-anchors",
      },
      undefined,
      { decisionId: "decision-path", requestId: "request-path", traceId: "trace-path" },
    );
    expect(mismatchedAnchors.evidence.relationshipMappings).toEqual([]);

    for (const failure of ["missing-edge", "unaccepted-edge"] as const) {
      const rejectedSnapshot = windchillSapRelationshipSnapshot([
        { id: "windchill-part-42", source: "windchill", kind: "part", nativeId: "WT-42", fields: [{ name: "partNumber", value: "P-42" }] },
        { id: "configit-work-item-42", source: "configit", kind: "work-item", nativeId: "CFG-42", fields: [{ name: "plmComponentReferences", value: ["P-42"] }] },
        { id: "codebeamer-requirement-42", source: "codebeamer", kind: "requirement", nativeId: "REQ-42", fields: [
          { name: "oslcTraceLinkTargetUris", value: ["https://windchill.example/part/42"] },
          { name: "title", value: "Requirement 42" },
        ] },
      ]);
      const rejectedCanonical = rejectedSnapshot.canonical;
      if (!rejectedCanonical) throw new Error("Fixture requires a canonical snapshot.");
      const configitEdge = acceptedEdges.find((edge) => edge.ruleId === "WC_PART_TO_CONFIGIT_MODEL" && edge.id.endsWith("-42"));
      const codebeamerEdge = acceptedEdges.find((edge) => edge.ruleId === "WC_PART_TO_CB_REQUIREMENT" && edge.id.endsWith("-42"));
      if (!configitEdge || !codebeamerEdge) throw new Error("Fixture requires both accepted mappings.");
      rejectedCanonical.value.universalRelationshipEvidence = failure === "missing-edge"
        ? [codebeamerEdge]
        : [configitEdge, { ...codebeamerEdge, status: "pending" as const }];
      rejectedSnapshot.acceptedEvidenceIds = failure === "missing-edge"
        ? [codebeamerEdge.id]
        : [configitEdge.id, codebeamerEdge.id];
      const rejected = await createFactualEvidenceService(async () => rejectedSnapshot).retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [],
          sourceApplications: ["configit", "codebeamer"],
          fieldIds: ["windchill.part.identity", "configit.rule.expression", "requirement.title"],
          exactIdentifiers: [],
          reasonCode: failure,
        },
        undefined,
        { decisionId: "decision-path", requestId: "request-path", traceId: "trace-path" },
      );
      expect(rejected.evidence.relationshipMappings).toEqual([]);
    }
  });

  it("resolves target-rooted SAP, Configit, and Codebeamer endpoints only through accepted universal evidence", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-42",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-42",
        fields: [
          { name: "number", value: "P-42" },
          { name: "windchillResourceUri", value: "https://windchill.example/part/42" },
        ],
      },
      {
        id: "sap-material-42",
        source: "sap",
        kind: "material",
        nativeId: "MAT-42",
        fields: [{ name: "materialNumber", value: "P-42" }],
      },
      {
        id: "configit-work-item-42",
        source: "configit",
        kind: "work-item",
        nativeId: "CFG-42",
        fields: [
          { name: "plmComponentReferences", value: ["P-42"] },
          { name: "expression", value: "Configit requested fact" },
        ],
      },
      {
        id: "codebeamer-requirement-42",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "REQ-42",
        fields: [
          { name: "oslcTraceLinkTargetUris", value: ["https://windchill.example/part/42"] },
          { name: "title", value: "Codebeamer requested fact" },
          { name: "requirementId", value: "CRS-42" },
        ],
      },
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const canonical = canonicalSnapshot.value;
    const technicalContext = {
      integrationName: "Bidirectional relationship fixture",
      protocol: "fixture",
      direction: "windchill-to-partner",
      sourceObjectType: "WTPart",
      targetObjectType: "Partner record",
      documentation: [],
    };
    canonical.universalRelationshipEvidence = [
      {
        id: "accepted-windchill-sap-42",
        ruleId: "WC_PART_TO_SAP_MATERIAL",
        status: "confirmed",
        mechanism: "governed-enterprise-identity",
        approvalBasis: "domain-owner-confirmed",
        reason: "Accepted SAP edge",
        source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.partNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
        target: { entityId: "sap-material-42", application: "sap", attributePath: "properties.materialNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
        technicalContext,
        evaluatedAt: capturedAt,
      },
      {
        id: "accepted-windchill-configit-42",
        ruleId: "WC_PART_TO_CONFIGIT_MODEL",
        status: "confirmed",
        mechanism: "configit-plm-component-reference",
        approvalBasis: "domain-owner-confirmed",
        reason: "Accepted Configit edge",
        source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.partNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
        target: { entityId: "configit-work-item-42", application: "configit", attributePath: "properties.plmComponentReferences", value: "P-42", provider: "fixture", observedAt: capturedAt },
        technicalContext,
        evaluatedAt: capturedAt,
      },
      {
        id: "accepted-windchill-codebeamer-42",
        ruleId: "WC_PART_TO_CB_REQUIREMENT",
        status: "source-explicit",
        mechanism: "codebeamer-oslc-trace-link",
        approvalBasis: "domain-owner-confirmed",
        reason: "Accepted Codebeamer edge",
        source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.windchillResourceUri", value: "https://windchill.example/part/42", provider: "fixture", observedAt: capturedAt },
        target: { entityId: "codebeamer-requirement-42", application: "codebeamer", attributePath: "properties.oslcTraceLinkTargetUris", value: "https://windchill.example/part/42", provider: "fixture", observedAt: capturedAt },
        technicalContext,
        evaluatedAt: capturedAt,
      },
    ];
    acceptedSnapshot.acceptedEvidenceIds = [
      ...acceptedSnapshot.acceptedEvidenceIds,
      "accepted-windchill-sap-42",
      "accepted-windchill-configit-42",
      "accepted-windchill-codebeamer-42",
    ];
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    for (const target of [
      {
        app: "sap",
        id: "sap-material-42",
        kind: "material",
        ruleId: "WC_SAP_PART_MATERIAL",
        fieldIds: ["sap.material.material-number"],
      },
      {
        app: "configit",
        id: "configit-work-item-42",
        kind: "work-item",
        ruleId: "WC_CONFIGIT_PART_FACT_SCOPE",
        fieldIds: ["configit.rule.expression"],
      },
      {
        app: "codebeamer",
        id: "codebeamer-requirement-42",
        kind: "requirement",
        ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
        fieldIds: ["requirement.title"],
      },
    ]) {
      const response = await service.retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [target.id],
          sourceApplications: ["windchill", target.app],
          fieldIds: ["windchill.part.identity", ...target.fieldIds],
          exactIdentifiers: [],
          reasonCode: "target-rooted-fact-resolution",
          relationshipTraversal: {
            ruleId: target.ruleId,
            sourceEntityId: target.id,
            sourceEntityType: target.kind,
            sourceApplication: target.app,
            targetApplication: "windchill",
            targetEntityType: "part",
            requestedFieldIds: target.fieldIds,
          },
        },
        undefined,
        { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
      );

      expect(response.evidence.relationshipMappings.map((mapping) =>
        [mapping.sourceEntityId, mapping.targetEntityId])).toContainEqual(
          target.app === "sap"
            ? ["windchill-part-42", "sap-material-42"]
            : target.app === "configit"
              ? ["windchill-part-42", "configit-work-item-42"]
              : ["windchill-part-42", "codebeamer-requirement-42"],
        );
      const pairMappings = target.app === "configit"
        ? response.evidence.windchillConfigitRelationshipMappings
        : target.app === "codebeamer"
          ? response.evidence.windchillCodebeamerRelationshipMappings
          : response.evidence.relationshipMappings;
      const mapping = pairMappings.find((candidate) =>
        candidate.sourceEntityId === "windchill-part-42" &&
        candidate.targetEntityId === target.id);
      expect(mapping).toMatchObject({
        sourceFieldPath: target.app === "codebeamer"
          ? "properties.windchillResourceUri"
          : "properties.partNumber",
        targetFieldPath: target.app === "sap"
          ? "properties.materialNumber"
          : target.app === "configit"
            ? "properties.plmComponentReferences"
            : "properties.oslcTraceLinkTargetUris",
        sourceValue: target.app === "codebeamer"
          ? "https://windchill.example/part/42"
          : "P-42",
        targetValue: target.app === "codebeamer"
          ? "https://windchill.example/part/42"
          : "P-42",
      });
      expect(mapping?.sourceEntityId).toBe("windchill-part-42");
      expect(mapping?.targetEntityId).toBe(target.id);
      expect(mapping?.evidenceIds.length).toBeGreaterThan(0);
      expect(mapping?.citationIds.length).toBeGreaterThan(0);
      expect(mapping?.sourceEvidenceIds.length).toBeGreaterThan(0);
      expect(mapping?.targetEvidenceIds.length).toBeGreaterThan(0);
      expect(mapping?.sourceCitationIds.length).toBeGreaterThan(0);
      expect(mapping?.targetCitationIds.length).toBeGreaterThan(0);
      expect(response.evidence.facts.some((fact) =>
        fact.sourceApplication === "windchill")).toBe(true);
    }
  });

  it("rejects reverse mappings and counterpart facts when accepted edges have invalid fields or authority", async () => {
    const pairs = [
      {
        app: "sap",
        id: "sap-material-42",
        kind: "material",
        traversalRuleId: "WC_SAP_PART_MATERIAL",
        edgeRuleId: "WC_PART_TO_SAP_MATERIAL",
        targetFields: [{ name: "materialNumber", value: "P-42" }],
        targetPath: "properties.materialNumber",
        targetValue: "P-42",
        requestedField: "sap.material.material-number",
      },
      {
        app: "configit",
        id: "configit-work-item-42",
        kind: "work-item",
        traversalRuleId: "WC_CONFIGIT_PART_FACT_SCOPE",
        edgeRuleId: "WC_PART_TO_CONFIGIT_MODEL",
        targetFields: [
          { name: "plmComponentReferences", value: ["P-42"] },
          { name: "expression", value: "Requested expression" },
        ],
        targetPath: "properties.plmComponentReferences",
        targetValue: "P-42",
        requestedField: "configit.rule.expression",
      },
      {
        app: "codebeamer",
        id: "codebeamer-requirement-42",
        kind: "requirement",
        traversalRuleId: "WC_CODEBEAMER_PART_REQUIREMENT",
        edgeRuleId: "WC_PART_TO_CB_REQUIREMENT",
        targetFields: [
          { name: "oslcTraceLinkTargetUris", value: ["https://windchill.example/part/42"] },
          { name: "title", value: "Requested title" },
        ],
        targetPath: "properties.oslcTraceLinkTargetUris",
        targetValue: "https://windchill.example/part/42",
        requestedField: "requirement.title",
      },
    ] as const;
    const failures = [
      "wrong-source-path",
      "wrong-target-path",
      "wrong-source-value",
      "wrong-target-value",
      "missing-source-field",
      "missing-target-field",
      "invalid-source-authority",
      "invalid-target-authority",
      "invalid-target-field-authority",
    ] as const;

    for (const pair of pairs) {
      for (const failure of failures) {
        const targetFields = failure === "missing-target-field"
          ? pair.targetFields.filter((field) => field.name !== pair.targetPath.split(".").pop())
          : pair.targetFields;
        const sourceFields = [
          { name: "partNumber", value: "P-42" },
          { name: "windchillResourceUri", value: "https://windchill.example/part/42" },
        ].filter((field) =>
          failure !== "missing-source-field" ||
          field.name !== (pair.app === "codebeamer" ? "windchillResourceUri" : "partNumber"));
        const acceptedSnapshot = windchillSapRelationshipSnapshot([
          {
            id: "windchill-part-42",
            source: "windchill",
            kind: "part",
            nativeId: "WT-PART-42",
            fields: sourceFields,
          },
          {
            id: pair.id,
            source: pair.app,
            kind: pair.kind,
            nativeId: `${pair.app}-42`,
            fields: targetFields,
          },
        ]);
        const canonicalSnapshot = acceptedSnapshot.canonical;
        if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
        const canonical = canonicalSnapshot.value;
        if (failure === "invalid-target-authority" || failure === "invalid-source-authority") {
          const entityId = failure === "invalid-target-authority" ? pair.id : "windchill-part-42";
          const endpoint = canonical.entities.find((entity) => entity.id === entityId);
          if (!endpoint) throw new Error("Fixture requires an endpoint entity.");
          endpoint.provenance = { ...endpoint.provenance, authority: "backend-derived" };
        }
        if (failure === "invalid-target-field-authority") {
          const target = canonical.entities.find((entity) => entity.id === pair.id);
          if (!target) throw new Error("Fixture requires a target entity.");
          const fieldName = pair.targetPath.split(".").pop() ?? "";
          const fieldCandidates = target.sourceFieldMetadata?.[fieldName];
          if (!fieldCandidates?.[0]) throw new Error("Fixture requires target field evidence.");
          fieldCandidates[0].sourceAuthority = "backend-derived";
        }
        const sourceValue = pair.app === "codebeamer"
          ? "https://windchill.example/part/42"
          : "P-42";
        const sourcePath = pair.app === "codebeamer"
          ? "properties.windchillResourceUri"
          : "properties.partNumber";
        const edge = {
          id: `accepted-${pair.app}-42`,
          ruleId: pair.edgeRuleId,
          status: pair.app === "codebeamer" ? "source-explicit" : "confirmed",
          mechanism: pair.app === "sap"
            ? "governed-enterprise-identity"
            : pair.app === "configit"
              ? "configit-plm-component-reference"
              : "codebeamer-oslc-trace-link",
          approvalBasis: "domain-owner-confirmed",
          reason: "Accepted reverse test edge",
          source: {
            entityId: "windchill-part-42",
            application: "windchill",
            attributePath: failure === "wrong-source-path" ? "properties.unapproved" : sourcePath,
            value: failure === "wrong-source-value" ? "P-INVALID" : sourceValue,
            provider: "fixture",
            observedAt: capturedAt,
          },
          target: {
            entityId: pair.id,
            application: pair.app,
            attributePath: failure === "wrong-target-path" ? "properties.unapproved" : pair.targetPath,
            value: failure === "wrong-target-value" ? "P-INVALID" : pair.targetValue,
            provider: "fixture",
            observedAt: capturedAt,
          },
          technicalContext: {
            integrationName: "Reverse relationship fixture",
            protocol: "fixture",
            direction: "windchill-to-partner",
            sourceObjectType: "WTPart",
            targetObjectType: "Partner record",
            documentation: [],
          },
          evaluatedAt: capturedAt,
        };
        canonical.universalRelationshipEvidence = [edge] as typeof canonical.universalRelationshipEvidence;
        acceptedSnapshot.acceptedEvidenceIds = [...acceptedSnapshot.acceptedEvidenceIds, edge.id];
        const response = await createFactualEvidenceService(async () => acceptedSnapshot).retrieveFacts(
          String(investigationId),
          {
            requested: true,
            linkedEntityIds: [pair.id],
            sourceApplications: ["windchill", pair.app],
            fieldIds: ["windchill.part.identity", pair.requestedField],
            exactIdentifiers: [],
            reasonCode: `invalid-reverse-edge-${failure}`,
            relationshipTraversal: {
              ruleId: pair.traversalRuleId,
              sourceEntityId: pair.id,
              sourceEntityType: pair.kind,
              sourceApplication: pair.app,
              targetApplication: "windchill",
              targetEntityType: "part",
              requestedFieldIds: [pair.requestedField],
            },
          },
          undefined,
          { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
        );

        expect(pair.app === "configit"
          ? response.evidence.windchillConfigitRelationshipMappings
          : pair.app === "codebeamer"
            ? response.evidence.windchillCodebeamerRelationshipMappings
            : response.evidence.relationshipMappings).toEqual([]);
        expect(response.evidence.facts).toEqual([]);
      }
    }
  });

  it("uses trimmed but case-sensitive values for reverse field matching", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      { id: "windchill-part-42", source: "windchill", kind: "part", nativeId: "WT-42", fields: [{ name: "partNumber", value: "P-42" }] },
      { id: "sap-material-42", source: "sap", kind: "material", nativeId: "MAT-42", fields: [{ name: "materialNumber", value: "P-42" }] },
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    const edge = {
      id: "accepted-windchill-sap-42",
      ruleId: "WC_PART_TO_SAP_MATERIAL",
      status: "confirmed",
      mechanism: "governed-enterprise-identity",
      approvalBasis: "domain-owner-confirmed",
      reason: "Accepted SAP edge",
      source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.partNumber", value: " P-42 ", provider: "fixture", observedAt: capturedAt },
      target: { entityId: "sap-material-42", application: "sap", attributePath: "properties.materialNumber", value: "P-42\t", provider: "fixture", observedAt: capturedAt },
      technicalContext: { integrationName: "fixture", protocol: "fixture", direction: "windchill-to-sap", sourceObjectType: "WTPart", targetObjectType: "Material", documentation: [] },
      evaluatedAt: capturedAt,
    };
    canonicalSnapshot.value.universalRelationshipEvidence = [edge];
    acceptedSnapshot.acceptedEvidenceIds = [...acceptedSnapshot.acceptedEvidenceIds, edge.id];
    const service = createFactualEvidenceService(async () => acceptedSnapshot);
    const plan: FactEvidencePlan = {
      requested: true,
      linkedEntityIds: ["sap-material-42"],
      sourceApplications: ["windchill", "sap"],
      fieldIds: ["windchill.part.identity", "sap.material.material-number"],
      exactIdentifiers: [],
      reasonCode: "trimmed-exact-reverse-values",
      relationshipTraversal: {
        ruleId: "WC_SAP_PART_MATERIAL",
        sourceEntityId: "sap-material-42",
        sourceEntityType: "material",
        sourceApplication: "sap",
        targetApplication: "windchill",
        targetEntityType: "part",
        requestedFieldIds: ["windchill.part.identity", "sap.material.material-number"],
      },
    };
    const accepted = await service.retrieveFacts(
      String(investigationId),
      plan,
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(accepted.evidence.relationshipMappings).toHaveLength(1);
    expect(accepted.evidence.relationshipMappings[0]).toMatchObject({
      sourceValue: " P-42 ",
      targetValue: "P-42\t",
    });

    canonicalSnapshot.value.universalRelationshipEvidence = [{
      ...edge,
      source: { ...edge.source, value: "p-42" },
    }];
    const rejected = await service.retrieveFacts(
      String(investigationId),
      plan,
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );
    expect(rejected.evidence.relationshipMappings).toEqual([]);
    expect(rejected.evidence.facts).toEqual([]);
  });

  it("does not select reverse edges when the query traversal rule or entity kind conflicts with its application", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      { id: "windchill-part-42", source: "windchill", kind: "part", nativeId: "WT-42", fields: [{ name: "partNumber", value: "P-42" }] },
      { id: "sap-material-42", source: "sap", kind: "material", nativeId: "MAT-42", fields: [{ name: "materialNumber", value: "P-42" }] },
    ]);
    const canonicalSnapshot = acceptedSnapshot.canonical;
    if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
    canonicalSnapshot.value.universalRelationshipEvidence = [{
      id: "accepted-windchill-sap-42",
      ruleId: "WC_PART_TO_SAP_MATERIAL",
      status: "confirmed",
      mechanism: "governed-enterprise-identity",
      approvalBasis: "domain-owner-confirmed",
      reason: "Accepted SAP edge",
      source: { entityId: "windchill-part-42", application: "windchill", attributePath: "properties.partNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
      target: { entityId: "sap-material-42", application: "sap", attributePath: "properties.materialNumber", value: "P-42", provider: "fixture", observedAt: capturedAt },
      technicalContext: { integrationName: "fixture", protocol: "fixture", direction: "windchill-to-sap", sourceObjectType: "WTPart", targetObjectType: "Material", documentation: [] },
      evaluatedAt: capturedAt,
    }];
    acceptedSnapshot.acceptedEvidenceIds = [...acceptedSnapshot.acceptedEvidenceIds, "accepted-windchill-sap-42"];
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    for (const mismatch of [
      { ruleId: "WC_CONFIGIT_PART_FACT_SCOPE", sourceEntityType: "material" },
      { ruleId: "WC_SAP_PART_MATERIAL", sourceEntityType: "work-item" },
    ]) {
      const response = await service.retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: ["sap-material-42"],
          sourceApplications: ["windchill", "sap"],
          fieldIds: ["windchill.part.identity", "sap.material.material-number"],
          exactIdentifiers: [],
          reasonCode: "mismatched-reverse-pair-plan",
          relationshipTraversal: {
            ruleId: mismatch.ruleId,
            sourceEntityId: "sap-material-42",
            sourceEntityType: mismatch.sourceEntityType,
            sourceApplication: "sap",
            targetApplication: "windchill",
            targetEntityType: "part",
            requestedFieldIds: ["sap.material.material-number"],
          },
        },
        undefined,
        { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
      );
      expect(response.evidence.relationshipMappings).toEqual([]);
      expect(response.evidence.facts).toEqual([]);
    }
  });

  it("requires the approved reverse rule and entity kind for Configit and Codebeamer traversal plans", async () => {
    const pairs = [
      {
        app: "configit",
        id: "configit-work-item-42",
        kind: "work-item",
        ruleId: "WC_CONFIGIT_PART_FACT_SCOPE",
        edgeRuleId: "WC_PART_TO_CONFIGIT_MODEL",
        targetFields: [{ name: "plmComponentReferences", value: ["P-42"] }],
        targetPath: "properties.plmComponentReferences",
        targetValue: "P-42",
        sourcePath: "properties.partNumber",
        sourceValue: "P-42",
        mechanism: "configit-plm-component-reference",
        requestedField: "configit.rule.expression",
      },
      {
        app: "codebeamer",
        id: "codebeamer-requirement-42",
        kind: "requirement",
        ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
        edgeRuleId: "WC_PART_TO_CB_REQUIREMENT",
        targetFields: [{
          name: "oslcTraceLinkTargetUris",
          value: ["https://windchill.example/part/42"],
        }],
        targetPath: "properties.oslcTraceLinkTargetUris",
        targetValue: "https://windchill.example/part/42",
        sourcePath: "properties.windchillResourceUri",
        sourceValue: "https://windchill.example/part/42",
        mechanism: "codebeamer-oslc-trace-link",
        requestedField: "requirement.title",
      },
    ] as const;
    for (const pair of pairs) {
      const acceptedSnapshot = windchillSapRelationshipSnapshot([
        {
          id: "windchill-part-42",
          source: "windchill",
          kind: "part",
          nativeId: "WT-PART-42",
          fields: [
            { name: "partNumber", value: "P-42" },
            { name: "windchillResourceUri", value: "https://windchill.example/part/42" },
          ],
        },
        {
          id: pair.id,
          source: pair.app,
          kind: pair.kind,
          nativeId: `${pair.app}-42`,
          fields: pair.targetFields,
        },
      ]);
      const canonicalSnapshot = acceptedSnapshot.canonical;
      if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
      const edge = {
        id: `accepted-${pair.app}-42`,
        ruleId: pair.edgeRuleId,
        status: pair.app === "codebeamer" ? "source-explicit" : "confirmed",
        mechanism: pair.mechanism,
        approvalBasis: "domain-owner-confirmed",
        reason: "Accepted reverse pair edge",
        source: {
          entityId: "windchill-part-42",
          application: "windchill",
          attributePath: pair.sourcePath,
          value: pair.sourceValue,
          provider: "fixture",
          observedAt: capturedAt,
        },
        target: {
          entityId: pair.id,
          application: pair.app,
          attributePath: pair.targetPath,
          value: pair.targetValue,
          provider: "fixture",
          observedAt: capturedAt,
        },
        technicalContext: {
          integrationName: "Reverse pair fixture",
          protocol: "fixture",
          direction: "windchill-to-partner",
          sourceObjectType: "WTPart",
          targetObjectType: "Partner record",
          documentation: [],
        },
        evaluatedAt: capturedAt,
      };
      canonicalSnapshot.value.universalRelationshipEvidence = [edge] as typeof canonicalSnapshot.value.universalRelationshipEvidence;
      acceptedSnapshot.acceptedEvidenceIds = [...acceptedSnapshot.acceptedEvidenceIds, edge.id];

      for (const mismatch of [
        { ruleId: "WC_SAP_PART_MATERIAL", sourceEntityType: pair.kind },
        { ruleId: pair.ruleId, sourceEntityType: pair.app === "configit" ? "requirement" : "work-item" },
      ]) {
        const response = await createFactualEvidenceService(async () => acceptedSnapshot).retrieveFacts(
          String(investigationId),
          {
            requested: true,
            linkedEntityIds: [pair.id],
            sourceApplications: ["windchill", pair.app],
            fieldIds: ["windchill.part.identity", pair.requestedField],
            exactIdentifiers: [],
            reasonCode: "mismatched-reverse-pair-plan",
            relationshipTraversal: {
              ruleId: mismatch.ruleId,
              sourceEntityId: pair.id,
              sourceEntityType: mismatch.sourceEntityType,
              sourceApplication: pair.app,
              targetApplication: "windchill",
              targetEntityType: "part",
              requestedFieldIds: [pair.requestedField],
            },
          },
          undefined,
          { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
        );
        expect(pair.app === "configit"
          ? response.evidence.windchillConfigitRelationshipMappings
          : response.evidence.windchillCodebeamerRelationshipMappings).toEqual([]);
        expect(response.evidence.facts).toEqual([]);
      }
    }
  });

  it("marks Configit and Codebeamer reverse results ambiguous when multiple Parts have accepted evidence", async () => {
    for (const pair of [
      {
        app: "configit",
        id: "configit-work-item-42",
        kind: "work-item",
        ruleId: "WC_CONFIGIT_PART_FACT_SCOPE",
        edgeRuleId: "WC_PART_TO_CONFIGIT_MODEL",
        targetFields: [{ name: "plmComponentReferences", value: ["P-A", "P-B"] }],
        targetPath: "properties.plmComponentReferences",
        values: ["P-A", "P-B"],
      },
      {
        app: "codebeamer",
        id: "codebeamer-requirement-42",
        kind: "requirement",
        ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
        edgeRuleId: "WC_PART_TO_CB_REQUIREMENT",
        targetFields: [{
          name: "oslcTraceLinkTargetUris",
          value: ["https://windchill.example/part/A", "https://windchill.example/part/B"],
        }],
        targetPath: "properties.oslcTraceLinkTargetUris",
        values: ["https://windchill.example/part/A", "https://windchill.example/part/B"],
      },
    ] as const) {
      const acceptedSnapshot = windchillSapRelationshipSnapshot([
        { id: "windchill-part-a", source: "windchill", kind: "part", nativeId: "WT-A", fields: [{ name: "partNumber", value: "P-A" }, { name: "windchillResourceUri", value: "https://windchill.example/part/A" }] },
        { id: "windchill-part-b", source: "windchill", kind: "part", nativeId: "WT-B", fields: [{ name: "partNumber", value: "P-B" }, { name: "windchillResourceUri", value: "https://windchill.example/part/B" }] },
        { id: pair.id, source: pair.app, kind: pair.kind, nativeId: "PARTNER-42", fields: pair.targetFields },
      ]);
      const canonicalSnapshot = acceptedSnapshot.canonical;
      if (!canonicalSnapshot) throw new Error("Fixture requires a canonical snapshot.");
      canonicalSnapshot.value.universalRelationshipEvidence = pair.values.map((value, index) => ({
        id: `accepted-${pair.app}-${index}`,
        ruleId: pair.edgeRuleId,
        status: pair.app === "codebeamer" ? "source-explicit" : "confirmed",
        mechanism: pair.app === "codebeamer"
          ? "codebeamer-oslc-trace-link"
          : "configit-plm-component-reference",
        approvalBasis: "domain-owner-confirmed",
        reason: "Accepted ambiguous reverse edge",
        source: {
          entityId: index === 0 ? "windchill-part-a" : "windchill-part-b",
          application: "windchill",
          attributePath: pair.app === "codebeamer"
            ? "properties.windchillResourceUri"
            : "properties.partNumber",
          value: value,
          provider: "fixture",
          observedAt: capturedAt,
        },
        target: {
          entityId: pair.id,
          application: pair.app,
          attributePath: pair.targetPath,
          value,
          provider: "fixture",
          observedAt: capturedAt,
        },
        technicalContext: { integrationName: "fixture", protocol: "fixture", direction: "windchill-to-partner", sourceObjectType: "WTPart", targetObjectType: "Partner record", documentation: [] },
        evaluatedAt: capturedAt,
      }));
      acceptedSnapshot.acceptedEvidenceIds = [
        ...acceptedSnapshot.acceptedEvidenceIds,
        ...canonicalSnapshot.value.universalRelationshipEvidence.map((edge) => edge.id),
      ];
      const response = await createFactualEvidenceService(async () => acceptedSnapshot).retrieveFacts(
        String(investigationId),
        {
          requested: true,
          linkedEntityIds: [pair.id],
          sourceApplications: ["windchill", pair.app],
          fieldIds: ["windchill.part.identity", "requirement.title", "configit.rule.expression"],
          exactIdentifiers: [],
          reasonCode: "ambiguous-reverse-pair",
          relationshipTraversal: {
            ruleId: pair.ruleId,
            sourceEntityId: pair.id,
            sourceEntityType: pair.kind,
            sourceApplication: pair.app,
            targetApplication: "windchill",
            targetEntityType: "part",
            requestedFieldIds: ["requirement.title", "configit.rule.expression"],
          },
        },
        undefined,
        { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
      );
      const mappings = pair.app === "configit"
        ? response.evidence.windchillConfigitRelationshipMappings
        : response.evidence.windchillCodebeamerRelationshipMappings;
      const resolution = pair.app === "configit"
        ? response.evidence.windchillConfigitRelationshipResolution
        : response.evidence.windchillCodebeamerRelationshipResolution;
      expect(mappings.map((mapping) => mapping.sourceEntityId).sort())
        .toEqual(["windchill-part-a", "windchill-part-b"]);
      expect(resolution.resolutionState).toBe("ambiguous");
    }
  });

  it("retrieves all supplied Codebeamer Requirement facts for a selected WC Part without URI matching", async () => {
    const uri = "https://windchill.example/part?id=42";
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-42",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-42",
        fields: [{ name: "windchillResourceUri", value: uri }],
      },
      {
        id: "codebeamer-requirement-501",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "501",
        fields: [
          { name: "oslcTraceLinkTargetUris", value: [uri] },
          { name: "title", value: "First requirement" },
        ],
      },
      {
        id: "codebeamer-requirement-502",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "502",
        fields: [
          { name: "externalReferences", value: [uri] },
          { name: "title", value: "Second requirement" },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-42"],
        sourceApplications: ["windchill", "codebeamer"],
        fieldIds: [
          "windchill.part.identity",
          "codebeamer.requirement.requirement-id",
          "requirement.native-id",
          "requirement.title",
        ],
        exactIdentifiers: [],
        reasonCode: "part-governed-requirements",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual([
      "codebeamer-requirement-501",
      "codebeamer-requirement-502",
    ]);
    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual([
      "First requirement",
      "Second requirement",
    ]);
    expect(response.evidence.windchillCodebeamerRelationshipMappings).toEqual([]);
    expect(response.evidence.windchillCodebeamerRelationshipResolution).toMatchObject({
      resolutionState: "assumed",
      targetEntityIds: [
        "codebeamer-requirement-501",
        "codebeamer-requirement-502",
      ],
    });
  });

  it("preserves Codebeamer candidate facts when a Windchill selector has no resolved relationship", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-3874",
        source: "windchill",
        kind: "part",
        nativeId: "OR:wt.part.WTPart:3874",
        fields: [{ name: "number", value: "0000003874" }],
      },
      {
        id: "codebeamer-requirement-501",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "501",
        fields: [
          { name: "requirementId", value: "CRS-501" },
          { name: "title", value: "First requirement" },
        ],
      },
      {
        id: "codebeamer-requirement-502",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "502",
        fields: [
          { name: "requirementId", value: "CRS-502" },
          { name: "title", value: "Second requirement" },
        ],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "codebeamer"],
        fieldIds: [
          "windchill.part.identity",
          "codebeamer.requirement.requirement-id",
          "requirement.native-id",
          "requirement.title",
        ],
        exactIdentifiers: [],
        reasonCode: "windchill-selector-assumed-codebeamer-candidate-scope",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts.map((fact) => fact.sourceEntityId)).toEqual(expect.arrayContaining([
      "codebeamer-requirement-501",
      "codebeamer-requirement-502",
    ]));
    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual(expect.arrayContaining([
      "CRS-501",
      "First requirement",
      "CRS-502",
      "Second requirement",
    ]));
    expect(response.evidence.windchillCodebeamerRelationshipMappings).toEqual([]);
    expect(response.evidence.windchillCodebeamerRelationshipResolution.resolutionState)
      .not.toBe("resolved");
  });

  it("does not expand Codebeamer candidates for unrelated dual-application fields", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-42",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-42",
        fields: [{ name: "number", value: "PART-42" }],
      },
      {
        id: "codebeamer-requirement-501",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "501",
        fields: [{ name: "priority", value: "High" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-42"],
        sourceApplications: ["windchill", "codebeamer"],
        fieldIds: ["windchill.part.number", "codebeamer.requirement.priority"],
        exactIdentifiers: [],
        reasonCode: "independent-cross-application-fields",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).not.toContainEqual(
      expect.objectContaining({ sourceApplication: "codebeamer" }),
    );
    expect(response.evidence.windchillCodebeamerRelationshipResolution.resolutionState)
      .toBe("not-applicable");
  });

  it("retains Codebeamer and Configit facts alongside SAP relationship facts", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-occurrence-3874",
        source: "windchill",
        kind: "part-occurrence",
        nativeId: "0000003874/0000003874#0",
        fields: [
          { name: "Part ID", value: "OR:wt.part.WTPart:1717121" },
          { name: "partNumber", value: "P-100" },
        ],
      },
      {
        id: "codebeamer-requirement-501",
        source: "codebeamer",
        kind: "requirement",
        nativeId: "501",
        fields: [
          { name: "requirementId", value: "CRS-501" },
          { name: "status", value: "New" },
          { name: "title", value: "First requirement" },
        ],
      },
      {
        id: "configit-rule-3874",
        source: "configit",
        kind: "configuration-rule",
        nativeId: "0000003874",
        fields: [{ name: "expression", value: "rule expression from Configit" }],
      },
      {
        id: "sap-material-77",
        source: "sap",
        kind: "source-representation",
        nativeId: "MAT-77",
        fields: [{ name: "materialNumber", value: "P-100" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-occurrence-3874"],
        sourceApplications: ["windchill", "codebeamer", "configit", "sap"],
        fieldIds: [
          "windchill.part.identity",
          "codebeamer.requirement.requirement-id",
          "requirement.status",
          "requirement.title",
          "configit.rule.expression",
          "sap.material.material-number",
        ],
        exactIdentifiers: ["OR:wt.part.WTPart:1717121"],
        reasonCode: "all-application-part-facts",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).toEqual(expect.arrayContaining([
      expect.objectContaining({
        sourceApplication: "codebeamer",
        exactSourceValue: "CRS-501",
      }),
      expect.objectContaining({
        sourceApplication: "configit",
        exactSourceValue: "rule expression from Configit",
      }),
      expect.objectContaining({
        sourceApplication: "sap",
        exactSourceValue: "P-100",
      }),
    ]));
  });

  it("retrieves requested Configit facts for all candidates selected by an exact Windchill part number", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-3874",
        source: "windchill",
        kind: "part",
        nativeId: "OR:wt.part.WTPart:3874",
        fields: [{ name: "number", value: "0000003874" }],
      },
      {
        id: "configit-rule-3874",
        source: "configit",
        kind: "configuration-rule",
        nativeId: "0000003874",
        fields: [
          { name: "expression", value: "rule expression from first candidate" },
          { name: "code", value: "RULE-1" },
        ],
      },
      {
        id: "configit-rule-2",
        source: "configit",
        kind: "configuration-rule",
        nativeId: "RULE-2",
        fields: [{ name: "expression", value: "rule expression from second candidate" }],
      },
      {
        id: "configit-unsupported",
        source: "configit",
        kind: "unsupported-record",
        nativeId: "UNSUPPORTED-1",
        fields: [{ name: "expression", value: "not a supported candidate" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: [],
        sourceApplications: ["windchill", "configit"],
        fieldIds: [
          "windchill.part.identity",
          "configit.rule.expression",
          "configit.rule.identity",
        ],
        exactIdentifiers: ["0000003874"],
        reasonCode: "windchill-configit-part-field-scope",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.windchillConfigitRelationshipMappings).toEqual([]);
    expect(response.evidence.windchillConfigitRelationshipResolution).toMatchObject({
      resolutionState: "assumed",
      targetEntityIds: ["configit-rule-2", "configit-rule-3874"],
      candidateEntityIds: ["configit-rule-2", "configit-rule-3874"],
    });
    const configitFacts = response.evidence.facts
      .filter((fact) => fact.sourceApplication === "configit")
      .map((fact) => [fact.sourceEntityId, fact.fieldId, fact.exactSourceValue]);
    expect(configitFacts).toHaveLength(3);
    expect(configitFacts).toEqual(expect.arrayContaining([
      ["configit-rule-3874", "configit.rule.expression", "rule expression from first candidate"],
      ["configit-rule-2", "configit.rule.expression", "rule expression from second candidate"],
      ["configit-rule-3874", "configit.rule.identity", "RULE-1"],
    ]));
  });

  it("does not equate raw product-view and SAP material-type values", async () => {
    const acceptedSnapshot = windchillSapRelationshipSnapshot([
      {
        id: "windchill-part-1",
        source: "windchill",
        kind: "part",
        nativeId: "WT-PART-1",
        fields: [{ name: "productView", value: "FERT" }],
      },
      {
        id: "sap-material-1",
        source: "sap",
        kind: "material",
        nativeId: "MAT-1",
        fields: [{ name: "materialType", value: "FERT" }],
      },
    ]);
    const service = createFactualEvidenceService(async () => acceptedSnapshot);

    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["windchill-part-1"],
        sourceApplications: ["windchill", "sap"],
        fieldIds: ["metadata.sap.material.materialType"],
        exactIdentifiers: [],
        reasonCode: "material-type-taxonomy",
      },
      undefined,
      { decisionId: "decision-42", requestId: "request-42", traceId: "trace-42" },
    );

    expect(response.evidence.facts).toEqual([]);
    expect(response.evidence.relationshipMappings).toEqual([]);
    expect(response.evidence.relationshipResolution).toMatchObject({
      resolutionState: "unresolved",
      candidateEntityIds: [],
    });
  });

  it("retrieves change notice and task facts through the selected part representation", async () => {
    const input = windchillSnapshot();
    const published = input.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");
    const temporal = { assembledAt, capturedAt, freshness: "current" as const };
    const noticeEntity: IntelligenceEntity = {
      id: "windchill:change-notice:or-wt-change2-wtchangeorder2-1715108",
      kind: "change-notice",
      displayName: "Change Notice 00042",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      sourceFieldMetadata: {
        number: [{
          sourceValue: "00042",
          sourceFieldName: "number",
          candidateId: "change-number",
          sourceProvenance: {
            source: "windchill",
            provider: "windchill-fixture",
            nativeId: "OR:wt.change2.WTChangeOrder2:1715108",
            authority: "source-authoritative",
            observedAt: capturedAt,
          },
          sourceAuthority: "source-authoritative",
          observedAt: capturedAt,
          freshness: "current",
          citationIds: ["evidence-change-number"],
        }],
        status: [{
          sourceValue: "Implementation",
          sourceFieldName: "status",
          candidateId: "change-status",
          sourceProvenance: {
            source: "windchill",
            provider: "windchill-fixture",
            nativeId: "OR:wt.change2.WTChangeOrder2:1715108",
            authority: "source-authoritative",
            observedAt: capturedAt,
          },
          sourceAuthority: "source-authoritative",
          observedAt: capturedAt,
          freshness: "current",
          citationIds: ["evidence-change-status"],
        }],
        description: [{
          sourceValue: "ECN for Orch Platform",
          sourceFieldName: "description",
          candidateId: "change-description",
          sourceProvenance: {
            source: "windchill",
            provider: "windchill-fixture",
            nativeId: "OR:wt.change2.WTChangeOrder2:1715108",
            authority: "source-authoritative",
            observedAt: capturedAt,
          },
          sourceAuthority: "source-authoritative",
          observedAt: capturedAt,
          freshness: "current",
          citationIds: ["evidence-change-description"],
        }],
      },
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "OR:wt.change2.WTChangeOrder2:1715108",
        authority: "source-authoritative",
        observedAt: capturedAt,
      },
      temporal,
    };
    const taskEntity: IntelligenceEntity = {
      id: "windchill:change-task:or-wt-change2-wtchangeactivity2-1715126",
      kind: "change-task",
      displayName: "Change Task 1715126",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      sourceFieldMetadata: {
        number: [{
          sourceValue: "1715126",
          sourceFieldName: "number",
          candidateId: "task-number",
          sourceProvenance: {
            source: "windchill",
            provider: "windchill-fixture",
            nativeId: "OR:wt.change2.WTChangeActivity2:1715126",
            authority: "source-authoritative",
            observedAt: capturedAt,
          },
          sourceAuthority: "source-authoritative",
          observedAt: capturedAt,
          freshness: "current",
          citationIds: ["evidence-task-number"],
        }],
      },
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "OR:wt.change2.WTChangeActivity2:1715126",
        authority: "source-authoritative",
        observedAt: capturedAt,
      },
      temporal,
    };
    const partEntity: IntelligenceEntity = {
      id: "windchill:part:or-wt-part-wtpart-1717121",
      kind: "part",
      displayName: "WTPart 1717121",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "OR:wt.part.WTPart:1717121",
        authority: "source-authoritative",
        observedAt: capturedAt,
      },
      temporal,
    };
    const occurrenceEntity: IntelligenceEntity = {
      id: "windchill:occurrence:0000003874",
      kind: "occurrence",
      displayName: "Occurrence 0000003874",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      provenance: {
        source: "windchill",
        provider: "windchill-fixture",
        nativeId: "0000003874#0",
        authority: "source-authoritative",
        observedAt: capturedAt,
      },
      temporal,
    };
    const relationship = (
      id: string,
      kind: string,
      sourceEntityId: string,
      targetEntityId: string,
    ): IntelligenceRelationship => ({
      id,
      kind,
      family: kind,
      sourceEntityId,
      targetEntityId,
      assertion: "fact",
      evidenceIds: [],
      properties: {},
      provenance: noticeEntity.provenance,
      temporal,
    });
    const evidence = (id: string, entityId: string, fieldId: string, fieldName: string, summary: string) =>
      ({
        id,
        kind: "source-field",
        summary,
        source: "windchill",
        fieldId,
        sourceFieldName: fieldName,
        provenance: {
          source: "windchill",
          provider: "windchill-fixture",
          nativeId: entityId,
          artifactReference: entityId,
          authority: "source-authoritative",
          observedAt: capturedAt,
        },
        temporal,
      }) as EngineeringIntelligenceInvestigationV1["evidence"][number];
    const changed = ensureInvestigationKnowledgeGraph({
      ...input,
      canonical: {
        ...published,
        value: {
          ...published.value,
          entities: [partEntity, occurrenceEntity, noticeEntity, taskEntity],
          relationships: [
            relationship("part-represented-by-occurrence", "represented-by", partEntity.id, occurrenceEntity.id),
            relationship("occurrence-affected-by-notice", "affected-by", occurrenceEntity.id, noticeEntity.id),
            relationship("notice-implements-task", "implements", noticeEntity.id, taskEntity.id),
          ],
          evidence: [
            evidence("evidence-change-number", "OR:wt.change2.WTChangeOrder2:1715108", "windchill.change-notice.number", "number", "number 00042"),
            evidence("evidence-change-status", "OR:wt.change2.WTChangeOrder2:1715108", "windchill.change-notice.status", "status", "Implementation"),
            evidence("evidence-change-description", "OR:wt.change2.WTChangeOrder2:1715108", "windchill.change-notice.description", "description", "ECN for Orch Platform"),
            evidence("evidence-task-number", "OR:wt.change2.WTChangeActivity2:1715126", "windchill.change-task.number", "number", "task 1715126"),
          ],
        },
      },
      acceptedEvidenceIds: [
        "evidence-change-number",
        "evidence-change-status",
        "evidence-change-description",
        "evidence-task-number",
      ],
    });

    const facts = projectStructuredFacts(changed).facts;
    expect(facts).toEqual(expect.arrayContaining([
      expect.objectContaining({ fieldId: "windchill.change-notice.number", exactSourceValue: "00042", sourceNativeId: "OR:wt.change2.WTChangeOrder2:1715108" }),
      expect.objectContaining({ fieldId: "windchill.change-notice.status", exactSourceValue: "Implementation", sourceNativeId: "OR:wt.change2.WTChangeOrder2:1715108" }),
      expect.objectContaining({ fieldId: "windchill.change-notice.description", exactSourceValue: "ECN for Orch Platform", sourceNativeId: "OR:wt.change2.WTChangeOrder2:1715108" }),
      expect.objectContaining({ fieldId: "windchill.change-task.number", exactSourceValue: "1715126", sourceNativeId: "OR:wt.change2.WTChangeActivity2:1715126" }),
    ]));

    const service = createFactualEvidenceService(async () => changed);
    const response = await service.retrieveFacts(
      String(investigationId),
      {
        requested: true,
        linkedEntityIds: ["OR:wt.part.WTPart:1717121"],
        sourceApplications: ["windchill"],
        fieldIds: [
          "windchill.change-notice.number",
          "windchill.change-notice.status",
          "windchill.change-notice.description",
          "windchill.change-task.number",
        ],
        exactIdentifiers: [],
        reasonCode: "part-change-activity",
      },
      undefined,
      { decisionId: "decision-change", requestId: "request-change", traceId: "trace-change" },
    );

    expect(response.evidence.facts.map((fact) => fact.exactSourceValue)).toEqual(
      expect.arrayContaining(["00042", "Implementation", "ECN for Orch Platform", "1715126"]),
    );
    expect(response.evidence.relationshipTraversals.map((traversal) => traversal.relationshipType))
      .toEqual(expect.arrayContaining(["represented-by", "affected-by", "implements"]));
  });

  it("projects registered facts from the accepted Steering snapshot attribute shape", () => {
    type SteeringNode = {
      id: string;
      label: string;
      source?: string;
      kind?: string;
      nativeIdentifier?: string;
      attributes?: Record<string, unknown>;
      children?: SteeringNode[];
    };
    const steering = steeringSnapshot as unknown as {
      subject: { domains: { children?: SteeringNode[] }[] };
    };
    const nodes: SteeringNode[] = [];
    const visit = (node: SteeringNode) => {
      nodes.push(node);
      node.children?.forEach(visit);
    };
    steering.subject.domains.forEach((domain) => domain.children?.forEach(visit));
    const changeNodes = nodes.filter((node) =>
      node.source === "windchill" &&
      (node.kind === "change-notice" || node.kind === "change-task") &&
      node.nativeIdentifier &&
      node.attributes,
    );
    const entities: IntelligenceEntity[] = changeNodes.map((node) => {
      const provenance: EngineeringProvenance = {
        source: "windchill",
        provider: "steering-snapshot",
        nativeId: node.nativeIdentifier!,
        artifactReference: node.id,
        observedAt: capturedAt,
        authority: "source-authoritative",
      };
      return {
        id: node.id,
        kind: node.kind!,
        displayName: node.label,
        identityQuality: "native",
        assertion: "fact",
        properties: {
          attributes: {
            type: "structured",
            sourceValue: node.attributes,
          },
        },
        provenance,
        temporal: { assembledAt, capturedAt, freshness: "current" },
      };
    });
    const notice = changeNodes.find((node) => node.kind === "change-notice");
    const task = changeNodes.find((node) =>
      node.kind === "change-task" &&
      node.nativeIdentifier === "OR:wt.change2.WTChangeActivity2:1715126");
    if (!notice?.nativeIdentifier || !task?.nativeIdentifier) {
      throw new Error("Steering fixture must contain its accepted change notice and task.");
    }
    const sourceFieldEvidence = (
      id: string,
      node: SteeringNode,
      fieldName: string,
      recordKind: string,
      summary: string,
    ) => ({
      id,
      kind: "source-field" as const,
      summary,
      source: "windchill" as const,
      fieldId: `metadata.windchill.${recordKind}.${fieldName}`,
      sourceFieldName: fieldName,
      provenance: {
        source: "windchill" as const,
        provider: "steering-snapshot",
        nativeId: node.nativeIdentifier!,
        artifactReference: node.id,
        authority: "source-authoritative" as const,
        observedAt: capturedAt,
      },
      temporal: { assembledAt, capturedAt, freshness: "current" as const },
    });
    const input = windchillSnapshot();
    const published = input.canonical;
    if (!published) throw new Error("Fixture requires a canonical snapshot.");
    const numberEvidenceId = "steering-change-number-evidence";
    const statusEvidenceId = "steering-change-task-status-evidence";
    const changed: InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> = {
      ...input,
      canonical: {
        ...published,
        value: {
          ...published.value,
          entities,
          relationships: [],
          evidence: [
            sourceFieldEvidence(
              numberEvidenceId,
              notice,
              "number",
              "change-notice",
              "00042",
            ),
            sourceFieldEvidence(
              statusEvidenceId,
              task,
              "status",
              "change-task",
              "Implementation",
            ),
          ],
        },
      },
      acceptedEvidenceIds: [numberEvidenceId, statusEvidenceId],
    };

    const batch = projectStructuredFacts(changed);
    const factFor = (entityId: string, fieldId: string) =>
      batch.facts.find((fact) =>
        fact.sourceEntityId === entityId && fact.fieldId === fieldId);
    expect(factFor(notice.id, "windchill.change-notice.number")).toEqual(
      expect.objectContaining({
        exactSourceValue: "00042",
        sourceNativeId: notice.nativeIdentifier,
        canonicalEntityKind: "change-notice",
        evidenceIds: expect.arrayContaining([numberEvidenceId]),
        citationIds: expect.arrayContaining([numberEvidenceId]),
      }),
    );
    expect(factFor(notice.id, "windchill.change-notice.status")?.exactSourceValue).toBe(
      "Implementation",
    );
    expect(factFor(notice.id, "windchill.change-notice.description")?.exactSourceValue).toBe(
      "ECN for Orch Platform",
    );
    expect(factFor(notice.id, "windchill.change-notice.affected-parts")?.exactSourceValue).toBe(1);
    expect(factFor(notice.id, "windchill.change-notice.created-on")?.exactSourceValue).toBe(
      "2026-09-24T12:13:26+05:30",
    );
    expect(factFor(task.id, "windchill.change-task.status")).toEqual(
      expect.objectContaining({
        exactSourceValue: "Implementation",
        sourceNativeId: task.nativeIdentifier,
        canonicalEntityKind: "change-task",
        evidenceIds: expect.arrayContaining([statusEvidenceId]),
        citationIds: expect.arrayContaining([statusEvidenceId]),
      }),
    );
    expect(factFor(task.id, "windchill.change-task.number")?.exactSourceValue).toBe("00136");
    expect(batch.facts).toEqual(expect.arrayContaining([
      expect.objectContaining({
        sourceEntityId: "windchill:part-revision:or-wt-part-wtpart-1715068:a-1",
        fieldId: "windchill.change-task.revision",
        exactSourceValue: "A",
        sourceNativeId: "OR:wt.part.WTPart:1715068",
        canonicalEntityKind: "change-task",
      }),
      expect.objectContaining({
        sourceEntityId: "windchill:part-revision:or-wt-part-wtpart-1715068:a-1",
        fieldId: "windchill.change-task.version",
        exactSourceValue: "A.1",
      }),
      expect.objectContaining({
        sourceEntityId: "windchill:part-revision:or-wt-part-wtpart-1715068:a-1",
        fieldId: "windchill.change-task.latest",
        exactSourceValue: false,
      }),
      expect.objectContaining({
        sourceEntityId: "windchill:part-revision:or-wt-part-wtpart-1715068:a-1",
        fieldId: "windchill.change-task.view",
        exactSourceValue: "Design",
      }),
    ]));
    expect(changed.canonical?.value.relationships).toEqual([]);
  });
});
