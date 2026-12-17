import { describe, expect, it, vi } from "vitest";
import type { InvestigationSnapshot } from "../kernel/contracts/investigation-snapshot";
import {
  isEngineeringIntelligenceInvestigationV1,
  type IntelligenceEntity,
} from "../contracts/intelligence-v1";
import type { InvestigationKnowledgeGraph } from "../plm-brain/contracts/relationship-ontology";
import {
  createImpactEvidenceService,
  ImpactEvidenceServiceError,
} from "../plm-brain/universal/impact-evidence-service";
import type { ImpactEvidenceAuthorization } from "../plm-brain/universal/impact-evidence-authorization";

vi.mock("server-only", () => ({}));

const authorization: ImpactEvidenceAuthorization = {
  tenantId: "tenant-1",
  subjectId: "subject-1",
  decisionId: "decision-1",
  requestId: "request-1",
  traceId: "4bf92f3577b34da6a3ce929d0e0e4736",
};

const graph = {
  schemaVersion: "1.0",
  ontologyVersion: "ontology-v7",
  investigationId: "investigation-1",
  snapshotRevision: 42,
  ontology: {} as InvestigationKnowledgeGraph["ontology"],
  entities: [
    {
      id: "part-canonical-1",
      kind: "Part",
      application: "windchill",
      label: "Bracket",
      nativeId: "BR-100",
      citationId: "citation-entity-1",
      provenance: { provider: "windchill", authority: "source-authoritative", observedAt: "2026-11-17T10:00:00Z", freshness: "current" },
    },
    {
      id: "part-canonical-2",
      kind: "Part",
      application: "sap",
      label: "Assembly",
      nativeId: "AS-200",
      citationId: "citation-entity-2",
      provenance: { provider: "sap", authority: "source-authoritative", observedAt: "2026-11-17T10:00:00Z", freshness: "current" },
    },
  ],
  canonicalRelationships: [],
  resolvedRelationships: [{
    id: "relationship-9",
    definitionId: "definition-1",
    evidenceRuleId: "rule-1",
    sourceEntityId: "part-canonical-1",
    targetEntityId: "part-canonical-2",
    forwardType: "contains",
    forwardMeaning: "The bracket contains the assembly.",
    inverseType: "contained-by",
    inverseMeaning: "The assembly is contained by the bracket.",
    status: "CONFIRMED",
    strength: "STRONG",
    mechanism: "source evidence",
    impactTraversal: true,
    evidence: [{
      id: "evidence-1",
      citationId: "citation-1",
      application: "windchill",
      entityId: "part-canonical-1",
      path: "structure.children",
      value: "AS-200",
      provider: "windchill-adapter",
      observedAt: "2026-11-17T10:00:00Z",
      authority: "source-authoritative",
      mappingId: "mapping-1",
    }],
    evidenceIds: ["evidence-1"],
    canonicalRelationshipIds: ["canonical-rel-1"],
    citationIds: ["citation-1"],
    provenance: {
      authority: "source-authoritative",
      provider: "windchill-adapter",
      ontologyVersion: "ontology-v7",
      observedAt: "2026-11-17T10:00:00Z",
      snapshotRevision: 42,
    },
  }, {
    id: "relationship-10",
    definitionId: "definition-2",
    evidenceRuleId: "rule-2",
    sourceEntityId: "part-canonical-2",
    targetEntityId: "part-canonical-1",
    forwardType: "references",
    forwardMeaning: "The assembly references the bracket.",
    inverseType: "referenced-by",
    inverseMeaning: "The bracket is referenced by the assembly.",
    status: "CONFIRMED",
    strength: "STRONG",
    mechanism: "source evidence",
    impactTraversal: false,
    evidence: [{
      id: "evidence-2",
      citationId: "citation-2",
      application: "sap",
      entityId: "part-canonical-2",
      path: "reference.part",
      value: "BR-100",
      provider: "sap-adapter",
      observedAt: "2026-11-17T10:00:00Z",
      authority: "source-authoritative",
      mappingId: "mapping-2",
    }],
    evidenceIds: ["evidence-2"],
    canonicalRelationshipIds: ["canonical-rel-2"],
    citationIds: ["citation-2"],
    provenance: {
      authority: "source-authoritative",
      provider: "sap-adapter",
      ontologyVersion: "ontology-v7",
      observedAt: "2026-11-17T10:00:00Z",
      snapshotRevision: 42,
    },
  }],
  unresolvedEvaluations: [],
  relationshipPaths: [],
  impactPaths: [{
    id: "path-11",
    sourceEntityId: "part-canonical-1",
    targetEntityId: "part-canonical-2",
    relationshipIds: ["relationship-9"],
    steps: [{
      relationshipId: "relationship-9",
      fromEntityId: "part-canonical-1",
      toEntityId: "part-canonical-2",
      traversal: "forward",
      type: "contains",
      meaning: "The bracket contains the assembly.",
    }],
    meanings: ["The bracket contains the assembly."],
    status: "CONFIRMED",
    strength: "STRONG",
    impactEligible: true,
    citationIds: ["citation-1"],
  }],
  impactChains: [{
    id: "chain-5",
    sourceEntityId: "part-canonical-1",
    impactedEntityId: "part-canonical-2",
    relationshipIds: ["relationship-9"],
    relationshipSequence: [{
      relationshipId: "relationship-9",
      fromEntityId: "part-canonical-1",
      toEntityId: "part-canonical-2",
      traversal: "forward",
      type: "contains",
      meaning: "The bracket contains the assembly.",
    }],
    supportingEvidenceIds: ["evidence-1"],
    citationIds: ["citation-1"],
    engineeringExplanation: "Authoritative explanation.",
    confidence: 0.92,
    impactRationale: "Authoritative rationale.",
    status: "CONFIRMED",
    strength: "STRONG",
  }],
  knowledgeGraphSummary: {
    entityCount: 2,
    relationshipCount: 2,
    impactPathCount: 1,
    evidenceCount: 1,
    applicationCoverage: {},
    ontologyVersion: "ontology-v7",
    maxTraversalDepth: 3,
  },
  relationshipEvidence: [{
    id: "evidence-1",
    citationId: "citation-1",
    application: "windchill",
    entityId: "part-canonical-1",
    path: "structure.children",
    value: "AS-200",
    provider: "windchill-adapter",
    observedAt: "2026-11-17T10:00:00Z",
    authority: "source-authoritative",
  }, {
    id: "evidence-2",
    citationId: "citation-2",
    application: "sap",
    entityId: "part-canonical-2",
    path: "reference.part",
    value: "BR-100",
    provider: "sap-adapter",
    observedAt: "2026-11-17T10:00:00Z",
    authority: "source-authoritative",
  }],
  crossApplicationMappings: [],
  traversalIndexes: { outgoing: {}, incoming: {} },
  confidenceMetadata: {
    entityCount: 2,
    relationshipCount: 1,
    unresolvedCount: 0,
    relationshipCoverage: 1,
    maxTraversalDepth: 3,
  },
} as InvestigationKnowledgeGraph;

