import "server-only";

import type {
  ApplicationParticipationEvidenceV1,
  EngineeringFactEvidenceV1,
  GenericFactV1,
} from "../../contracts/factual-evidence-v1";
import type {
  EngineeringIntelligenceInvestigationV1,
  EngineeringProvenance,
  IntelligenceEntity,
} from "../../contracts/intelligence-v1";
import { isEngineeringIntelligenceInvestigationV1 } from "../../contracts/intelligence-v1";
import {
  buildRelationshipResolutionResultV1,
  type RelationshipEntityReferenceV1,
  type RelationshipResolutionResultV1,
  type RelationshipResultEnvelopeV1,
  type RelationshipStructuralEdgeReferenceV1,
} from "../../contracts/relationship-result-v1";
import type { InvestigationId } from "../../kernel/contracts/investigation-identity";
import { asInvestigationId } from "../../kernel/contracts/investigation-identity";
import type { InvestigationSnapshot } from "../../kernel/contracts/investigation-snapshot";
import { isAcceptedSnapshot } from "../../kernel/application/source-evidence-projection";
import { ensureInvestigationKnowledgeGraph } from "../../plm-brain/universal/ensure-investigation-knowledge-graph";
import { acceptedSubjectIncludesEntity } from "../../plm-brain/universal/accepted-subject-representative";
import { windchillSapRelationshipCatalog } from "../../plm-brain/universal/catalog/windchill-sap-relationship-catalog";
import { universalRelationshipDefinitions } from "../../plm-brain/universal/catalog/universal-rules";
import {
  projectApplicationParticipation,
  projectStructuredFacts,
} from "./structured-fact-projection";
import {
  normalizeRelationshipType,
  resolveWindchillSapMaterial,
  type WindchillSapMaterialResolution,
} from "./windchill-sap-material-resolver";

export interface FactualEvidenceAuthorization {
  decisionId: string;
  requestId: string;
  traceId: string;
}

export interface FactEvidencePlanV1 {
  requested: boolean;
  linkedEntityIds: readonly string[];
  sourceApplications: readonly string[];
  fieldIds: readonly string[];
  exactIdentifiers: readonly string[];
  reasonCode: string;
  relationshipTraversal?: RelationshipTraversalPlanV1;
}

export interface RelationshipTraversalPlanV1 {
  ruleId: string;
  sourceEntityId: string;
  sourceEntityType: string;
  sourceApplication: string;
  targetApplication: string;
  targetEntityType: string;
  requestedFieldIds: readonly string[];
  resolvedTargetEntityIds?: readonly string[];
}

export interface RelationshipTraversalResultV1 {
  ruleId: string;
  relationshipType: string;
  relationshipBasis: string;
  resolutionStatus: "resolved" | "ambiguous" | "unresolved";
  resolutionMethod: string;
  resolutionScore?: number;
  ambiguityStatus: "ambiguous" | "not-ambiguous";
  candidatesConsidered: readonly {
    entityId: string;
    score?: number;
    matchedFieldPair?: { sourceProperty: string; targetProperty: string };
  }[];
  sourceApplication: string;
  sourceEntityType: string;
  sourceEntityId: string;
  targetApplication: string;
  targetEntityType: string;
  targetEntityIds: readonly string[];
  targetFacts: readonly {
    entityId: string;
    relatedFactEntityIds: readonly string[];
  }[];
  targetFactEntities: readonly {
    targetEntityId: string;
    factEntityIds: readonly string[];
  }[];
  traversalPath: readonly {
    application: string;
    entityType: string;
    entityId?: string;
  }[];
  sourceEvidenceIds: readonly string[];
  requestedFieldIds: readonly string[];
  resolutionDurationMs: number;
}

export interface ApplicationContextPlanV1 {
  requested: boolean;
  linkedEntityIds: readonly string[];
  sourceApplications: readonly string[];
  reasonCode: string;
}

export interface FactualEvidenceSnapshotBinding {
  sourceVersion: string;
  ontologyVersion: string;
}

type FactEvidenceCandidate = Omit<EngineeringFactEvidenceV1, "provenance"> & {
  provenance?: EngineeringProvenance;
};

export interface FactEvidenceServiceResponse {
  contractVersion: "1.0";
  evidence: {
    investigationId: string;
    snapshotRevision: number;
    sourceVersion: string;
    ontologyVersion: string;
    authorizationDecisionId: string;
    requestId: string;
    traceId: string;
    authoritativeEntityIds: readonly string[];
    facts: readonly FactEvidenceCandidate[];
    relationshipTraversals: readonly RelationshipTraversalResultV1[];
    relationshipResults: readonly RelationshipResultEnvelopeV1[];
  };
}

