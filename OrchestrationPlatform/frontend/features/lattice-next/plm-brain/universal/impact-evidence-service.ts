import "server-only";

import type { InvestigationId } from "../../kernel/contracts/investigation-identity";
import type { InvestigationSnapshot } from "../../kernel/contracts/investigation-snapshot";
import {
  isEngineeringIntelligenceInvestigationV1,
  type EngineeringIntelligenceInvestigationV1,
  type IntelligenceEntity,
} from "../../contracts/intelligence-v1";
import type {
  ImpactEvidenceResponseV1,
  PlmBrainImpactEvidenceRequest,
  PlmBrainEntityResolutionResponse,
} from "../contracts/impact-evidence-service-v1";
import type { InvestigationKnowledgeGraph, OntologyResolvedRelationship } from "../contracts/relationship-ontology";
import { ensureInvestigationKnowledgeGraph } from "./ensure-investigation-knowledge-graph";
import { acceptedSubjectIncludesEntity } from "./accepted-subject-representative";
import type { ImpactEvidenceAuthorization } from "./impact-evidence-authorization";

export class ImpactEvidenceServiceError extends Error {
  constructor(
    readonly status: 400 | 404 | 409,
    message: string,
  ) {
    super(message);
    this.name = "ImpactEvidenceServiceError";
  }
}

export interface ImpactEvidenceService {
  resolveEntity(
    investigationId: string,
    candidateEntityId: string,
    authorization: ImpactEvidenceAuthorization,
    requestedApplication?: string | null,
    requestedEntityType?: string | null,
  ): Promise<PlmBrainEntityResolutionResponse>;
  retrieveImpactEvidence(
    investigationId: string,
    subjectEntityId: string,
    scope: PlmBrainImpactEvidenceRequest["scope"],
    authorization: ImpactEvidenceAuthorization,
  ): Promise<ImpactEvidenceResponseV1>;
  retrieveInvestigationEvidence(
    investigationId: string,
    authorization: ImpactEvidenceAuthorization,
  ): Promise<ImpactEvidenceResponseV1>;
}

type SnapshotLoader = (investigationId: InvestigationId) => Promise<InvestigationSnapshot | undefined>;
type SnapshotEnricher = (snapshot: InvestigationSnapshot) => InvestigationSnapshot;
type CanonicalIdentityCluster = {
  id: string;
  preferredEntityId?: string;
  entityIds: readonly string[];
};
type InvestigationGraph = InvestigationKnowledgeGraph & {
  identityClusters: readonly CanonicalIdentityCluster[];
  canonicalEntities: readonly IntelligenceEntity[];
  canonicalSubject?: EngineeringIntelligenceInvestigationV1["subject"];
};

const derivedEntityKinds = new Set([
  "application-participation",
  "change-task",
  "physical-attribute",
  "product-context",
  "runtime-process",
  "source-evidence-group",
]);

const requestedKindsByEntityType: Readonly<Record<string, readonly string[]>> = {
  part: ["part", "component", "assembly", "part-occurrence", "source-representation"],
  material: ["material", "material-master", "source-representation"],
  requirement: ["requirement", "requirement-revision", "source-representation"],
  workitem: ["work-item", "workitem", "requirement", "requirement-revision", "source-representation"],
};

function normalizedIdentifier(value: string): string {
  return value.trim().normalize("NFKC").toLocaleLowerCase("en-US");
}

function normalizedEntityType(value: string): string {
  return value.trim().toLocaleLowerCase("en-US").replace(/[\s_-]+/g, "");
}

function entityMatchesRequestedType(entityKind: string, requestedEntityType: string | null | undefined): boolean {
  const kind = entityKind.toLocaleLowerCase("en-US");
  if (!requestedEntityType?.trim()) return !derivedEntityKinds.has(kind);

  const type = normalizedEntityType(requestedEntityType);
  const supportedKinds = requestedKindsByEntityType[type];
  return supportedKinds
    ? supportedKinds.includes(kind)
    : normalizedEntityType(entityKind) === type;
}

