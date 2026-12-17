import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import type {
  EngineeringIntelligenceInvestigationV1,
  EngineeringProvenance,
  IntelligenceEntity,
  IntelligenceRelationship,
  IntelligenceSourceFieldMetadata,
} from "../../contracts/intelligence-v1";
import { routeDirectFactualRequest } from "./direct-factual-request-router";
import { sapFactSourceAdapterV1 } from "./sap-fact-adapter";
import { resolveCodebeamerRequirementField } from "./codebeamer-requirement-field-registry.v1";
import { resolveConfigitFields } from "./configit-field-registry.v1";
import { resolveWindchillPartFields } from "./windchill-part-field-registry.v1";
import { orchestrateFactualServing } from "./factual-serving-orchestrator";

const capturedAt = "2026-11-18T10:00:00Z";
const assembledAt = "2026-11-19T10:00:00Z";
const sourceProvenance = (id: string): EngineeringProvenance => ({
  source: "sap",
  provider: "sap-synthetic-fixture",
  nativeId: id,
  nativeRevision: "2026-11",
  artifactReference: id,
  observedAt: capturedAt,
  authority: "source-authoritative",
});

type TestEntity = {
  entity: IntelligenceEntity;
  evidence: EngineeringIntelligenceInvestigationV1["evidence"];
};

function sourceEntity(
  id: string,
  kind: string,
  displayName: string,
  fields: readonly {
    sourceFieldName: string;
    sourceValue: unknown;
    nativeRecordKind?: string;
    sourceScope?: IntelligenceSourceFieldMetadata["sourceScope"];
    capturedAt?: string;
    freshness?: IntelligenceSourceFieldMetadata["freshness"];
  }[],
): TestEntity {
  const provenance = sourceProvenance(id);
  const sourceFieldMetadata: Record<string, IntelligenceSourceFieldMetadata[]> = {};
  const evidence: EngineeringIntelligenceInvestigationV1["evidence"] = [];

  fields.forEach((field, index) => {
    const candidateId = `${id}-candidate-${index}`;
    const citationId = `${id}-evidence-${index}`;
    const candidate: IntelligenceSourceFieldMetadata = {
      sourceFieldName: field.sourceFieldName,
      sourceValue: field.sourceValue,
      candidateId,
      nativeRecordKind: field.nativeRecordKind ?? kind,
      sourceProvenance: provenance,
      sourceAuthority: "source-authoritative",
      citationIds: [citationId],
      ...(field.sourceScope ? { sourceScope: field.sourceScope } : {}),
      ...(field.capturedAt ? { capturedAt: field.capturedAt } : {}),
      ...(field.freshness ? { freshness: field.freshness } : {}),
    };
    sourceFieldMetadata[field.sourceFieldName] ??= [];
    sourceFieldMetadata[field.sourceFieldName].push(candidate);
    evidence.push({
      id: citationId,
      kind: "source-field",
      summary: `${displayName} ${field.sourceFieldName}`,
      source: "sap",
      provenance,
      temporal: { assembledAt, capturedAt, freshness: "current" },
      fieldId: `metadata.sap.${field.nativeRecordKind ?? kind}.${field.sourceFieldName}`,
      sourceFieldName: field.sourceFieldName,
    });
  });

  return {
    entity: {
      id,
      kind,
      displayName,
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      sourceFieldMetadata,
      provenance,
      temporal: { assembledAt, capturedAt, freshness: "current" },
    },
    evidence,
  };
}

function parentChild(
  parent: IntelligenceEntity,
  child: IntelligenceEntity,
): IntelligenceRelationship {
  return {
    id: `${parent.id}-contains-${child.id}`,
    kind: "contains",
    family: "structure",
    sourceEntityId: parent.id,
    targetEntityId: child.id,
    assertion: "fact",
    evidenceIds: [],
    properties: {},
    provenance: parent.provenance,
    temporal: parent.temporal,
  };
}