export interface RelationshipResolutionServiceResponse {
  contractVersion: "1.0";
  result: RelationshipResolutionResultV1;
}

export interface ApplicationContextServiceResponse {
  contractVersion: "1.0";
  evidence: {
    investigationId: string;
    snapshotRevision: number;
    sourceVersion: string;
    ontologyVersion: string;
    authorizationDecisionId: string;
    requestId: string;
    traceId: string;
    authoritativeEntityIds: readonly string[];
    participations: readonly ApplicationParticipationEvidenceV1[];
  };
}

export class FactualEvidenceServiceError extends Error {
  constructor(readonly status: 400 | 404 | 409, message: string) {
    super(message);
    this.name = "FactualEvidenceServiceError";
  }
}

type SnapshotLoader = (investigationId: InvestigationId) => Promise<InvestigationSnapshot | undefined>;
type SnapshotEnricher = (snapshot: InvestigationSnapshot) => InvestigationSnapshot;

const containsIgnoreCase = (values: readonly string[], value: string): boolean =>
  values.some((candidate) => candidate.toLowerCase() === value.toLowerCase());

const relationshipEntityReference = (
  entity: IntelligenceEntity,
  canonicalKind = entity.kind,
): RelationshipEntityReferenceV1 => {
  const partId = entity.properties["Part ID"];
  const nativeId = entity.provenance.source === "windchill" && partId?.type === "text"
    ? partId.text
    : entity.provenance.nativeId;
  return {
    application: entity.provenance.source ?? "",
    canonicalKind,
    canonicalId: entity.id,
    ...(nativeId ? { nativeId } : {}),
  };
};

function sourceProvenanceOf(fact: GenericFactV1): EngineeringProvenance | undefined {
  if ("provider" in fact.provenance) return fact.provenance;
  return fact.provenance.source ??
    fact.provenance.entity ??
    fact.provenance.evidence[0]?.provenance;
}

function evidenceIdsOf(fact: GenericFactV1): readonly string[] {
  if (fact.evidenceIds) return fact.evidenceIds;
  if ("evidence" in fact.provenance) {
    return fact.provenance.evidence.map((evidence) => evidence.id);
  }
  return [];
}

function matchesExactIdentifier(fact: GenericFactV1, identifiers: readonly string[]): boolean {
  if (identifiers.length === 0) return true;
  const factIdentifiers = [
    fact.sourceNativeId,
    fact.sourceEntityId,
    sourceProvenanceOf(fact)?.nativeId,
  ].filter((identifier): identifier is string => Boolean(identifier));
  return identifiers.some((identifier) => factIdentifiers.includes(identifier));
}

const isAcceptedRelationshipStatus = (status: string | undefined): boolean =>
  status?.toLowerCase() === "confirmed" || status?.toLowerCase() === "source-explicit";

function relationshipEvidenceFor(
  canonical: EngineeringIntelligenceInvestigationV1,
  sourceEntityId: string,
  targetEntityIds: ReadonlySet<string>,
  ruleId: string,
  acceptedEvidenceIds: readonly string[],
) {
  if (ruleId !== "WC_SAP_PART_MATERIAL") return [];

  const rule = windchillSapRelationshipCatalog.rules.find(
    (candidate) => candidate.ruleId === ruleId,
  );
  const relationshipType = rule?.relationshipKind;
  const relationshipBasis = rule?.relationshipBasis;
  if (relationshipType !== "REPRESENTS_SAME_PRODUCT" ||
      relationshipBasis !== "approved-project-assumption") {
    return [];
  }

  const universalEvidence = (canonical.universalRelationshipEvidence ?? [])
    .filter((evidence) =>
      evidence.ruleId === "WC_PART_TO_SAP_MATERIAL" &&
      isAcceptedRelationshipStatus(evidence.status) &&
      evidence.mechanism !== "domain-owner-approved-pilot" &&
      (evidence.mechanism === "windchill-esi-material-publication" ||
        evidence.mechanism === "governed-enterprise-identity") &&
      evidence.source.application === "windchill" &&
      evidence.source.entityId === sourceEntityId &&
      evidence.target.application === "sap" &&
      targetEntityIds.has(evidence.target.entityId))
    .map((evidence) => ({
      sourceEntityId: evidence.source.entityId,
      targetEntityId: evidence.target.entityId,
      relationshipType,
      relationshipBasis,
      evidenceIds: [evidence.id],
    }));

  const acceptedEvidenceIdSet = new Set(acceptedEvidenceIds);
  const canonicalEvidenceById = new Map(
    canonical.evidence.map((evidence) => [evidence.id, evidence]),
  );
  const canonicalPairEvidence = canonical.relationships
    .filter((relationship) =>
      relationship.kind === "REPRESENTS_SAME_PRODUCT" &&
      relationship.kind === relationshipType &&
      relationship.family === "project-assumption" &&
      relationship.properties.relationshipBasis?.type === "text" &&
      relationship.properties.relationshipBasis.text === relationshipBasis &&
      relationship.sourceEntityId === sourceEntityId &&
      targetEntityIds.has(relationship.targetEntityId) &&
      relationship.evidenceIds.length > 0 &&
      relationship.evidenceIds.every((evidenceId) => {
        const evidence = canonicalEvidenceById.get(evidenceId);
        return acceptedEvidenceIdSet.has(evidenceId) &&
          evidence?.kind === "approved-project-assumption";
      }))
    .map((relationship) => ({
      sourceEntityId: relationship.sourceEntityId,
      targetEntityId: relationship.targetEntityId,
      relationshipType: relationship.kind,
      relationshipBasis,
      evidenceIds: [...relationship.evidenceIds],
    }));

  return [...universalEvidence, ...canonicalPairEvidence];
}