function isWindchillPartEntity(entity: IntelligenceEntity): boolean {
  if (entity.provenance.source !== "windchill") return false;
  const kind = entity.kind.toLocaleLowerCase("en-US");
  if (["part", "part-occurrence"].includes(kind)) return true;
  if (kind !== "source-representation") return false;

  const partId = entity.properties["Part ID"];
  const identifiers = [
    entity.provenance.nativeId ?? "",
    partId?.type === "text" ? partId.text ?? "" : "",
  ];
  return identifiers.some((identifier) =>
    /^OR:wt\.part\.WTPart:/i.test(identifier));
}

function canonicalWindchillPartMatchesIdentifier(
  entity: IntelligenceEntity,
  identifierKey: string,
): boolean {
  if (
    entity.provenance.authority !== "source-authoritative" ||
    !isWindchillPartEntity(entity)
  ) {
    return false;
  }

  const partId = entity.properties["Part ID"];
  const partNumber = entity.properties.partNumber;
  const identifiers = [
    entity.id,
    entity.provenance.nativeId ?? "",
    partId?.type === "text" ? partId.text ?? "" : "",
    partNumber?.type === "text" ? partNumber.text ?? "" : "",
  ];
  return identifiers.some((identifier) =>
    normalizedIdentifier(identifier) === identifierKey);
}

function preferredEntityRank(
  entity: InvestigationKnowledgeGraph["entities"][number],
  preferredEntityId: string | undefined,
): number {
  if (entity.id === preferredEntityId) return 0;
  const kind = entity.kind.toLocaleLowerCase("en-US");
  if (kind !== "source-representation") return 1;
  return entity.provenance.authority === "source-authoritative" ? 2 : 3;
}

function logInvestigationEvidenceDiagnostic(event: string, details: Record<string, unknown>): void {
  if (process.env.NODE_ENV === "development") {
    console.info(`[lattice.investigation-evidence.${event}]`, details);
  }
}

const WINDCHILL_PART_OID = /^OR:wt\.part\.WTPart:\d+$/i;