const snapshot = {
  identity: { investigationId: "investigation-1", revision: 42 },
  canonical: {
    revision: 42,
    publishedAt: "2026-11-17T10:00:00Z",
    value: {
      contractVersion: "1.0",
      investigationId: "investigation-1",
      entities: [],
      relationships: [],
      evidence: [],
      findings: [],
      sources: [],
      identityClusters: [],
      knowledgeGraph: graph,
    },
  },
} as unknown as InvestigationSnapshot;

function snapshotWithGraphEntities(
  entities: InvestigationKnowledgeGraph["entities"],
): InvestigationSnapshot {
  const canonicalValue = snapshot.canonical?.value as Record<string, unknown>;
  return {
    ...snapshot,
    canonical: {
      ...snapshot.canonical,
      value: {
        ...canonicalValue,
        knowledgeGraph: { ...graph, entities },
      },
    },
  } as InvestigationSnapshot;
}

describe("private PLM impact evidence service", () => {
  it("resolves exact canonical/native IDs only inside the requested investigation", async () => {
    const loadSnapshot = vi.fn(async (_id: string) => snapshot);
    const service = createImpactEvidenceService(loadSnapshot, (value) => value);

    const result = await service.resolveEntity("investigation-1", "BR-100", authorization);

    expect(loadSnapshot).toHaveBeenCalledTimes(1);
    expect(loadSnapshot.mock.calls[0][0]).toBe("investigation-1");
    expect(result.disposition).toBe("Resolved");
    expect(result.entity?.canonicalId).toBe("part-canonical-1");
    expect(result.requestId).toBe(authorization.requestId);
    expect(result.traceId).toBe(authorization.traceId);
  });

  it("uses a Windchill WTPart OID to resolve its source representation instead of same-ID projections", async () => {
    const nativeId = "OR:wt.part.WTPart:1717121";
    const entities: InvestigationKnowledgeGraph["entities"] = [
      { ...graph.entities[0], id: "subject:steering", kind: "source-representation", nativeId },
      { ...graph.entities[0], id: "windchill:revision:1717121", kind: "change-task", nativeId },
      { ...graph.entities[0], id: "windchill:attribute:1717121", kind: "physical-attribute", nativeId },
      { ...graph.entities[0], id: "windchill:context:1717121", kind: "product-context", nativeId },
    ];
    const service = createImpactEvidenceService(
      async () => snapshotWithGraphEntities(entities),
      (value) => value,
    );

    const result = await service.resolveEntity("investigation-1", nativeId, authorization);

    expect(result.disposition).toBe("Resolved");
    expect(result.entity?.canonicalId).toBe("subject:steering");
    expect(result.entity?.entityType).toBe("source-representation");
  });

  it("does not resolve a Windchill WTPart OID to a projection when its part is absent", async () => {
    const nativeId = "OR:wt.part.WTPart:1717121";
    const entities: InvestigationKnowledgeGraph["entities"] = [
      { ...graph.entities[0], id: "windchill:attribute:1717121", kind: "physical-attribute", nativeId },
      { ...graph.entities[0], id: "windchill:context:1717121", kind: "product-context", nativeId },
    ];
    const service = createImpactEvidenceService(
      async () => snapshotWithGraphEntities(entities),
      (value) => value,
    );

    const result = await service.resolveEntity("investigation-1", nativeId, authorization);

    expect(result.disposition).toBe("Unresolved");
    expect(result.candidateIds).toEqual([]);
  });

  it("resolves a unique accepted Windchill subject representative when no part ID is named", async () => {
    const published = snapshot.canonical;
    const canonical = published?.value;
    if (!published || !isEngineeringIntelligenceInvestigationV1(canonical)) {
      throw new Error("The test snapshot must contain a valid canonical investigation.");
    }
    const source = {
      id: "part-canonical-1",
      kind: "source-representation",
      displayName: "Steering Part",
      identityQuality: "native" as const,
      assertion: "fact" as const,
      properties: {},
      provenance: {
        source: "windchill" as const,
        provider: "windchill-test",
        nativeId: "OR:wt.part.WTPart:1717121",
        observedAt: "2026-11-17T10:00:00Z",
        authority: "source-authoritative" as const,
      },
      temporal: {
        capturedAt: "2026-11-17T10:00:00Z",
        assembledAt: "2026-11-17T10:00:00Z",
        freshness: "current" as const,
      },
    };
    const typedSnapshot: InvestigationSnapshot = {
      ...snapshot,
      canonical: {
        ...published,
        value: {
          ...canonical,
          subject: {
            id: "subject:steering",
            displayName: "Steering",
            candidateIds: [source.provenance.nativeId],
            confidence: "verified",
            reasons: ["Accepted Windchill representative"],
            provenance: source.provenance,
            temporal: source.temporal,
          },
          entities: [source],
          knowledgeGraph: {
            ...graph,
            entities: [{
              ...graph.entities[0],
              id: source.id,
              kind: source.kind,
              application: "windchill",
              nativeId: source.provenance.nativeId,
            }],
          },
        },
      },
    };
    const service = createImpactEvidenceService(async () => typedSnapshot, (value) => value);

    const result = await service.resolveEntity(
      "investigation-1",
      "",
      authorization,
      "Windchill",
      "Part",
    );

    expect(result.disposition).toBe("Resolved");
    expect(result.entity).toMatchObject({
      system: "windchill",
      canonicalId: source.id,
    });
    expect(result.candidateIds).toEqual([source.id]);
  });

  it("filters by requested application and type, then collapses canonical representations", async () => {
    const nativeId = "OR:wt.part.WTPart:1717121";
    const sourcePart = {
      ...graph.entities[0],
      id: "subject:steering",
      kind: "source-representation",
      application: "windchill",
      nativeId,
    };
    const occurrence = {
      ...sourcePart,
      id: "windchill:part-occurrence:1",
      kind: "part-occurrence",
    };
    const published = snapshot.canonical;
    const canonical = published?.value;
    if (!published || !isEngineeringIntelligenceInvestigationV1(canonical)) {
      throw new Error("The test snapshot must contain a valid canonical investigation.");
    }
    const typedSnapshot: InvestigationSnapshot = {
      ...snapshot,
      canonical: {
        ...published,
        value: {
          ...canonical,
          identityClusters: [{
            id: "part-identity",
            preferredEntityId: sourcePart.id,
            entityIds: [sourcePart.id, occurrence.id],
            confidence: "deterministic",
            reasons: ["same canonical business entity"],
            evidenceIds: [],
          }],
          knowledgeGraph: {
            ...graph,
            entities: [
              sourcePart,
              occurrence,
              { ...sourcePart, id: "part-attribute", kind: "physical-attribute" },
              { ...sourcePart, id: "participation", kind: "application-participation" },
              { ...sourcePart, id: "sap-material", kind: "material", application: "sap" },
            ],
          },
        },
      },
    };
    const service = createImpactEvidenceService(async () => typedSnapshot, (value) => value);

    const result = await service.resolveEntity(
      "investigation-1",
      nativeId,
      authorization,
      "Windchill",
      "Part",
    );

    expect(result.disposition).toBe("Resolved");
    expect(result.entity).toMatchObject({
      system: "windchill",
      entityType: "source-representation",
      canonicalId: "subject:steering",
    });
    expect(result.candidateIds).toEqual(["subject:steering"]);
  });

  it("resolves a Windchill Part ID to its source-authoritative canonical occurrence", async () => {
    const nativeId = "OR:wt.part.WTPart:1717121";
    const subjectId = "subject:steering";
    const occurrenceId = "windchill:part-occurrence:1";
    const sourceRepresentation = {
      ...graph.entities[0],
      id: subjectId,
      kind: "source-representation",
      application: "windchill",
      nativeId,
      provenance: {
        ...graph.entities[0].provenance,
        authority: "backend-derived",
      },
    };
    const occurrence = {
      ...sourceRepresentation,
      id: occurrenceId,
      kind: "part-occurrence",
      nativeId: "0000003874/0000003874#0",
      provenance: {
        ...sourceRepresentation.provenance,
        authority: "source-authoritative",
      },
    };
    const temporal = {
      capturedAt: "2026-11-17T10:00:00Z",
      assembledAt: "2026-11-17T10:00:00Z",
      freshness: "current" as const,
    };
    const canonicalSubject: IntelligenceEntity = {
      id: subjectId,
      kind: "source-representation",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: {},
      provenance: {
        source: "windchill",
        provider: "lattice-test",
        nativeId,
        observedAt: temporal.capturedAt,
        authority: "backend-derived",
      },
      temporal,
    };
    const canonicalOccurrence: IntelligenceEntity = {
      id: occurrenceId,
      kind: "part-occurrence",
      displayName: "Steering",
      identityQuality: "native",
      assertion: "fact",
      properties: {
        "Part ID": { type: "text", text: nativeId },
      },
      provenance: {
        source: "windchill",
        provider: "windchill-test",
        nativeId: occurrence.nativeId,
        observedAt: temporal.capturedAt,
        authority: "source-authoritative",
      },
      temporal,
    };
    const published = snapshot.canonical;
    const canonical = published?.value;
    if (!published || !isEngineeringIntelligenceInvestigationV1(canonical)) {
      throw new Error("The test snapshot must contain a valid canonical investigation.");
    }
    const typedSnapshot: InvestigationSnapshot = {
      ...snapshot,
      canonical: {
        ...published,
        value: {
          ...canonical,
          entities: [canonicalSubject, canonicalOccurrence],
          identityClusters: [],
          knowledgeGraph: {
            ...graph,
            entities: [sourceRepresentation, occurrence],
          },
        },
      },
    };
    const service = createImpactEvidenceService(async () => typedSnapshot, (value) => value);

    const result = await service.resolveEntity(
      "investigation-1",
      nativeId,
      authorization,
      "windchill",
      "Part",
    );

    expect(result.disposition).toBe("Resolved");
    expect(result.entity).toMatchObject({
      system: "windchill",
      entityType: "part-occurrence",
      canonicalId: occurrenceId,
    });
    expect(result.candidateIds).toEqual([occurrenceId]);
  });

  it("keeps ambiguity when exact identifiers match distinct canonical business entities", async () => {
    const nativeId = "OR:wt.part.WTPart:1717121";
    const first = { ...graph.entities[0], id: "part-a", kind: "part", application: "windchill", nativeId };
    const second = { ...first, id: "part-b" };
    const published = snapshot.canonical;
    const canonical = published?.value;
    if (!published || !isEngineeringIntelligenceInvestigationV1(canonical)) {
      throw new Error("The test snapshot must contain a valid canonical investigation.");
    }
    const typedSnapshot: InvestigationSnapshot = {
      ...snapshot,
      canonical: {
        ...published,
        value: {
          ...canonical,
          identityClusters: [
            {
              id: "cluster-a",
              preferredEntityId: first.id,
              entityIds: [first.id],
              confidence: "verified",
              reasons: [],
              evidenceIds: [],
            },
            {
              id: "cluster-b",
              preferredEntityId: second.id,
              entityIds: [second.id],
              confidence: "verified",
              reasons: [],
              evidenceIds: [],
            },
          ],
          knowledgeGraph: { ...graph, entities: [first, second] },
        },
      },
    };
    const service = createImpactEvidenceService(async () => typedSnapshot, (value) => value);

    const result = await service.resolveEntity(
      "investigation-1",
      nativeId,
      authorization,
      "windchill",
      "Part",
    );

    expect(result.disposition).toBe("Ambiguous");
    expect(result.entity).toBeUndefined();
    expect(result.candidateIds).toEqual(["part-a", "part-b"]);
  });

  it("returns existing path/chain IDs, provenance, source version, and ontology version unchanged", async () => {
    const service = createImpactEvidenceService(async () => snapshot, (value) => value);

    const evidence = await service.retrieveImpactEvidence(
      "investigation-1",
      "part-canonical-1",
      { relationshipTypes: [], maxHops: 3, sourceSystems: [], asOf: null },
      authorization,
    );

    expect(evidence.paths.map((path) => path.id)).toEqual(["path-11"]);
    expect(evidence.chains.map((chain) => chain.id)).toEqual(["chain-5"]);
    expect(evidence.chains[0].engineeringExplanation).toBe("Authoritative explanation.");
    expect(evidence.relationships.map((relationship) => relationship.id)).toEqual(["relationship-9"]);
    expect(evidence.sources[0]).toMatchObject({
      evidenceId: "evidence-1",
      citationId: "citation-1",
      provider: "windchill-adapter",
      authority: "source-authoritative",
      provenanceId: "evidence-1",
      authorizationDecisionId: "decision-1",
    });
    expect(evidence.sourceVersion).toBe("42");
    expect(evidence.ontologyVersion).toBe("ontology-v7");
  });

  it("retrieves investigation-wide relationships and sources without requiring a graph subject", async () => {
    const service = createImpactEvidenceService(async () => snapshot, (value) => value);

    const evidence = await service.retrieveInvestigationEvidence("investigation-1", authorization);

    expect(evidence.relationships.map((relationship) => relationship.id)).toEqual([
      "relationship-9",
      "relationship-10",
    ]);
    expect(evidence.sources.map((source) => source.evidenceId)).toEqual(["evidence-1", "evidence-2"]);
    expect(evidence.paths.map((path) => path.id)).toEqual(["path-11"]);
    expect(evidence.chains.map((chain) => chain.id)).toEqual(["chain-5"]);
    expect(evidence.authorizationDecisionId).toBe(authorization.decisionId);
  });

  it("returns a conflict when the graph identity does not match the requested investigation", async () => {
    const canonicalValue = snapshot.canonical?.value as Record<string, unknown>;
    const mismatchedSnapshot = {
      ...snapshot,
      canonical: {
        ...snapshot.canonical,
        value: {
          ...canonicalValue,
          investigationId: "another-investigation",
          knowledgeGraph: { ...graph, investigationId: "another-investigation" },
        },
      },
    } as InvestigationSnapshot;
    const service = createImpactEvidenceService(async () => mismatchedSnapshot, (value) => value);

    await expect(service.retrieveInvestigationEvidence("investigation-1", authorization))
      .rejects.toMatchObject({
        name: "ImpactEvidenceServiceError",
        status: 409,
        message: "Authoritative impact evidence is unavailable.",
      } satisfies Partial<ImpactEvidenceServiceError>);
  });

  it("does not resolve an entity by substring or load another investigation", async () => {
    const loadSnapshot = vi.fn(async (_id: string) => snapshot);
    const service = createImpactEvidenceService(loadSnapshot, (value) => value);

    const result = await service.resolveEntity("investigation-1", "BR-10", authorization);

    expect(result.disposition).toBe("Unresolved");
    expect(loadSnapshot.mock.calls[0][0]).toBe("investigation-1");
  });
});
