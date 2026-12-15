import { describe, expect, it, vi } from "vitest";
import type {
  EngineeringIntelligenceInvestigationV1,
  EngineeringProvenance,
  IntelligenceEntity,
  IntelligenceSourceFieldMetadata,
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

function crossSystemSnapshot(): InvestigationSnapshot<EngineeringIntelligenceInvestigationV1> {
  const snapshots = [snapshot(), configitSnapshot(), sapSnapshot(), windchillSnapshot()];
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
});