export function createImpactEvidenceService(
  loadSnapshot: SnapshotLoader,
  enrichSnapshot: SnapshotEnricher = ensureInvestigationKnowledgeGraph,
): ImpactEvidenceService {
  async function loadGraph(investigationId: string): Promise<InvestigationGraph> {
    if (!investigationId.trim()) throw new ImpactEvidenceServiceError(400, "Investigation ID is required.");
    const snapshot = await loadSnapshot(investigationId as InvestigationId);
    const snapshotMatches = snapshot?.identity.investigationId === investigationId;
    const canonicalValue = snapshot?.canonical?.value;
    const canonicalIsValid = isEngineeringIntelligenceInvestigationV1(canonicalValue);
    const canonicalInvestigationId = canonicalIsValid ? canonicalValue.investigationId : undefined;
    const storedGraph = canonicalIsValid ? canonicalValue.knowledgeGraph : undefined;
    logInvestigationEvidenceDiagnostic("snapshot-prerequisites", {
      requestedInvestigationId: investigationId,
      snapshotFound: Boolean(snapshot),
      snapshotInvestigationId: snapshot?.identity.investigationId,
      snapshotMatches,
      snapshotRevision: snapshot?.identity.revision,
      snapshotLifecycle: snapshot?.lifecycle,
      acceptedEvidenceCount: snapshot?.acceptedEvidenceIds?.length,
      canonicalPresent: Boolean(snapshot?.canonical),
      canonicalIsValid,
      canonicalRevision: snapshot?.canonical?.revision,
      canonicalInvestigationId,
      canonicalEntityCount: canonicalIsValid ? canonicalValue.entities.length : undefined,
      canonicalRelationshipCount: canonicalIsValid ? canonicalValue.relationships.length : undefined,
      canonicalEvidenceCount: canonicalIsValid ? canonicalValue.evidence.length : undefined,
      canonicalSourceCount: canonicalIsValid ? canonicalValue.sources.length : undefined,
      storedGraphPresent: Boolean(storedGraph),
      storedGraphInvestigationId: storedGraph?.investigationId,
      storedGraphRevision: storedGraph?.snapshotRevision,
    });
    if (!snapshot || !snapshotMatches || !canonicalIsValid) {
      throw new ImpactEvidenceServiceError(404, "Investigation was not found.");
    }

    const enriched = enrichSnapshot(snapshot);
    const canonical = enriched.canonical?.value;
    const graph = isEngineeringIntelligenceInvestigationV1(canonical)
      ? canonical.knowledgeGraph
      : undefined;
    const graphGenerationPath = graph?.derivedOnRead
      ? "derived-on-read"
      : storedGraph
        ? "reused-stored-graph"
        : graph
          ? "enriched-canonical"
          : "unavailable";
    logInvestigationEvidenceDiagnostic("graph-prepared", {
      requestedInvestigationId: investigationId,
      graphGenerationPath,
      graphPresent: Boolean(graph),
      graphInvestigationId: graph?.investigationId,
      graphSnapshotRevision: graph?.snapshotRevision,
      graphEntityCount: graph?.entities.length,
      graphCanonicalRelationshipCount: graph?.canonicalRelationships.length,
      graphResolvedRelationshipCount: graph?.resolvedRelationships.length,
      graphRelationshipEvidenceCount: graph?.relationshipEvidence.length,
      graphImpactPathCount: graph?.impactPaths.length,
      graphImpactChainCount: graph?.impactChains?.length,
    });
    if (!graph || graph.investigationId !== investigationId) {
      logInvestigationEvidenceDiagnostic("conflict", {
        requestedInvestigationId: investigationId,
        conflictReason: !graph ? "authoritative-graph-unavailable" : "graph-investigation-id-mismatch",
        canonicalInvestigationId,
        graphInvestigationId: graph?.investigationId,
        responseBody: { message: "Authoritative impact evidence is unavailable." },
      });
      throw new ImpactEvidenceServiceError(409, "Authoritative impact evidence is unavailable.");
    }
    return {
      ...graph,
      identityClusters: canonicalValue.identityClusters,
      canonicalEntities: canonicalValue.entities,
      canonicalSubject: canonicalValue.subject,
    };
  }

  return {
    async resolveEntity(
      investigationId,
      candidateEntityId,
      authorization,
      requestedApplication,
      requestedEntityType,
    ) {
      const applicationKey = requestedApplication?.trim().toLocaleLowerCase("en-US");
      const isWindchillPartLookup =
        applicationKey === "windchill" &&
        normalizedEntityType(requestedEntityType ?? "") === "part";
      if (!candidateEntityId.trim() && !isWindchillPartLookup) {
        throw new ImpactEvidenceServiceError(400, "Candidate entity ID is required.");
      }
      const graph = await loadGraph(investigationId);
      const identifierKey = normalizedIdentifier(candidateEntityId);
      const subjectRepresentativeLookup = !candidateEntityId.trim() && isWindchillPartLookup;
      const acceptedSubject =
        graph.canonicalSubject &&
        ["verified", "deterministic"].includes(graph.canonicalSubject.confidence)
          ? graph.canonicalSubject
          : undefined;
      const subjectRepresentativeMatches = subjectRepresentativeLookup
        ? graph.canonicalEntities
            .filter((entity) =>
              acceptedSubject !== undefined &&
              acceptedSubjectIncludesEntity(acceptedSubject.candidateIds, entity) &&
              isWindchillPartEntity(entity) &&
              graph.entities.some((graphEntity) => graphEntity.id === entity.id))
        : [];
      const directMatches = subjectRepresentativeLookup
        ? graph.entities.filter((entity) =>
            subjectRepresentativeMatches.some((candidate) => candidate.id === entity.id))
        : graph.entities.filter((entity) =>
            (normalizedIdentifier(entity.id) === identifierKey ||
              normalizedIdentifier(entity.nativeId ?? "") === identifierKey) &&
            (!applicationKey || entity.application?.toLocaleLowerCase("en-US") === applicationKey) &&
            (entityMatchesRequestedType(entity.kind, requestedEntityType) ||
              isWindchillPartLookup &&
              WINDCHILL_PART_OID.test(candidateEntityId) &&
              entity.kind.toLocaleLowerCase("en-US") === "source-representation"),
          );
      const canonicalPartMatches = isWindchillPartLookup && !subjectRepresentativeLookup
        ? graph.canonicalEntities
            .filter((entity) =>
              canonicalWindchillPartMatchesIdentifier(entity, identifierKey))
            .filter((entity) =>
              graph.entities.some((graphEntity) => graphEntity.id === entity.id))
        : [];
      const canonicalPartRecords = canonicalPartMatches.filter(
        (entity) => entity.kind.toLocaleLowerCase("en-US") === "part",
      );
      const preferredCanonicalParts = canonicalPartRecords.length > 0
        ? canonicalPartRecords
        : canonicalPartMatches;
      const canonicalPartIds = new Set(
        preferredCanonicalParts.map((entity) => entity.id),
      );
      const matches = subjectRepresentativeLookup
        ? directMatches
        : canonicalPartIds.size > 0
        ? graph.entities.filter((entity) => canonicalPartIds.has(entity.id))
        : directMatches;
      const clusterByMember = new Map<string, CanonicalIdentityCluster>();
      for (const cluster of graph.identityClusters) {
        for (const entityId of cluster.entityIds) {
          clusterByMember.set(entityId, cluster);
        }
      }

      const candidatesByIdentity = new Map<string, typeof matches>();
      for (const match of matches) {
        const cluster = clusterByMember.get(match.id);
        const identity = cluster ? `cluster:${cluster.id}` : `entity:${match.id}`;
        const members = candidatesByIdentity.get(identity) ?? [];
        members.push(match);
        candidatesByIdentity.set(identity, members);
      }
      const canonicalCandidates = [...candidatesByIdentity.entries()]
        .map(([, members]) => {
          const cluster = clusterByMember.get(members[0].id);
          const entity = [...members].sort((left, right) =>
            preferredEntityRank(left, cluster?.preferredEntityId) -
              preferredEntityRank(right, cluster?.preferredEntityId) ||
            left.id.localeCompare(right.id),
          )[0];
          return {
            identity: cluster?.preferredEntityId &&
              members.some((member) => member.id === cluster.preferredEntityId)
              ? cluster.preferredEntityId
              : entity.id,
            entity,
          };
        })
        .sort((left, right) => left.identity.localeCompare(right.identity));
      const candidateIds = canonicalCandidates.map(candidate => candidate.identity);
      const disposition = canonicalCandidates.length === 1
        ? "Resolved"
        : canonicalCandidates.length > 1
          ? "Ambiguous"
          : "Unresolved";
      const resolved = canonicalCandidates.length === 1 ? canonicalCandidates[0].entity : undefined;
      const entity = resolved
        ? {
            system: resolved.application ?? "unknown",
            entityType: resolved.kind,
            canonicalId: canonicalCandidates[0].identity,
            displayName: resolved.label,
          }
        : undefined;

      return {
        contractVersion: "1.0",
        investigationId,
        requestId: authorization.requestId,
        traceId: authorization.traceId,
        disposition,
        entity,
        candidateIds,
        diagnostics: disposition === "Unresolved"
          ? [subjectRepresentativeLookup
              ? "No accepted Windchill Part representative is available for this subject."
              : "No exact entity ID matched in this investigation."]
          : disposition === "Ambiguous"
            ? [subjectRepresentativeLookup
                ? "The accepted subject contains multiple Windchill Part representatives."
                : "The identifier matched multiple entities in this investigation."]
            : [],
      };
    },

    async retrieveImpactEvidence(investigationId, subjectEntityId, scope, authorization) {
      if (!subjectEntityId.trim()) throw new ImpactEvidenceServiceError(400, "Subject entity ID is required.");
      if (scope.maxHops === null || scope.maxHops < 0 || scope.maxHops > 3 || scope.asOf !== null) {
        throw new ImpactEvidenceServiceError(400, "The requested impact scope is not supported.");
      }
      const graph = await loadGraph(investigationId);
      if (!graph.entities.some((entity) => entity.id === subjectEntityId)) {
        throw new ImpactEvidenceServiceError(404, "Subject entity was not found in this investigation.");
      }

      const selectedRelationships = graph.resolvedRelationships.filter((relationship) =>
        relationshipAllowed(relationship, scope),
      );
      const selectedRelationshipIds = new Set(selectedRelationships.map((relationship) => relationship.id));
      const paths = graph.impactPaths.filter((path) =>
        path.sourceEntityId === subjectEntityId &&
        pathWithinScope(path.relationshipIds, selectedRelationshipIds, scope.maxHops),
      );
      const chains = (graph.impactChains ?? []).filter((chain) =>
        chain.sourceEntityId === subjectEntityId &&
        pathWithinScope(chain.relationshipIds, selectedRelationshipIds, scope.maxHops),
      );
      const referencedRelationshipIds = new Set([
        ...paths.flatMap((path) => path.relationshipIds),
        ...chains.flatMap((chain) => chain.relationshipIds),
      ]);
      const relationships = selectedRelationships
        .filter((relationship) => referencedRelationshipIds.has(relationship.id));
      const evidenceIds = new Set([
        ...relationships.flatMap((relationship) => relationship.evidenceIds),
        ...chains.flatMap((chain) => chain.supportingEvidenceIds),
      ]);
      const sources = graph.relationshipEvidence
        .filter((observation) =>
          evidenceIds.has(observation.id) &&
          observationAllowed(observation, scope),
        )
        .map((observation) => sourceReference(observation, graph.snapshotRevision, authorization));

      const sourceEvidenceIds = new Set(sources.map((source) => source.evidenceId));
      if (
        [...evidenceIds].some((id) => !sourceEvidenceIds.has(id)) ||
        sources.some((source) => !source.provenanceId || !source.provider || !source.authority)
      ) {
        throw new ImpactEvidenceServiceError(409, "Required evidence provenance is incomplete.");
      }

      return {
        investigationId,
        relationships: relationships.map((relationship) => ({
          id: relationship.id,
          sourceEntityId: relationship.sourceEntityId,
          targetEntityId: relationship.targetEntityId,
          forwardType: relationship.forwardType,
          forwardMeaning: relationship.forwardMeaning,
          inverseMeaning: relationship.inverseMeaning,
          status: relationship.status,
          strength: relationship.strength,
          evidenceIds: relationship.evidenceIds,
          citationIds: relationship.citationIds,
        })),
        paths: paths.map((path) => ({
          id: path.id,
          sourceEntityId: path.sourceEntityId,
          targetEntityId: path.targetEntityId,
          entityIds: [path.sourceEntityId, ...path.steps.map((step) => step.toEntityId)],
          relationshipIds: path.relationshipIds,
          steps: path.steps,
          meanings: path.meanings,
          status: path.status,
          strength: path.strength,
          impactEligible: path.impactEligible,
          citationIds: path.citationIds,
        })),
        chains: chains.map((chain) => ({
          id: chain.id,
          sourceEntityId: chain.sourceEntityId,
          impactedEntityId: chain.impactedEntityId,
          relationshipIds: chain.relationshipIds,
          relationshipSequence: chain.relationshipSequence,
          supportingEvidenceIds: chain.supportingEvidenceIds,
          citationIds: chain.citationIds,
          engineeringExplanation: chain.engineeringExplanation,
          confidence: chain.confidence,
          impactRationale: chain.impactRationale,
          status: chain.status,
          strength: chain.strength,
        })),
        sources,
        sourceVersion: String(graph.snapshotRevision),
        ontologyVersion: graph.ontologyVersion,
        authorizationDecisionId: authorization.decisionId,
        requestId: authorization.requestId,
        traceId: authorization.traceId,
      };
    },

    async retrieveInvestigationEvidence(investigationId, authorization) {
      const graph = await loadGraph(investigationId);
      return {
        investigationId,
        relationships: graph.resolvedRelationships.map((relationship) => ({
          id: relationship.id,
          sourceEntityId: relationship.sourceEntityId,
          targetEntityId: relationship.targetEntityId,
          forwardType: relationship.forwardType,
          forwardMeaning: relationship.forwardMeaning,
          inverseMeaning: relationship.inverseMeaning,
          status: relationship.status,
          strength: relationship.strength,
          evidenceIds: relationship.evidenceIds,
          citationIds: relationship.citationIds,
        })),
        paths: graph.impactPaths.map((path) => ({
          id: path.id,
          sourceEntityId: path.sourceEntityId,
          targetEntityId: path.targetEntityId,
          entityIds: [path.sourceEntityId, ...path.steps.map((step) => step.toEntityId)],
          relationshipIds: path.relationshipIds,
          steps: path.steps,
          meanings: path.meanings,
          status: path.status,
          strength: path.strength,
          impactEligible: path.impactEligible,
          citationIds: path.citationIds,
        })),
        chains: (graph.impactChains ?? []).map((chain) => ({
          id: chain.id,
          sourceEntityId: chain.sourceEntityId,
          impactedEntityId: chain.impactedEntityId,
          relationshipIds: chain.relationshipIds,
          relationshipSequence: chain.relationshipSequence,
          supportingEvidenceIds: chain.supportingEvidenceIds,
          citationIds: chain.citationIds,
          engineeringExplanation: chain.engineeringExplanation,
          confidence: chain.confidence,
          impactRationale: chain.impactRationale,
          status: chain.status,
          strength: chain.strength,
        })),
        sources: graph.relationshipEvidence.map((observation) =>
          sourceReference(observation, graph.snapshotRevision, authorization),
        ),
        sourceVersion: String(graph.snapshotRevision),
        ontologyVersion: graph.ontologyVersion,
        authorizationDecisionId: authorization.decisionId,
        requestId: authorization.requestId,
        traceId: authorization.traceId,
      };
    },
  };
}