function resolveRelationshipTraversal(
  snapshot: InvestigationSnapshot,
  graph: NonNullable<EngineeringIntelligenceInvestigationV1["knowledgeGraph"]>,
  traversal: RelationshipTraversalPlanV1,
  resolvedTargetEntityIds?: readonly string[],
): {
  result: RelationshipTraversalResultV1;
  resolution: WindchillSapMaterialResolution;
  source?: IntelligenceEntity;
  candidateTargets: readonly IntelligenceEntity[];
  targetEntityIds: readonly string[];
  targetFactEntityIds: readonly string[];
  structuralEdgeReferences: readonly RelationshipStructuralEdgeReferenceV1[];
  stockMetricChildIds: readonly string[];
} {
  const startedAt = Date.now();
  const rule = windchillSapRelationshipCatalog.rules.find(
    (candidate) => candidate.ruleId === traversal.ruleId,
  );
  const canonicalValue = snapshot.canonical?.value;
  const canonical = isEngineeringIntelligenceInvestigationV1(canonicalValue)
    ? canonicalValue
    : undefined;
  const canonicalEntities = canonical?.entities ?? [];
  const graphEntityIds = new Set(graph.entities.map((entity) => entity.id));
  const universalRule = universalRelationshipDefinitions.find(
    (candidate) => candidate.ruleId === "WC_PART_TO_SAP_MATERIAL",
  );
  const resolutionConfig = rule?.resolution;
  const sourceCanonicalKinds = resolutionConfig?.sourceCanonicalKinds ?? [];
  const targetCanonicalKinds = resolutionConfig?.targetCanonicalKinds ?? [];
  const sourceKinds = new Set(sourceCanonicalKinds.map((kind) => kind.toLowerCase()));
  const targetKinds = new Set(targetCanonicalKinds.map((kind) => kind.toLowerCase()));
  const sourceSemanticType = traversal.sourceEntityType.toLowerCase();
  const targetSemanticType = traversal.targetEntityType.toLowerCase();
  const sourceSemanticTypeAllowed = rule?.sourceKinds.some(
    (kind) => kind.toLowerCase() === sourceSemanticType,
  ) === true;
  const targetSemanticTypeAllowed = rule?.targetKinds.some(
    (kind) => kind.toLowerCase() === targetSemanticType,
  ) === true;
  const sourceRepresentationIsValidatedAsPart =
    rule?.ruleId === "WC_SAP_PART_MATERIAL" &&
    traversal.sourceApplication === "windchill" &&
    sourceSemanticType === "part";
  const source = canonicalEntities.find((entity) =>
    entity.id === traversal.sourceEntityId &&
    entity.provenance.source === traversal.sourceApplication &&
    (sourceKinds.has(entity.kind.toLowerCase()) ||
      (sourceRepresentationIsValidatedAsPart &&
        entity.kind.toLowerCase() === "source-representation")) &&
    graphEntityIds.has(entity.id));
  const sourceForResolution = source &&
      sourceRepresentationIsValidatedAsPart &&
      source.kind.toLowerCase() === "source-representation"
    ? { ...source, kind: "part" }
    : source;
  const targets = canonicalEntities.filter((entity) =>
    entity.provenance.source === traversal.targetApplication &&
    targetKinds.has(entity.kind.toLowerCase()) &&
    graphEntityIds.has(entity.id));
  const acceptedSubject = canonical?.subject &&
      (canonical.subject.confidence === "verified" ||
        canonical.subject.confidence === "deterministic")
    ? canonical.subject
    : undefined;
  const sharedSubjectTargetEntityIds = acceptedSubject &&
      sourceForResolution &&
      acceptedSubjectIncludesEntity(
        acceptedSubject.candidateIds,
        sourceForResolution,
      )
    ? targets
        .filter((target) =>
          acceptedSubjectIncludesEntity(acceptedSubject.candidateIds, target))
        .map((target) => target.id)
    : [];
  const supportedRule = rule &&
    rule.joinEligible &&
    rule.sourceApplication === traversal.sourceApplication &&
    rule.targetApplication === traversal.targetApplication &&
    universalRule !== undefined &&
    sourceCanonicalKinds.length > 0 &&
    targetCanonicalKinds.length > 0 &&
    sourceSemanticTypeAllowed &&
    targetSemanticTypeAllowed &&
    rule.relationshipBasis &&
    resolutionConfig;

  const resolution: WindchillSapMaterialResolution = resolvedTargetEntityIds !== undefined
    ? (() => {
        const selectedTargetIds = [...new Set(resolvedTargetEntityIds)]
          .sort((left, right) => left.localeCompare(right));
        const eligibleTargetIds = new Set(targets
          .filter((target) => target.provenance.authority === "source-authoritative")
          .map((target) => target.id));
        if (!sourceForResolution ||
            !supportedRule ||
            selectedTargetIds.length === 0 ||
            selectedTargetIds.some((targetId) => !eligibleTargetIds.has(targetId))) {
          throw new FactualEvidenceServiceError(
            409,
            "The resolved SAP Material targets do not belong to the accepted relationship snapshot.",
          );
        }
        return {
          status: "resolved",
          resolutionMethod: "none",
          targetEntityIds: selectedTargetIds,
          resolutionScore: null,
          resolutionPolicyVersion: windchillSapRelationshipCatalog.version,
          candidates: selectedTargetIds.map((targetEntityId) => ({
            targetEntityId,
            supportingEvidenceIds: [],
            disposition: "selected" as const,
          })),
          ambiguityStatus: "not-ambiguous",
          supportingEvidenceIds: [],
        };
      })()
    : sourceForResolution && supportedRule
    ? resolveWindchillSapMaterial(
        sourceForResolution,
        targets,
        relationshipEvidenceFor(
          canonical as EngineeringIntelligenceInvestigationV1,
          sourceForResolution.id,
          new Set(targets.map((target) => target.id)),
          rule.ruleId,
          snapshot.acceptedEvidenceIds,
        ),
        {
          ruleId: rule.ruleId,
          relationshipType: rule.relationshipKind,
          relationshipBasis: rule.relationshipBasis,
          sourceCanonicalKinds: [...sourceCanonicalKinds],
          targetCanonicalKinds: [...targetCanonicalKinds],
          exactIdentityFieldPairs: [...resolutionConfig.exactIdentityFieldPairs],
          preferredProductIdProperty: resolutionConfig.preferredProductIdProperty,
          fuzzyIdentityFieldPairs: [...resolutionConfig.fuzzyIdentityFieldPairs],
          minimumFuzzyScore: resolutionConfig.minimumFuzzyScore,
          ambiguityScoreDelta: resolutionConfig.ambiguityScoreDelta,
        },
        sharedSubjectTargetEntityIds,
      )
    : {
        status: "unresolved" as const,
        resolutionMethod: "none" as const,
        targetEntityIds: [],
        resolutionScore: null,
        resolutionPolicyVersion: windchillSapRelationshipCatalog.version,
        candidates: [],
        ambiguityStatus: "not-ambiguous" as const,
        supportingEvidenceIds: [],
      };

  const resolutionDurationMs = Math.max(0, Date.now() - startedAt);
  const sourceEvidenceIds = new Set<string>();
  const acceptedEvidenceIds = new Set(snapshot.acceptedEvidenceIds);
  if (canonical && isEngineeringIntelligenceInvestigationV1(canonical)) {
    for (const evidence of canonical.evidence) {
      if (acceptedEvidenceIds.has(evidence.id) &&
          evidence.provenance.source === traversal.sourceApplication &&
          evidence.provenance.artifactReference === traversal.sourceEntityId) {
        sourceEvidenceIds.add(evidence.id);
      }
    }
  }
  for (const evidenceId of resolution.supportingEvidenceIds) {
    sourceEvidenceIds.add(evidenceId);
  }

  const targetEntityIds = resolution.status === "resolved"
    ? resolution.targetEntityIds.filter((entityId) =>
        targets.some((target) => target.id === entityId))
    : [];
  const targetFactEntitiesById = new Map(
    targetEntityIds.map((targetEntityId) => [
      targetEntityId,
      new Set([targetEntityId]),
    ]),
  );
  const relatedFactEntityIdsByTargetId = new Map(
    targetEntityIds.map((targetEntityId) => [targetEntityId, new Set<string>()]),
  );
  const structuralEdgeReferences: RelationshipStructuralEdgeReferenceV1[] = [];
  const includesStockFacts = traversal.requestedFieldIds.some((fieldId) =>
    fieldId.toLowerCase().startsWith("sap.stock."));
  if (includesStockFacts && canonical && isEngineeringIntelligenceInvestigationV1(canonical)) {
    const entitiesById = new Map(canonical.entities.map((entity) => [entity.id, entity]));
    const graphRelationshipIds = new Set(
      graph.canonicalRelationships.map((relationship) => relationship.id),
    );
    for (const relationship of canonical.relationships) {
      if (relationship.family !== "structure" ||
          !graphRelationshipIds.has(relationship.id) ||
          !targetEntityIds.includes(relationship.sourceEntityId)) {
        continue;
      }
      const parent = entitiesById.get(relationship.sourceEntityId);
      const child = entitiesById.get(relationship.targetEntityId);
      if (parent?.provenance.source === traversal.targetApplication &&
          targetKinds.has(parent.kind.toLowerCase()) &&
          child?.provenance.source === traversal.targetApplication &&
          child.kind.toLowerCase() === "stock-metric" &&
          graphEntityIds.has(child.id)) {
        targetFactEntitiesById.get(parent.id)?.add(child.id);
        relatedFactEntityIdsByTargetId.get(parent.id)?.add(child.id);
        structuralEdgeReferences.push({
          edgeId: relationship.id,
          sourceEntityId: relationship.sourceEntityId,
          targetEntityId: relationship.targetEntityId,
          relationshipKind: relationship.kind,
          evidenceIds: relationship.evidenceIds,
        });
      }
    }
    for (const targetEntityId of targetEntityIds) {
      const material = entitiesById.get(targetEntityId);
      const materialNativeId = material?.provenance.nativeId?.trim();
      if (material?.provenance.source !== "sap" || !materialNativeId) continue;

      for (const stockMetric of canonical.entities) {
        if (
          stockMetric.provenance.source === "sap" &&
          stockMetric.kind.toLowerCase() === "stock-metric" &&
          stockMetric.provenance.nativeId?.startsWith(`${materialNativeId}:`) &&
          graphEntityIds.has(stockMetric.id)
        ) {
          targetFactEntitiesById.get(material.id)?.add(stockMetric.id);
          relatedFactEntityIdsByTargetId.get(material.id)?.add(stockMetric.id);
        }
      }
    }
  }
  const targetFacts = [...relatedFactEntityIdsByTargetId].map(
    ([entityId, relatedFactEntityIds]) => ({
      entityId,
      relatedFactEntityIds: [...relatedFactEntityIds].sort(),
    }),
  );
  const targetFactEntities = [...targetFactEntitiesById].map(
    ([targetEntityId, factEntityIds]) => ({
      targetEntityId,
      factEntityIds: [...factEntityIds],
    }),
  );
  const targetFactEntityIds = new Set(
    targetFactEntities.flatMap((entry) => entry.factEntityIds),
  );
  const stockMetricChildIds = [...new Set(
    targetFactEntities.flatMap((entry) => entry.factEntityIds)
      .filter((entityId) => !targetEntityIds.includes(entityId)),
  )];
  return {
    targetEntityIds,
    targetFactEntityIds: [...targetFactEntityIds],
    resolution,
    source,
    candidateTargets: targets,
    structuralEdgeReferences,
    stockMetricChildIds,
    result: {
      ruleId: traversal.ruleId,
      relationshipType: rule?.relationshipKind ?? "",
      relationshipBasis: rule?.relationshipBasis ?? "",
      resolutionStatus: resolution.status,
      resolutionMethod: resolution.resolutionMethod,
      ...(resolution.resolutionScore !== null
        ? { resolutionScore: resolution.resolutionScore }
        : {}),
      ambiguityStatus: resolution.ambiguityStatus,
      candidatesConsidered: resolution.candidates.map((candidate) => ({
        entityId: candidate.targetEntityId,
        score: candidate.score,
        ...(candidate.matchedFieldPair
          ? { matchedFieldPair: candidate.matchedFieldPair }
          : {}),
      })),
      sourceApplication: traversal.sourceApplication,
      sourceEntityType: traversal.sourceEntityType,
      sourceEntityId: traversal.sourceEntityId,
      targetApplication: traversal.targetApplication,
      targetEntityType: traversal.targetEntityType,
      targetEntityIds,
      targetFacts,
      targetFactEntities,
      traversalPath: [
        {
          application: traversal.sourceApplication,
          entityType: traversal.sourceEntityType,
          ...(source ? { entityId: source.id } : {}),
        },
        ...targetEntityIds.map((entityId) => ({
          application: traversal.targetApplication,
          entityType: traversal.targetEntityType,
          entityId,
        })),
        ...[...targetFactEntityIds]
          .filter((entityId) => !targetEntityIds.includes(entityId))
          .map((entityId) => ({
            application: traversal.targetApplication,
            entityType: "stock-metric",
            entityId,
          })),
      ],
      sourceEvidenceIds: [...sourceEvidenceIds].sort(),
      requestedFieldIds: [...traversal.requestedFieldIds],
      resolutionDurationMs,
    },
  };
}