function investigation(
  entries: readonly TestEntity[],
  relationships: readonly IntelligenceRelationship[] = [],
): EngineeringIntelligenceInvestigationV1 {
  const entities = entries.map(({ entity }) => entity);
  const evidence = entries.flatMap(({ evidence: sourceEvidence }) => sourceEvidence);
  return {
    contractVersion: "1.0",
    investigationId: "sap-investigation",
    subject: {
      id: "subject-42",
      displayName: "Steering",
      candidateIds: [],
      confidence: "verified",
      reasons: [],
      provenance: {
        provider: "synthetic-fixture",
        observedAt: assembledAt,
        authority: "backend-derived",
      },
      temporal: { assembledAt, freshness: "current" },
    },
    entities,
    relationships: [...relationships],
    evidence,
    findings: [],
    sources: entities.map((entity) => ({
      entityId: entity.id,
      source: "sap",
      status: "available",
      provenance: entity.provenance,
    })),
    identityClusters: [],
    temporal: { assembledAt, freshness: "current" },
    summary: {
      entityCount: entities.length,
      relationshipCount: relationships.length,
      evidenceCount: evidence.length,
      findingCount: 0,
      availableSourceCount: entities.length,
      partialSourceCount: 0,
      status: "available",
    },
  };
}

type SteeringRecord = {
  id: string;
  kind?: string;
  label?: string;
  nativeId?: string;
  citationId?: string;
  provenance?: {
    provider?: string;
    observedAt?: string;
    freshness?: "current" | "stale" | "unknown" | "not-applicable";
  };
  attributes?: Record<string, unknown>;
  children?: SteeringRecord[];
};

type SteeringSnapshot = {
  metadata: {
    exportedAt: string;
    investigationId: string;
  };
  knowledgeGraph: {
    entities: Array<{
      id: string;
      nativeId?: string;
      citationId?: string;
      provenance?: SteeringRecord["provenance"];
    }>;
  };
  subject: {
    id: string;
    label: string;
    domains: SteeringRecord[];
  };
};

const steeringSnapshot = JSON.parse(readFileSync(
  new URL(
    "../../../../.lattice-data/lattice_jsons/steering-lattice-2026-11-27T04-47-15-896Z.json",
    import.meta.url,
  ),
  "utf8",
)) as SteeringSnapshot;