function sourceReference(
  observation: InvestigationKnowledgeGraph["relationshipEvidence"][number],
  snapshotRevision: number,
  authorization: ImpactEvidenceAuthorization,
): ImpactEvidenceResponseV1["sources"][number] {
  return {
    evidenceId: observation.id,
    sourceType: "ontology-observation",
    sourceSystem: observation.application ?? observation.provider ?? "unknown",
    recordId: observation.entityId,
    revision: String(snapshotRevision),
    location: observation.path ?? null,
    deepLink: null,
    provenanceId: observation.id,
    authorizationDecisionId: authorization.decisionId,
    citationId: observation.citationId ?? null,
    authority: observation.authority ?? "",
    provider: observation.provider ?? "",
    observedAt: observation.observedAt ?? "",
  };
}

function relationshipAllowed(
  relationship: OntologyResolvedRelationship,
  scope: PlmBrainImpactEvidenceRequest["scope"],
): boolean {
  const types = scope.relationshipTypes;
  const systems = scope.sourceSystems;
  return (types.length === 0 || types.includes(relationship.forwardType) || types.includes("*")) &&
    (systems.length === 0 || relationship.evidence.some((item) =>
      (item.application && systems.includes(item.application)) ||
      systems.includes(item.provider),
    ));
}

function observationAllowed(
  observation: { application?: string; provider: string; observedAt: string },
  scope: PlmBrainImpactEvidenceRequest["scope"],
): boolean {
  return (scope.sourceSystems.length === 0 ||
      (observation.application !== undefined && scope.sourceSystems.includes(observation.application)) ||
      scope.sourceSystems.includes(observation.provider));
}

function pathWithinScope(
  relationshipIds: readonly string[],
  allowedRelationshipIds: ReadonlySet<string>,
  maxHops: number | null,
): boolean {
  return relationshipIds.length > 0 &&
    (maxHops === null || relationshipIds.length <= maxHops) &&
    relationshipIds.every((id) => allowedRelationshipIds.has(id));
}