export function createFactualEvidenceService(
  loadSnapshot: SnapshotLoader,
  enrichSnapshot: SnapshotEnricher = ensureInvestigationKnowledgeGraph,
) {
  async function loadBoundSnapshot(
    investigationId: string,
    binding: FactualEvidenceSnapshotBinding | undefined,
  ) {
    if (!investigationId.trim()) {
      throw new FactualEvidenceServiceError(404, "Investigation was not found.");
    }

    const snapshot = await loadSnapshot(asInvestigationId(investigationId));
    if (!snapshot ||
        String(snapshot.identity.investigationId) !== investigationId ||
        !snapshot.canonical ||
        !isEngineeringIntelligenceInvestigationV1(snapshot.canonical.value)) {
      throw new FactualEvidenceServiceError(404, "Investigation was not found.");
    }

    const enriched = enrichSnapshot(snapshot);
    if (!isAcceptedSnapshot(enriched)) {
      throw new FactualEvidenceServiceError(409, "The current accepted investigation snapshot is unavailable.");
    }

    const graph = enriched.canonical.value.knowledgeGraph;
    if (!graph ||
        graph.investigationId !== investigationId ||
        binding !== undefined &&
          (binding.sourceVersion !== String(graph.snapshotRevision) ||
           binding.ontologyVersion !== graph.ontologyVersion)) {
      throw new FactualEvidenceServiceError(409, "The factual evidence snapshot does not match the authorized graph snapshot.");
    }

    return { snapshot: enriched, graph };
  }

  return {
    async resolveRelationship(
      investigationId: string,
      plan: RelationshipTraversalPlanV1,
      binding: FactualEvidenceSnapshotBinding | undefined,
      authorization: FactualEvidenceAuthorization,
    ): Promise<RelationshipResolutionServiceResponse> {
      const { snapshot, graph } = await loadBoundSnapshot(investigationId, binding);
      const traversal = resolveRelationshipTraversal(snapshot, graph, plan);
      const rule = windchillSapRelationshipCatalog.rules.find(
        (candidate) => candidate.ruleId === plan.ruleId,
      );
      const result = buildRelationshipResolutionResultV1({
        source: traversal.source
          ? relationshipEntityReference(traversal.source, plan.sourceEntityType)
          : {
              application: plan.sourceApplication,
              canonicalKind: plan.sourceEntityType,
              canonicalId: plan.sourceEntityId,
            },
        relationship: {
          canonicalType: normalizeRelationshipType(
            traversal.result.relationshipType,
          ),
          direction: rule?.direction ?? "",
          catalogRuleId: traversal.result.ruleId,
          catalogVersion: windchillSapRelationshipCatalog.version,
          basis: traversal.result.relationshipBasis,
        },
        candidateTargets: traversal.candidateTargets.map((entity) =>
          relationshipEntityReference(entity, plan.targetEntityType),
        ),
        resolution: traversal.resolution,
        investigationId,
        snapshotRevision: graph.snapshotRevision,
        sourceVersion: String(graph.snapshotRevision),
        ontologyVersion: graph.ontologyVersion,
        authorizationDecisionId: authorization.decisionId,
        requestId: authorization.requestId,
        traceId: authorization.traceId,
      });

      return { contractVersion: "1.0", result };
    },

    async retrieveFacts(
      investigationId: string,
      plan: FactEvidencePlanV1,
      binding: FactualEvidenceSnapshotBinding | undefined,
      authorization: FactualEvidenceAuthorization,
    ): Promise<FactEvidenceServiceResponse> {
      const { snapshot, graph } = await loadBoundSnapshot(investigationId, binding);
      const projection = projectStructuredFacts(snapshot);
      const graphEntityIds = new Set(graph.entities.map((entity) => entity.id));
      const relatedChangeEntityIds = new Set<string>();
      const changePathRelationshipIds = new Set<string>();
      if (plan.linkedEntityIds.length > 0) {
        const selectedPartEntityIds = new Set(
          graph.entities
            .filter((entity) =>
              plan.linkedEntityIds.includes(entity.id) ||
              plan.linkedEntityIds.includes(entity.nativeId ?? ""))
            .map((entity) => entity.id),
        );
        const representationEntityIds = new Set(selectedPartEntityIds);
        for (const relationship of graph.canonicalRelationships) {
          if (relationship.type === "represented-by" &&
              selectedPartEntityIds.has(relationship.sourceEntityId)) {
            representationEntityIds.add(relationship.targetEntityId);
            changePathRelationshipIds.add(relationship.id);
          }
        }
        const noticeEntityIds = new Set<string>();
        for (const relationship of graph.canonicalRelationships) {
          if (relationship.type === "affected-by" &&
              representationEntityIds.has(relationship.sourceEntityId)) {
            noticeEntityIds.add(relationship.targetEntityId);
            changePathRelationshipIds.add(relationship.id);
          }
        }
        for (const relationship of graph.canonicalRelationships) {
          if (relationship.type === "implements" &&
              noticeEntityIds.has(relationship.sourceEntityId)) {
            relatedChangeEntityIds.add(relationship.targetEntityId);
            changePathRelationshipIds.add(relationship.id);
          }
        }
        noticeEntityIds.forEach((entityId) => relatedChangeEntityIds.add(entityId));
      }
      if (plan.relationshipTraversal &&
          (!plan.relationshipTraversal.resolvedTargetEntityIds ||
           plan.relationshipTraversal.resolvedTargetEntityIds.length === 0)) {
        throw new FactualEvidenceServiceError(
          400,
          "Fact retrieval requires pre-resolved relationship target IDs.",
        );
      }
      const relationshipTraversal = plan.relationshipTraversal
        ? resolveRelationshipTraversal(
            snapshot,
            graph,
            plan.relationshipTraversal,
            plan.relationshipTraversal.resolvedTargetEntityIds,
          )
        : undefined;
      const baseFacts = relationshipTraversal
        ? projection.facts.filter((fact) =>
            relationshipTraversal.targetFactEntityIds.includes(fact.sourceEntityId) &&
            containsIgnoreCase(
              plan.relationshipTraversal?.requestedFieldIds ?? [],
              fact.fieldId,
            ) &&
            containsIgnoreCase(
              [plan.relationshipTraversal?.targetApplication ?? ""],
              fact.sourceApplication,
            ))
        : projection.facts.filter((fact) => {
            const isChangeFact =
              fact.fieldId.startsWith("windchill.change-notice.") ||
              fact.fieldId.startsWith("windchill.change-task.");
            const matchesChangeFactScope = plan.linkedEntityIds.length === 0 ||
              (isChangeFact
                ? relatedChangeEntityIds.has(fact.sourceEntityId) ||
                  relatedChangeEntityIds.has(fact.subjectId ?? "")
                : plan.linkedEntityIds.includes(fact.subjectId ?? "") ||
                  plan.linkedEntityIds.includes(fact.sourceEntityId));
            return (plan.fieldIds.length === 0 || containsIgnoreCase(plan.fieldIds, fact.fieldId)) &&
              (plan.sourceApplications.length === 0 ||
               containsIgnoreCase(plan.sourceApplications, fact.sourceApplication)) &&
              (isChangeFact ||
               matchesExactIdentifier(fact, plan.exactIdentifiers)) &&
              matchesChangeFactScope;
          });
      const facts = baseFacts.map((fact) => ({
          ...fact,
          snapshotRevision: graph.snapshotRevision,
          evidenceIds: evidenceIdsOf(fact),
          authorizationDecisionId: authorization.decisionId,
          provenance: sourceProvenanceOf(fact),
        }));
      return {
        contractVersion: "1.0",
        evidence: {
          investigationId,
          snapshotRevision: graph.snapshotRevision,
          sourceVersion: String(graph.snapshotRevision),
          ontologyVersion: graph.ontologyVersion,
          authorizationDecisionId: authorization.decisionId,
          requestId: authorization.requestId,
          traceId: authorization.traceId,
          authoritativeEntityIds: [...new Set(
            facts
              .map((fact) => fact.sourceEntityId)
              .filter((entityId) => graphEntityIds.has(entityId)),
          )],
          facts,
          relationshipTraversals: plan.fieldIds.some((fieldId) =>
            fieldId.startsWith("windchill.change-notice.") ||
            fieldId.startsWith("windchill.change-task.")
          )
            ? graph.canonicalRelationships
                .filter((relationship) => changePathRelationshipIds.has(relationship.id))
                .map((relationship) => {
                  const source = graph.entities.find((entity) => entity.id === relationship.sourceEntityId);
                  const target = graph.entities.find((entity) => entity.id === relationship.targetEntityId);
                  const sourceEntityId = plan.linkedEntityIds.includes(relationship.sourceEntityId)
                    ? relationship.sourceEntityId
                    : source?.nativeId ?? relationship.sourceEntityId;
                  const targetEntityId = target?.nativeId ?? relationship.targetEntityId;
                  return {
                    ruleId: relationship.type === "represented-by"
                      ? "WC_PART_REPRESENTATION"
                      : relationship.type === "affected-by"
                        ? "WC_PART_CHANGE_NOTICE"
                        : "WC_CHANGE_NOTICE_TASK",
                    relationshipType: relationship.type,
                    relationshipBasis: "accepted-canonical-relationship",
                    resolutionStatus: "resolved",
                    resolutionMethod: "accepted-canonical-relationship",
                    ambiguityStatus: "not-ambiguous",
                    candidatesConsidered: [],
                    sourceApplication: source?.application ?? "windchill",
                    sourceEntityType: source?.kind ?? "entity",
                    sourceEntityId,
                    targetApplication: target?.application ?? "windchill",
                    targetEntityType: target?.kind ?? "entity",
                    targetEntityIds: [target?.nativeId ?? relationship.targetEntityId],
                    targetFacts: [],
                    targetFactEntities: [],
                    traversalPath: [
                      ...(source ? [{
                        application: source.application ?? "windchill",
                        entityType: source.kind,
                        entityId: sourceEntityId,
                      }] : []),
                      ...(target ? [{
                        application: target.application ?? "windchill",
                        entityType: target.kind,
                        entityId: targetEntityId,
                      }] : []),
                    ],
                    sourceEvidenceIds: [...relationship.evidenceIds],
                    requestedFieldIds: [...plan.fieldIds],
                    resolutionDurationMs: 0,
                  };
                })
            : [],
          relationshipResults: [],
        },
      };
    },

    async retrieveApplicationContext(
      investigationId: string,
      plan: ApplicationContextPlanV1,
      binding: FactualEvidenceSnapshotBinding | undefined,
      authorization: FactualEvidenceAuthorization,
    ): Promise<ApplicationContextServiceResponse> {
      const { snapshot, graph } = await loadBoundSnapshot(investigationId, binding);
      const graphEntityIds = new Set(graph.entities.map((entity) => entity.id));
      const participations = projectApplicationParticipation(snapshot)
        .filter((participation) =>
          (plan.sourceApplications.length === 0 ||
            containsIgnoreCase(plan.sourceApplications, participation.sourceApplication)) &&
          (plan.linkedEntityIds.length === 0 ||
            participation.canonicalEntityIds.some((id) => plan.linkedEntityIds.includes(id)))
        )
        .map((participation) => ({
          ...participation,
          authorizationDecisionId: authorization.decisionId,
        }));

      return {
        contractVersion: "1.0",
        evidence: {
          investigationId,
          snapshotRevision: graph.snapshotRevision,
          sourceVersion: String(graph.snapshotRevision),
          ontologyVersion: graph.ontologyVersion,
          authorizationDecisionId: authorization.decisionId,
          requestId: authorization.requestId,
          traceId: authorization.traceId,
          authoritativeEntityIds: [...new Set(
            participations.flatMap((participation) =>
              participation.canonicalEntityIds.filter((entityId) => graphEntityIds.has(entityId)),
            ),
          )],
          participations,
        },
      };
    },
  };
}