function steeringSapInvestigation(
  snapshot: SteeringSnapshot,
): EngineeringIntelligenceInvestigationV1 {
  const assembledAt = snapshot.metadata.exportedAt;
  const graphEntities = new Map(
    snapshot.knowledgeGraph.entities.map((entity) => [entity.id, entity]),
  );
  const entities: IntelligenceEntity[] = [];
  const relationships: IntelligenceRelationship[] = [];
  const visit = (record: SteeringRecord, parent?: IntelligenceEntity): void => {
    let sapParent = parent;
    if (record.id.startsWith("sap:")) {
      const attributes = record.attributes ?? {};
      const graphEntity = graphEntities.get(record.id);
      const recordProvenance = record.provenance ?? graphEntity?.provenance;
      const recordKind = typeof attributes.recordKind === "string"
        ? attributes.recordKind
        : record.kind ?? "source-representation";
      const observedAt = recordProvenance?.observedAt ?? assembledAt;
      const freshness = recordProvenance?.freshness ?? "unknown";
      const provenance: EngineeringProvenance = {
        source: "sap",
        provider: recordProvenance?.provider ?? "steering-lattice-json",
        ...((record.nativeId ?? graphEntity?.nativeId)
          ? { nativeId: record.nativeId ?? graphEntity?.nativeId }
          : {}),
        observedAt,
        authority: "source-authoritative",
      };
      const capturedAt = typeof attributes.snapshotCapturedAt === "string"
        ? attributes.snapshotCapturedAt
        : undefined;
      const dimensions = (["plant", "unit", "currency"] as const).flatMap((name) => {
        const value = attributes[name];
        if (value === undefined) return [];
        return [{
          dimensionId: name,
          label: name === "plant" ? "Plant" : name === "unit" ? "Unit" : "Currency",
          exactValue: value,
          valueType: name === "plant" ? "identifier" : "text",
          ...(name === "unit" && typeof value === "string" ? { unit: value } : {}),
        }];
      });
      const sourceFieldMetadata = Object.fromEntries(
        Object.entries(attributes).map(([sourceFieldName, sourceValue]) => {
          const candidate: IntelligenceSourceFieldMetadata = {
            sourceFieldName,
            sourceValue,
            candidateId: `${record.id}:${sourceFieldName}`,
            nativeRecordKind: recordKind,
            sourceProvenance: provenance,
            sourceAuthority: "source-authoritative",
            observedAt,
            ...(capturedAt ? { capturedAt } : {}),
            freshness,
            ...(dimensions.length > 0
              ? { sourceScope: { dimensions } }
              : {}),
            ...((record.citationId ?? graphEntity?.citationId)
              ? {
                  sourceAdapterMetadata: {
                    adapterId: "steering-lattice-json",
                    schemaVersion: "1.0",
                    metadata: { citationId: record.citationId ?? graphEntity?.citationId },
                  },
                }
              : {}),
          };
          return [sourceFieldName, [candidate]];
        }),
      );
      const entity: IntelligenceEntity = {
        id: record.id,
        kind: record.kind ?? recordKind,
        displayName: record.label ?? record.id,
        identityQuality: "native",
        assertion: "fact",
        properties: {},
        sourceFieldMetadata,
        provenance,
        temporal: {
          assembledAt,
          ...(capturedAt ? { capturedAt } : {}),
          freshness,
        },
      };
      entities.push(entity);
      if (parent) relationships.push(parentChild(parent, entity));
      sapParent = entity;
    }

    record.children?.forEach((child) => visit(child, sapParent));
  };

  snapshot.subject.domains.forEach((domain) => visit(domain));
  const subjectProvenance: EngineeringProvenance = {
    provider: "steering-lattice-json",
    observedAt: assembledAt,
    authority: "backend-derived",
  };
  const temporal = { assembledAt, freshness: "unknown" as const };
  return {
    contractVersion: "1.0",
    investigationId: snapshot.metadata.investigationId,
    subject: {
      id: snapshot.subject.id,
      displayName: snapshot.subject.label,
      candidateIds: [],
      confidence: "verified",
      reasons: [],
      provenance: subjectProvenance,
      temporal,
    },
    entities,
    relationships,
    evidence: [],
    findings: [],
    sources: entities.map((entity) => ({
      entityId: entity.id,
      source: "sap",
      status: "available",
      provenance: entity.provenance,
    })),
    identityClusters: [],
    temporal,
    summary: {
      entityCount: entities.length,
      relationshipCount: relationships.length,
      evidenceCount: 0,
      findingCount: 0,
      availableSourceCount: entities.length,
      partialSourceCount: 0,
      status: "available",
    },
  };
}

describe("SAP factual adapter", () => {
  it("maps stock values and retains exact dimensions, capture metadata, and citations", () => {
    const stock = sourceEntity("sap-stock-42", "stock-metric", "Unrestricted stock", [{
      sourceFieldName: "value",
      sourceValue: 25,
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
        }, {
          dimensionId: "currency",
          label: "Currency",
          exactValue: "INR",
          valueType: "text",
        }],
      },
      capturedAt,
      freshness: "current",
    }, {
      sourceFieldName: "fallbackActive",
      sourceValue: true,
    }, {
      sourceFieldName: "snapshotCapturedAt",
      sourceValue: capturedAt,
    }, {
      sourceFieldName: "dataSource",
      sourceValue: "fallback-snapshot",
    }, {
      sourceFieldName: "recordKind",
      sourceValue: "stock-metric",
    }]);
    const result = sapFactSourceAdapterV1.map({
      investigation: investigation([stock]),
    });
    const factsByFieldId = new Map(result.facts.map((fact) => [fact.fieldId, fact]));
    const unrestrictedStock = factsByFieldId.get("sap.stock.unrestricted");

    expect(unrestrictedStock).toMatchObject({
      sourceApplication: "sap",
      sourceEntityId: "sap-stock-42",
      canonicalEntityKind: "stock-metric",
      exactSourceValue: 25,
      dimensions: [{
        dimensionId: "plant",
        exactValue: "1000",
      }, {
        dimensionId: "unit",
        exactValue: "EA",
        unit: "EA",
      }, {
        dimensionId: "currency",
        exactValue: "INR",
      }],
      capturedAt,
      citationIds: ["sap-stock-42-evidence-0"],
      citationEligible: true,
      provenance: {
        entity: { source: "sap", nativeId: "sap-stock-42" },
        sourceFieldName: "value",
        candidateId: "sap-stock-42-candidate-0",
      },
    });
    expect(factsByFieldId.has("sap.stock.fallback-active")).toBe(true);
    expect(factsByFieldId.has("sap.stock.snapshot-captured-at")).toBe(true);
    expect(factsByFieldId.has("sap.stock.data-source")).toBe(true);
    expect(factsByFieldId.has("sap.stock.record-kind")).toBe(true);
  });

  it("projects plant and unit from fields on the same stock record when value metadata lacks dimensions", () => {
    const stock = sourceEntity("sap-blocked-stock-42", "stock-metric", "Blocked stock", [{
      sourceFieldName: "value",
      sourceValue: 0,
    }, {
      sourceFieldName: "plant",
      sourceValue: "1001",
    }, {
      sourceFieldName: "unit",
      sourceValue: "EA",
    }]);

    const result = sapFactSourceAdapterV1.map({
      investigation: investigation([stock]),
    });
    const blockedStock = result.facts.find((fact) =>
      fact.fieldId === "sap.stock.blocked");

    expect(blockedStock).toMatchObject({
      sourceEntityId: "sap-blocked-stock-42",
      exactSourceValue: 0,
      dimensions: [
        { dimensionId: "plant", exactValue: "1001" },
        { dimensionId: "unit", exactValue: "EA" },
      ],
      citationIds: expect.arrayContaining([
        "sap-blocked-stock-42-evidence-0",
        "sap-blocked-stock-42-evidence-1",
        "sap-blocked-stock-42-evidence-2",
      ]),
    });
    expect(blockedStock && "evidence" in blockedStock.provenance
      ? blockedStock.provenance.evidence.map((item) => item.id)
      : []).toEqual(expect.arrayContaining([
      "sap-blocked-stock-42-evidence-0",
      "sap-blocked-stock-42-evidence-1",
      "sap-blocked-stock-42-evidence-2",
    ]));
  });

  it("maps SAP field nodes through their owning movement and accounting records", () => {
    const movement = sourceEntity("sap-movement-42", "material-movement", "Manufacturing Change 1", []);
    const quantity = sourceEntity("sap-movement-42-quantity", "sap-field", "Quantity Change", [{
      sourceFieldName: "value",
      sourceValue: "-1 EA",
      nativeRecordKind: "sap-field",
    }]);
    const movementType = sourceEntity("sap-movement-42-type", "sap-field", "Type", [{
      sourceFieldName: "value",
      sourceValue: "Production-order goods issue",
      nativeRecordKind: "sap-field",
    }]);
    const accountingDocument = sourceEntity(
      "sap-accounting-document-42",
      "accounting-document",
      "Accounting document",
      [],
    );
    const documentType = sourceEntity("sap-accounting-document-42-type", "sap-field", "Document type", [{
      sourceFieldName: "value",
      sourceValue: "SA",
      nativeRecordKind: "sap-field",
    }]);
    const accountingLine = sourceEntity("sap-accounting-line-42", "accounting-line", "Accounting line", []);
    const businessArea = sourceEntity("sap-accounting-line-42-area", "sap-field", "Business area", [{
      sourceFieldName: "value",
      sourceValue: "1000",
      nativeRecordKind: "sap-field",
    }]);
    const allEntries = [
      movement,
      quantity,
      movementType,
      accountingDocument,
      documentType,
      accountingLine,
      businessArea,
    ];
    const result = sapFactSourceAdapterV1.map({
      investigation: investigation(allEntries, [
        parentChild(movement.entity, quantity.entity),
        parentChild(movement.entity, movementType.entity),
        parentChild(accountingDocument.entity, documentType.entity),
        parentChild(accountingLine.entity, businessArea.entity),
      ]),
    });

    expect(result.facts.map((fact) => [fact.fieldId, fact.exactSourceValue])).toEqual(
      expect.arrayContaining([
        ["sap.material-movement.quantity-delta", "-1 EA"],
        ["sap.material-movement.movement-type", "Production-order goods issue"],
        ["sap.accounting-document.document-type", "SA"],
        ["sap.accounting-line.business-area", "1000"],
      ]),
    );
  });

  it("maps product and history fields without reducing repeated source values", () => {
    const product = sourceEntity("sap-product-42", "product-detail", "Material 42", [{
      sourceFieldName: "materialNumber",
      sourceValue: "MAT-42",
    }, {
      sourceFieldName: "Base unit of measure",
      sourceValue: "EA",
    }, {
      sourceFieldName: "Material type",
      sourceValue: "FERT",
    }]);
    const history = sourceEntity("sap-history-42", "history-metric", "History", [{
      sourceFieldName: "Net quantity delta",
      sourceValue: 4.5,
    }, {
      sourceFieldName: "Historical reconstruction method",
      sourceValue: "accounting-line-reconciliation",
    }]);
    const result = sapFactSourceAdapterV1.map({
      investigation: investigation([product, history]),
    });

    expect(result.facts.map((fact) => fact.fieldId)).toEqual(expect.arrayContaining([
      "sap.material.material-number",
      "sap.material.base-unit-of-measure",
      "sap.material.material-type",
      "sap.history.net-quantity-delta",
      "sap.history.reconstruction-method",
    ]));
    expect(result.facts.find((fact) =>
      fact.fieldId === "sap.history.net-quantity-delta",
    )?.exactSourceValue).toBe(4.5);
  });

  it("replays the Steering snapshot without changing SAP values or source metadata", () => {
    const result = sapFactSourceAdapterV1.map({
      investigation: steeringSapInvestigation(steeringSnapshot),
    });
    const fact = (
      fieldId: string,
      sourceEntityId: string,
      sourceFieldName?: string,
    ) => result.facts.find((candidate) =>
      candidate.fieldId === fieldId &&
      candidate.sourceEntityId === sourceEntityId &&
      (!sourceFieldName || candidate.sourceFieldName === sourceFieldName),
    );

    const unrestrictedStock = fact(
      "sap.stock.unrestricted",
      "sap:stock-metric:unrestricted-stock",
      "value",
    );
    expect(unrestrictedStock).toMatchObject({
      exactSourceValue: 10,
      sourceApplication: "sap",
      canonicalEntityKind: "stock-metric",
      sourceFieldName: "value",
      capturedAt: "2026-09-02T08:52:12.742Z",
      freshness: "stale",
      dimensions: [{
        dimensionId: "plant",
        exactValue: "1001",
      }, {
        dimensionId: "unit",
        exactValue: "EA",
        unit: "EA",
      }],
      citationEligible: false,
      citationIds: [],
    });
    expect(unrestrictedStock?.provenance).toMatchObject({
      entity: {
        source: "sap",
        provider: "sap-operational-intelligence",
        nativeId: "MAT7893:Unrestricted stock",
      },
      sourceFieldName: "value",
      sourceScope: {
        dimensions: [
          { dimensionId: "plant", exactValue: "1001" },
          { dimensionId: "unit", exactValue: "EA" },
        ],
      },
      sourceAdapterMetadata: {
        metadata: {
          citationId: "cite:entity:sap%3Astock-metric%3Aunrestricted-stock",
        },
      },
    });
    expect(fact(
      "sap.stock.fallback-active",
      "sap:stock-metric:unrestricted-stock",
    )?.exactSourceValue).toBe(true);
    expect(fact(
      "sap.stock.snapshot-captured-at",
      "sap:stock-metric:unrestricted-stock",
    )?.exactSourceValue).toBe("2026-09-02T08:52:12.742Z");
    expect(fact(
      "sap.material.material-number",
      "sap:material:mat7893",
      "materialNumber",
    )?.exactSourceValue).toBe("MAT7893");
    expect(fact(
      "sap.material.preferred-product-id",
      "sap:material:mat7893",
      "preferredProductId",
    )?.exactSourceValue).toBe("MAT7893");
    expect(fact(
      "sap.material-movement.quantity-delta",
      "sap:movement:4900000311:0004:field:quantity-change:quantity-change",
      "value",
    )?.exactSourceValue).toBe("-1 EA");
    expect(fact(
      "sap.material-movement.posting-date",
      "sap:movement:4900000311:0004",
      "postingDate",
    )?.exactSourceValue).toBe("2016-08-25");
    expect(fact(
      "sap.material.base-unit-of-measure",
      "sap:product-detail:base-unit:base-unit-of-measure",
      "value",
    )?.exactSourceValue).toBe("EA");
    expect(fact(
      "sap.accounting-document.document-type",
      "sap:accounting:1000000050:2017:field:document-type:document-type",
      "value",
    )?.exactSourceValue).toBe("WA");
    expect(fact(
      "sap.accounting-line.currency",
      "sap:accounting:1000000050:2017:line:000007:field:currency:currency",
      "value",
    )?.exactSourceValue).toBe("INR");
    expect(fact(
      "sap.accounting-line.signed-amount",
      "sap:accounting:1000000050:2017:line:000007:field:signed-amount:signed-amount",
      "value",
    )?.exactSourceValue).toBe(-500);
    expect(fact(
      "sap.history.net-quantity-delta",
      "sap:history:net-quantity-delta",
      "value",
    )?.exactSourceValue).toBe(10);
    expect([...new Set(result.facts.map((candidate) =>
      candidate.fieldId.split(".").slice(0, 2).join("."),
    ))]).toEqual(expect.arrayContaining([
      "sap.material",
      "sap.stock",
      "sap.material-movement",
      "sap.accounting-document",
      "sap.accounting-line",
      "sap.history",
    ]));
  });

  it("routes SAP stock requests and keeps existing application field registrations", () => {
    const stock = sourceEntity("sap-stock-42", "stock-metric", "Unrestricted stock", [{
      sourceFieldName: "value",
      sourceValue: 25,
    }]);
    const route = routeDirectFactualRequest({
      message: "What is the unrestricted SAP stock for this material?",
      investigationId: "sap-investigation",
      entityId: "sap-stock-42",
    });
    const serving = orchestrateFactualServing({
      message: "What is the unrestricted SAP stock for this material?",
      investigationId: "sap-investigation",
      entityId: "sap-stock-42",
      investigation: investigation([stock]),
    });

    expect(route.status).toBe("direct-fact-request");
    if (route.status === "direct-fact-request") {
      expect(route.registration.fieldId).toBe("sap.stock.unrestricted");
    }
    expect(serving.status).toBe("direct-fact-request");
    if (serving.status === "direct-fact-request") {
      expect(serving.discovery.status).toBe("fact-found");
      if (serving.discovery.status === "fact-found") {
        expect(serving.discovery.fact.fieldId).toBe("sap.stock.unrestricted");
      }
    }

    expect(resolveCodebeamerRequirementField("requirement.name")?.fieldId)
      .toBe("requirement.title");
    expect(resolveConfigitFields("rule.enabled").map((field) => field.fieldId))
      .toContain("configit.rule.enabled");
    expect(resolveWindchillPartFields("requirements.part.customAttributes.weight")
      .map((field) => field.fieldId))
      .toContain("windchill.part.weight");

    for (const [message, fieldId] of [
      ["What is the requirement title in Codebeamer?", "requirement.title"],
      ["What is the enabled Configit rule?", "configit.rule.enabled"],
      ["What is the weight in Windchill?", "windchill.part.weight"],
    ] as const) {
      const existingApplicationRoute = routeDirectFactualRequest({
        message,
        investigationId: "existing-investigation",
        entityId: "entity-42",
      });
      expect(existingApplicationRoute.status).toBe("direct-fact-request");
      if (existingApplicationRoute.status === "direct-fact-request") {
        expect(existingApplicationRoute.registration.fieldId).toBe(fieldId);
      }
    }
  });
});
