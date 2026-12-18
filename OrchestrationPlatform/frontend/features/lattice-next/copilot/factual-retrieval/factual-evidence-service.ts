import "server-only";

import type {
  ApplicationParticipationEvidenceV1,
  EngineeringFactEvidenceV1,
  GenericFactV1,
  WindchillCodebeamerRelationshipMappingEvidenceV1,
  WindchillCodebeamerRelationshipResolutionEvidenceV1,
  WindchillConfigitRelationshipMappingEvidenceV1,
  WindchillConfigitRelationshipResolutionEvidenceV1,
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
  isSourceWindchillPartEndpoint,
  resolveWindchillSapFactScope,
} from "./windchill-sap-relationship-resolver";
import type {
  WindchillSapRelationshipMatch,
  WindchillSapFactScopeResolutionState,
  WindchillSapFuzzyCandidate,
} from "./windchill-sap-relationship-resolver";
import {
  resolveWindchillCodebeamerFactScope,
} from "./windchill-codebeamer-relationship-resolver";
import { windchillCodebeamerRelationshipCatalog } from "./windchill-codebeamer-relationship-catalog";
import {
  resolveWindchillConfigitFactScope,
} from "./windchill-configit-relationship-resolver";
import { windchillConfigitRelationshipCatalog } from "./windchill-configit-relationship-catalog";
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

export interface WindchillSapRelationshipMappingEvidence {
  mappingId: string;
  ruleId: string;
  sourceApplication: "windchill";
  sourceEntityId: string;
  targetApplication: "sap";
  targetEntityId: string;
  resolutionMethod: WindchillSapRelationshipMatch["matchMethod"] | "causal-inference";
  fuzzyScore?: number;
  sourceFieldPath: string;
  targetFieldPath: string;
  sourceValue: string;
  targetValue: string;
  sourceEvidenceIds: readonly string[];
  targetEvidenceIds: readonly string[];
  sourceCitationIds: readonly string[];
  targetCitationIds: readonly string[];
  evidenceIds: readonly string[];
  citationIds: readonly string[];
  catalogVersion: string;
  resolverVersion: string;
  provenance: {
    source: string;
    provider: string;
    nativeId?: string;
    nativeRevision: string;
    artifactReference: string;
    observedAt: string;
    authority: "source-authoritative";
  };
  investigationId: string;
  snapshotRevision: number;
  sourceVersion: string;
  ontologyVersion: string;
  authorizationDecisionId: string;
  requestId: string;
  traceId: string;
}

export interface WindchillSapRelationshipResolutionEvidence {
  resolutionState: WindchillSapFactScopeResolutionState;
  candidateEntityIds: readonly string[];
  fuzzyCandidates: readonly WindchillSapFuzzyCandidate[];
  catalogVersion: string;
  resolverVersion: string;
}

export interface WindchillCodebeamerMappingEvidence
  extends WindchillCodebeamerRelationshipMappingEvidenceV1 {
  provenance: {
    source: string;
    provider: string;
    nativeId?: string;
    nativeRevision: string;
    artifactReference: string;
    observedAt: string;
    authority: "source-authoritative";
  };
  investigationId: string;
  snapshotRevision: number;
  sourceVersion: string;
  ontologyVersion: string;
  authorizationDecisionId: string;
  requestId: string;
  traceId: string;
}

export interface WindchillConfigitMappingEvidence
  extends WindchillConfigitRelationshipMappingEvidenceV1 {
  provenance: {
    source: string;
    provider: string;
    nativeId?: string;
    nativeRevision: string;
    artifactReference: string;
    observedAt: string;
    authority: "source-authoritative";
  };
  investigationId: string;
  snapshotRevision: number;
  sourceVersion: string;
  ontologyVersion: string;
  authorizationDecisionId: string;
  requestId: string;
  traceId: string;
}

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
    relationshipMappings: readonly (
      | WindchillSapRelationshipMappingEvidence
      | WindchillCodebeamerMappingEvidence
      | WindchillConfigitMappingEvidence
    )[];
    relationshipResolution: WindchillSapRelationshipResolutionEvidence;
    windchillCodebeamerRelationshipMappings: readonly WindchillCodebeamerMappingEvidence[];
    windchillCodebeamerRelationshipResolution: WindchillCodebeamerRelationshipResolutionEvidenceV1;
    windchillConfigitRelationshipMappings: readonly WindchillConfigitMappingEvidence[];
    windchillConfigitRelationshipResolution: WindchillConfigitRelationshipResolutionEvidenceV1;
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

const unique = (values: readonly string[]): readonly string[] =>
  [...new Set(values.filter(Boolean))].sort();

const evidenceCitationId = (evidenceId: string): string =>
  `cite:evidence:${encodeURIComponent(evidenceId)}`;

function endpointLineage(
  edgeEvidenceId: string,
  entity: IntelligenceEntity | undefined,
  observationAttributePath: string,
  observationValue: string,
  projectedFacts: readonly GenericFactV1[],
) {
  const facts = projectedFacts.filter((fact) =>
    fact.sourceEntityId === entity?.id &&
    hasAuthoritativeFactEvidence(fact) &&
    String(fact.exactSourceValue).trim() === observationValue.trim());
  const metadata = entity
    ? Object.values(entity.sourceFieldMetadata ?? {}).flat().filter((candidate) =>
        candidate.sourceFieldName === observationAttributePath ||
        candidate.sourceFieldName.endsWith(observationAttributePath.split(".").pop() ?? "") ||
        String(candidate.sourceValue).trim() === observationValue.trim())
    : [];
  const evidenceIds = unique([
    edgeEvidenceId,
    ...facts.flatMap(evidenceIdsOf),
  ]);
  const citationIds = unique([
    evidenceCitationId(edgeEvidenceId),
    ...facts.flatMap((fact) => fact.citationIds),
    ...metadata.flatMap((candidate) => candidate.citationIds),
  ]);
  return { evidenceIds, citationIds };
}

const hasMatchProof = (match: WindchillSapRelationshipMatch): boolean =>
  match.sourceEvidenceIds.length > 0 &&
  match.targetEvidenceIds.length > 0 &&
  match.sourceCitationIds.length > 0 &&
  match.targetCitationIds.length > 0;

const sourceAuthoritative = (entity: IntelligenceEntity | undefined): boolean =>
  entity?.assertion === "fact" &&
  entity.provenance.authority === "source-authoritative";

const scalarString = (value: unknown): string | undefined =>
  typeof value === "string" || typeof value === "number"
    ? String(value)
    : undefined;

function containsTrimmedExactValue(value: unknown, expected: string): boolean {
  if (Array.isArray(value)) {
    return value.some((item) => containsTrimmedExactValue(item, expected));
  }
  return scalarString(value)?.trim() === expected.trim();
}

function referenceValues(value: unknown): readonly string[] {
  if (Array.isArray(value)) {
    return value.flatMap(referenceValues);
  }
  if (value !== null && typeof value === "object") {
    const record = value as Record<string, unknown>;
    return [
      record.id,
      record.entityId,
      record.canonicalEntityId,
      record.canonicalId,
      record.targetEntityId,
      record.nativeId,
      record.oid,
    ]
      .flatMap(referenceValues);
  }
  const text = scalarString(value)?.trim();
  if (!text) return [];
  if (text.startsWith("[") || text.startsWith("{")) {
    try {
      return referenceValues(JSON.parse(text));
    } catch {
      return [text];
    }
  }
  return [text];
}

function isAffectedPartsFact(fact: GenericFactV1): boolean {
  return fact.sourceApplication === "windchill" &&
    (fact.fieldId === "windchill.change-notice.affected-parts" ||
     /affected.?parts/i.test(fact.sourceFieldName));
}

function isChangeNoticeNumberFact(fact: GenericFactV1): boolean {
  return fact.sourceApplication === "windchill" &&
    (fact.fieldId === "windchill.change-notice.number" ||
     fact.canonicalEntityKind === "change-notice" &&
       fact.sourceFieldName === "number");
}

function isMaterialDocumentFact(fact: GenericFactV1): boolean {
  return fact.sourceApplication === "sap" &&
    fact.fieldId === "sap.material-movement.material-document";
}

function isMaterialNumberFact(fact: GenericFactV1): boolean {
  return fact.sourceApplication === "sap" &&
    (fact.fieldId === "sap.material-movement.material-number" ||
     fact.sourceFieldName === "materialNumber");
}

function stockMetricMaterialNumber(fact: GenericFactV1): string | undefined {
  if (fact.canonicalEntityKind !== "stock-metric") return undefined;
  const nativeId = fact.sourceNativeId ?? sourceProvenanceOf(fact)?.nativeId;
  const separator = nativeId?.indexOf(":") ?? -1;
  if (separator <= 0) return undefined;
  return nativeId?.slice(0, separator).trim() || undefined;
}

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

function hasAuthoritativeFactEvidence(fact: GenericFactV1): boolean {
  return fact.sourceAuthority === "source-authoritative" &&
    evidenceIdsOf(fact).length > 0 &&
    fact.citationEligible &&
    fact.citationIds.length > 0;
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

  const acceptedEvidenceIdSet = new Set(acceptedEvidenceIds);
  const universalEvidence = (canonical.universalRelationshipEvidence ?? [])
    .filter((evidence) =>
      evidence.ruleId === "WC_PART_TO_SAP_MATERIAL" &&
      acceptedEvidenceIdSet.has(evidence.id) &&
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

type AcceptedUniversalEdge = NonNullable<
  EngineeringIntelligenceInvestigationV1["universalRelationshipEvidence"]
>[number];

type CrossApplicationPathApplication = "sap" | "configit" | "codebeamer";
type CrossApplicationPathPair = readonly [
  CrossApplicationPathApplication,
  CrossApplicationPathApplication,
];

function requestedCrossApplicationPathPair(
  sourceApplications: readonly string[],
): CrossApplicationPathPair | undefined {
  const applications = [...new Set(sourceApplications.map((application) =>
    application.trim().toLowerCase(),
  ))].sort();
  const pairs: readonly CrossApplicationPathPair[] = [
    ["configit", "sap"],
    ["codebeamer", "configit"],
    ["codebeamer", "sap"],
  ];
  return pairs.find((pair) =>
    pair.every((application) => applications.includes(application)) &&
    applications.every((application) =>
      application === "windchill" || pair.includes(application as CrossApplicationPathApplication),
    ),
  );
}

type UniversalEdgeFieldWiring = {
  sourcePath: string;
  targetPath: string;
  sourceFieldNames: readonly string[];
  targetFieldNames: readonly string[];
};

function approvedUniversalEdgeFieldWiring(
  edge: AcceptedUniversalEdge,
): UniversalEdgeFieldWiring | undefined {
  if (edge.ruleId === "WC_PART_TO_SAP_MATERIAL") {
    if (edge.mechanism === "windchill-esi-material-publication") {
      return {
        sourcePath: "properties.esiMaterialNumber",
        targetPath: "properties.materialNumber",
        sourceFieldNames: ["esiMaterialNumber"],
        targetFieldNames: ["materialNumber"],
      };
    }
    if (edge.mechanism === "governed-enterprise-identity") {
      const sourceFieldName = edge.source.attributePath === "properties.partNumber"
        ? "partNumber"
        : edge.source.attributePath === "properties.preferredProductId"
          ? "preferredProductId"
          : edge.source.attributePath === "properties.enterpriseIdentity"
            ? "enterpriseIdentity"
            : undefined;
      const targetFieldName = sourceFieldName === "partNumber"
        ? "materialNumber"
        : sourceFieldName;
      if (!sourceFieldName || edge.target.attributePath !== `properties.${targetFieldName}`) {
        return undefined;
      }
      return {
        sourcePath: `properties.${sourceFieldName}`,
        targetPath: `properties.${targetFieldName}`,
        sourceFieldNames: sourceFieldName === "partNumber"
          ? ["partNumber", "number", "requirements.part.number", "versions.number", "windchill.sourceMetadata.partNumber"]
          : [sourceFieldName],
        targetFieldNames: [targetFieldName],
      };
    }
  }
  if (edge.ruleId === "WC_PART_TO_CONFIGIT_MODEL") {
    if (edge.mechanism === "configit-plm-component-reference" &&
        edge.source.attributePath === "properties.partNumber" &&
        edge.target.attributePath === "properties.plmComponentReferences") {
      return {
        sourcePath: "properties.partNumber",
        targetPath: "properties.plmComponentReferences",
        sourceFieldNames: ["partNumber", "number", "requirements.part.number", "versions.number", "windchill.sourceMetadata.partNumber"],
        targetFieldNames: ["plmComponentReferences"],
      };
    }
    if (edge.mechanism === "governed-product-context" &&
        edge.source.attributePath === "properties.productContextId" &&
        edge.target.attributePath === "properties.productContextId") {
      return {
        sourcePath: "properties.productContextId",
        targetPath: "properties.productContextId",
        sourceFieldNames: ["productContextId"],
        targetFieldNames: ["productContextId"],
      };
    }
  }
  if (edge.ruleId === "WC_PART_TO_CB_REQUIREMENT" &&
      edge.source.attributePath === "properties.windchillResourceUri") {
    const targetFieldName = edge.mechanism === "codebeamer-oslc-trace-link"
      ? "oslcTraceLinkTargetUris"
      : edge.mechanism === "codebeamer-reference-field"
        ? "externalReferences"
        : undefined;
    if (!targetFieldName || edge.target.attributePath !== `properties.${targetFieldName}`) {
      return undefined;
    }
    return {
      sourcePath: "properties.windchillResourceUri",
      targetPath: `properties.${targetFieldName}`,
      sourceFieldNames: ["windchillResourceUri"],
      targetFieldNames: [targetFieldName],
    };
  }
  return undefined;
}

function endpointHasExactAuthoritativeFieldValue(
  entity: IntelligenceEntity | undefined,
  fieldNames: readonly string[],
  value: string,
  facts: readonly GenericFactV1[],
): boolean {
  if (!entity || !sourceAuthoritative(entity) || !value.trim()) return false;
  const expectedValue = value.trim();
  const fieldCandidates = Object.values(entity.sourceFieldMetadata ?? {})
    .flat()
    .filter((candidate) =>
      fieldNames.includes(candidate.sourceFieldName) &&
      candidate.sourceAuthority === "source-authoritative" &&
      candidate.sourceProvenance?.source === entity.provenance.source &&
      candidate.sourceProvenance?.authority === "source-authoritative" &&
      containsTrimmedExactValue(candidate.sourceValue, expectedValue));
  if (fieldCandidates.length === 0) return false;

  const projectedFieldFacts = facts.filter((fact) =>
    fact.sourceEntityId === entity.id &&
    fact.sourceApplication === entity.provenance.source &&
    fieldNames.includes(fact.sourceFieldName));
  const matchingAuthoritativeFact = projectedFieldFacts.some((fact) =>
    hasAuthoritativeFactEvidence(fact) &&
    containsTrimmedExactValue(fact.exactSourceValue, expectedValue));
  return fieldCandidates.some((candidate) =>
    projectedFieldFacts.length > 0
      ? matchingAuthoritativeFact
      : Boolean(candidate.citationIds?.length));
}

function isVerifiedUniversalEdge(
  edge: AcceptedUniversalEdge,
  entityById: ReadonlyMap<string, IntelligenceEntity>,
  facts: readonly GenericFactV1[],
): boolean {
  const wiring = approvedUniversalEdgeFieldWiring(edge);
  const source = entityById.get(edge.source.entityId);
  const target = entityById.get(edge.target.entityId);
  return wiring !== undefined &&
    edge.source.attributePath === wiring.sourcePath &&
    edge.target.attributePath === wiring.targetPath &&
    source?.provenance.source === edge.source.application &&
    target?.provenance.source === edge.target.application &&
    endpointHasExactAuthoritativeFieldValue(
      source,
      wiring.sourceFieldNames,
      edge.source.value,
      facts,
    ) &&
    endpointHasExactAuthoritativeFieldValue(
      target,
      wiring.targetFieldNames,
      edge.target.value,
      facts,
    );
}

function acceptedUniversalEdges(
  canonical: EngineeringIntelligenceInvestigationV1,
  acceptedEvidenceIds: readonly string[],
  ruleId: AcceptedUniversalEdge["ruleId"],
  partnerApplication: "sap" | "configit" | "codebeamer",
  startingApplication: "windchill" | "sap" | "configit" | "codebeamer",
  startingEntityId: string,
): readonly AcceptedUniversalEdge[] {
  const accepted = new Set(acceptedEvidenceIds);
  return (canonical.universalRelationshipEvidence ?? []).filter((edge) =>
    edge.ruleId === ruleId &&
    accepted.has(edge.id) &&
    isAcceptedRelationshipStatus(edge.status) &&
    edge.approvalBasis === "domain-owner-confirmed" &&
    edge.source.application === "windchill" &&
    edge.target.application === partnerApplication &&
    (startingApplication === "windchill"
      ? edge.source.entityId === startingEntityId
      : edge.target.entityId === startingEntityId));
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
      const canonicalEntities = snapshot.canonical!.value.entities;
      const sourceEntities = canonicalEntities.filter(isSourceWindchillPartEndpoint);
      const selectedPartIds = sourceEntities
        .filter((entity) =>
          plan.linkedEntityIds.includes(entity.id) ||
          Boolean(entity.provenance.nativeId &&
            plan.exactIdentifiers.includes(entity.provenance.nativeId)) ||
          projection.facts.some((fact) =>
            fact.sourceEntityId === entity.id &&
            plan.exactIdentifiers.some((identifier) =>
              identifier === fact.sourceNativeId ||
              identifier === String(fact.exactSourceValue),
            ),
          ),
        )
        .map((entity) => entity.id);
      const changeNotices = canonicalEntities.filter((entity) =>
        entity.provenance.source === "windchill" &&
        entity.provenance.authority === "source-authoritative" &&
        entity.assertion === "fact" &&
        entity.kind === "change-notice" &&
        (plan.linkedEntityIds.includes(entity.id) ||
         Boolean(entity.provenance.nativeId &&
           plan.exactIdentifiers.includes(entity.provenance.nativeId)) ||
         plan.exactIdentifiers.includes(entity.id) ||
         projection.facts.some((fact) =>
           fact.sourceEntityId === entity.id &&
           isChangeNoticeNumberFact(fact) &&
           plan.exactIdentifiers.includes(String(fact.exactSourceValue)),
         )),
      );
      const affectedPartLinks = changeNotices.flatMap((notice) =>
        projection.facts
          .filter((fact) =>
            fact.sourceEntityId === notice.id &&
            isAffectedPartsFact(fact) &&
            fact.sourceAuthority === "source-authoritative" &&
            evidenceIdsOf(fact).length > 0 &&
            fact.citationEligible &&
            fact.citationIds.length > 0,
          )
          .flatMap((fact) => referenceValues(fact.exactSourceValue)
            .flatMap((reference) => {
              const part = sourceEntities.find((entity) =>
                entity.id === reference ||
                entity.provenance.nativeId === reference,
              );
              return part ? [{ notice, part, fact, reference }] : [];
            })),
      );
      const resolverPlan = {
        linkedEntityIds: unique([
          ...selectedPartIds,
          ...plan.linkedEntityIds.filter((entityId) =>
            sourceEntities.some((entity) => entity.id === entityId),
          ),
          ...affectedPartLinks.map((link) => link.part.id),
        ]),
        exactIdentifiers: plan.exactIdentifiers,
        fieldIds: plan.fieldIds,
      };
      const rawResolution = resolveWindchillSapFactScope(
        canonicalEntities,
        projection.facts,
        resolverPlan,
      );
      const graphEntityById = new Map(canonicalEntities.map((entity) => [entity.id, entity]));
      const canonical = snapshot.canonical?.value;
      const acceptedCanonical = isEngineeringIntelligenceInvestigationV1(canonical)
        ? canonical
        : undefined;
      const reverseTraversal = plan.relationshipTraversal &&
        plan.relationshipTraversal.sourceApplication.toLowerCase() !== "windchill";
      const reverseStartingEntityId = reverseTraversal
        ? plan.relationshipTraversal?.sourceEntityId
        : undefined;
      const reverseStartingApplication = reverseTraversal
        ? plan.relationshipTraversal?.sourceApplication.toLowerCase()
        : undefined;
      const reverseSapPairSelected = reverseStartingApplication === "sap" &&
        plan.relationshipTraversal?.ruleId === "WC_SAP_PART_MATERIAL" &&
        plan.relationshipTraversal.sourceEntityType.toLowerCase() === "material" &&
        plan.relationshipTraversal.targetApplication.toLowerCase() === "windchill" &&
        plan.relationshipTraversal.targetEntityType.toLowerCase() === "part";
      const reverseConfigitPairSelected = reverseStartingApplication === "configit" &&
        plan.relationshipTraversal?.ruleId === "WC_CONFIGIT_PART_FACT_SCOPE" &&
        plan.relationshipTraversal.sourceEntityType.toLowerCase() === "work-item" &&
        plan.relationshipTraversal.targetApplication.toLowerCase() === "windchill" &&
        plan.relationshipTraversal.targetEntityType.toLowerCase() === "part";
      const reverseCodebeamerPairSelected = reverseStartingApplication === "codebeamer" &&
        plan.relationshipTraversal?.ruleId === "WC_CODEBEAMER_PART_REQUIREMENT" &&
        plan.relationshipTraversal.sourceEntityType.toLowerCase() === "requirement" &&
        plan.relationshipTraversal.targetApplication.toLowerCase() === "windchill" &&
        plan.relationshipTraversal.targetEntityType.toLowerCase() === "part";
      const reverseSapEdges = acceptedCanonical && reverseStartingEntityId &&
        reverseSapPairSelected
        ? acceptedUniversalEdges(
            acceptedCanonical,
            snapshot.acceptedEvidenceIds,
            "WC_PART_TO_SAP_MATERIAL",
            "sap",
            "sap",
            reverseStartingEntityId,
          ).filter((edge) => isVerifiedUniversalEdge(edge, graphEntityById, projection.facts))
        : [];
      const reverseConfigitEdges = acceptedCanonical && reverseStartingEntityId &&
        reverseConfigitPairSelected
        ? acceptedUniversalEdges(
            acceptedCanonical,
            snapshot.acceptedEvidenceIds,
            "WC_PART_TO_CONFIGIT_MODEL",
            "configit",
            "configit",
            reverseStartingEntityId,
          ).filter((edge) => isVerifiedUniversalEdge(edge, graphEntityById, projection.facts))
        : [];
      const reverseCodebeamerEdges = acceptedCanonical && reverseStartingEntityId &&
        reverseCodebeamerPairSelected
        ? acceptedUniversalEdges(
            acceptedCanonical,
            snapshot.acceptedEvidenceIds,
            "WC_PART_TO_CB_REQUIREMENT",
            "codebeamer",
            "codebeamer",
            reverseStartingEntityId,
          ).filter((edge) => isVerifiedUniversalEdge(edge, graphEntityById, projection.facts))
        : [];
      const crossApplicationPathPair = requestedCrossApplicationPathPair(plan.sourceApplications);
      const crossApplicationEdges = crossApplicationPathPair && acceptedCanonical
        ? crossApplicationPathPair.flatMap((application) => {
            const ruleId = application === "sap"
              ? "WC_PART_TO_SAP_MATERIAL"
              : application === "configit"
                ? "WC_PART_TO_CONFIGIT_MODEL"
                : "WC_PART_TO_CB_REQUIREMENT";
            return sourceEntities.flatMap((source) =>
              acceptedUniversalEdges(
                acceptedCanonical,
                snapshot.acceptedEvidenceIds,
                ruleId,
                application,
                "windchill",
                source.id,
              ),
            );
          }).filter((edge) => {
            const source = graphEntityById.get(edge.source.entityId);
            const target = graphEntityById.get(edge.target.entityId);
            if (!source || !target ||
                !sourceAuthoritative(source) ||
                !sourceAuthoritative(target) ||
                target.provenance.source !== edge.target.application ||
                !isVerifiedUniversalEdge(edge, graphEntityById, projection.facts)) {
              return false;
            }
            const sourceLineage = endpointLineage(
              edge.id, source, edge.source.attributePath, edge.source.value, projection.facts);
            const targetLineage = endpointLineage(
              edge.id, target, edge.target.attributePath, edge.target.value, projection.facts);
            return sourceLineage.evidenceIds.length > 0 &&
              sourceLineage.citationIds.length > 0 &&
              targetLineage.evidenceIds.length > 0 &&
              targetLineage.citationIds.length > 0;
          })
        : [];
      const explicitlySelectedPathEndpoints = canonicalEntities.filter((entity) =>
        crossApplicationPathPair?.includes(
          entity.provenance.source as CrossApplicationPathApplication,
        ) &&
        (plan.linkedEntityIds.includes(entity.id) ||
          Boolean(entity.provenance.nativeId &&
            plan.exactIdentifiers.includes(entity.provenance.nativeId)) ||
          plan.exactIdentifiers.includes(entity.id)),
      );
      const explicitlySelectedPathAnchors = sourceEntities.filter((entity) =>
        plan.linkedEntityIds.includes(entity.id) ||
        Boolean(entity.provenance.nativeId &&
          plan.exactIdentifiers.includes(entity.provenance.nativeId)) ||
        plan.exactIdentifiers.includes(entity.id),
      );
      const hasExplicitPathScope =
        plan.linkedEntityIds.length > 0 || plan.exactIdentifiers.length > 0;
      const pathEdgesInScope = crossApplicationEdges.filter((edge) =>
        (!hasExplicitPathScope ||
          (explicitlySelectedPathEndpoints.length > 0 ||
            explicitlySelectedPathAnchors.length > 0) &&
          (!explicitlySelectedPathAnchors.length ||
            explicitlySelectedPathAnchors.some((anchor) => anchor.id === edge.source.entityId)) &&
          explicitlySelectedPathEndpoints.every((endpoint) =>
            endpoint.provenance.source !== edge.target.application ||
            endpoint.id === edge.target.entityId,
          )),
      );
      const completeCrossApplicationAnchorIds = new Set(
        [...new Set(pathEdgesInScope.map((edge) => edge.source.entityId))]
          .filter((anchorId) => crossApplicationPathPair?.every((application) =>
            pathEdgesInScope.some((edge) =>
              edge.source.entityId === anchorId &&
              edge.target.application === application,
            ),
          )),
      );
      const crossApplicationPathEdges = pathEdgesInScope.filter((edge) =>
        completeCrossApplicationAnchorIds.has(edge.source.entityId),
      );
      const resolvedTargetIds = new Set(rawResolution.targetEntityIds.filter((entityId) =>
        graphEntityIds.has(entityId) &&
        graphEntityById.get(entityId)?.provenance.source === "sap",
      ));
      let acceptedMatches = rawResolution.matches.filter((match) =>
        resolvedTargetIds.has(match.targetEntityId) &&
        hasMatchProof(match) &&
        sourceAuthoritative(graphEntityById.get(match.sourceEntityId)) &&
        graphEntityById.get(match.sourceEntityId)?.provenance.source === "windchill" &&
        sourceAuthoritative(graphEntityById.get(match.targetEntityId)) &&
        graphEntityById.get(match.targetEntityId)?.provenance.source === "sap",
      );
      if (reverseStartingApplication === "sap") {
        acceptedMatches = reverseSapEdges
          .filter((edge) =>
            sourceAuthoritative(graphEntityById.get(edge.source.entityId)) &&
            sourceAuthoritative(graphEntityById.get(edge.target.entityId)))
          .map((edge) => {
            const source = graphEntityById.get(edge.source.entityId);
            const target = graphEntityById.get(edge.target.entityId);
            const sourceLineage = endpointLineage(
              edge.id,
              source,
              edge.source.attributePath,
              edge.source.value,
              projection.facts,
            );
            const targetLineage = endpointLineage(
              edge.id,
              target,
              edge.target.attributePath,
              edge.target.value,
              projection.facts,
            );
            return {
              sourceEntityId: edge.source.entityId,
              targetEntityId: edge.target.entityId,
              sourceFieldPath: edge.source.attributePath,
              targetFieldPath: edge.target.attributePath,
              sourceValue: edge.source.value,
              targetValue: edge.target.value,
              matchMethod: "accepted-evidence" as const,
              sourceEvidenceIds: sourceLineage.evidenceIds,
              targetEvidenceIds: targetLineage.evidenceIds,
              sourceCitationIds: sourceLineage.citationIds,
              targetCitationIds: targetLineage.citationIds,
              evidenceIds: unique([...sourceLineage.evidenceIds, ...targetLineage.evidenceIds]),
              citationIds: unique([...sourceLineage.citationIds, ...targetLineage.citationIds]),
            };
          });
      }
      const acceptedTargetIds = new Set(acceptedMatches.map((match) => match.targetEntityId));
      const materialNumberFactsByTargetId = new Map<string, GenericFactV1[]>();
      for (const fact of projection.facts) {
        if (!acceptedTargetIds.has(fact.sourceEntityId) ||
            !isMaterialNumberFact(fact) ||
            !hasAuthoritativeFactEvidence(fact)) {
          continue;
        }
        const materialNumberFacts = materialNumberFactsByTargetId.get(fact.sourceEntityId) ?? [];
        materialNumberFacts.push(fact);
        materialNumberFactsByTargetId.set(fact.sourceEntityId, materialNumberFacts);
      }
      const resolvedMaterialNumbers = new Set(
        [...materialNumberFactsByTargetId.values()]
          .flatMap((facts) => facts.map((fact) => scalarString(fact.exactSourceValue)?.trim()))
          .filter((value): value is string => Boolean(value)),
      );
      const candidateEntityIds = unique([
        ...acceptedMatches.map((match) => match.targetEntityId),
        ...rawResolution.fuzzyCandidates
          .filter((candidate) =>
            Number.isFinite(candidate.score) &&
            rawResolution.candidateEntityIds.includes(candidate.targetEntityId) &&
            graphEntityById.get(candidate.targetEntityId)?.provenance.source === "sap",
          )
          .map((candidate) => candidate.targetEntityId),
      ]);
      const exposedFuzzyCandidates = rawResolution.fuzzyCandidates.filter((candidate) =>
        candidateEntityIds.includes(candidate.targetEntityId),
      );
      const windchillCodebeamerRule =
        windchillCodebeamerRelationshipCatalog.rules.find((rule) =>
          rule.ruleId === "WC_CODEBEAMER_PART_REQUIREMENT");
      const hasWindchillCodebeamerCandidateIdentityFields =
        plan.fieldIds.includes("windchill.part.identity") &&
        plan.fieldIds.includes("codebeamer.requirement.requirement-id") &&
        plan.fieldIds.includes("requirement.title");
      const windchillCodebeamerPairRequested =
        windchillCodebeamerRule !== undefined &&
        (crossApplicationPathPair?.includes("codebeamer") === true ||
          plan.sourceApplications.some((application) =>
            application.toLowerCase() === "windchill") &&
          plan.sourceApplications.some((application) =>
            application.toLowerCase() === "codebeamer") &&
          (reverseStartingApplication === "codebeamer" ||
            hasWindchillCodebeamerCandidateIdentityFields));
      const windchillCodebeamerRawResolution =
        resolveWindchillCodebeamerFactScope(
          windchillCodebeamerPairRequested ? canonicalEntities : [],
          {
            linkedEntityIds: unique([
              ...selectedPartIds,
              ...plan.linkedEntityIds.filter((entityId) =>
                sourceEntities.some((entity) => entity.id === entityId)),
            ]),
            exactIdentifiers: plan.exactIdentifiers,
            fieldIds: plan.fieldIds,
          },
        );
      const forwardCodebeamerEdges = crossApplicationPathPair
        ? crossApplicationPathEdges.filter((edge) =>
            edge.ruleId === "WC_PART_TO_CB_REQUIREMENT")
        : acceptedCanonical
        ? selectedPartIds.flatMap((sourceEntityId) =>
            acceptedUniversalEdges(
              acceptedCanonical,
              snapshot.acceptedEvidenceIds,
              "WC_PART_TO_CB_REQUIREMENT",
              "codebeamer",
              "windchill",
              sourceEntityId,
            ).filter((edge) => isVerifiedUniversalEdge(edge, graphEntityById, projection.facts)))
        : [];
      const evidencedCodebeamerEdges = crossApplicationPathPair
        ? forwardCodebeamerEdges
        : reverseStartingApplication === "codebeamer"
        ? reverseCodebeamerEdges
        : forwardCodebeamerEdges;
      const windchillCodebeamerMappings: readonly WindchillCodebeamerMappingEvidence[] =
        windchillCodebeamerPairRequested
          ? evidencedCodebeamerEdges.flatMap((edge) => {
              const source = graphEntityById.get(edge.source.entityId);
              const target = graphEntityById.get(edge.target.entityId);
              if (!source || !target ||
                  !sourceAuthoritative(source) ||
                  !sourceAuthoritative(target) ||
                  target.provenance.source !== "codebeamer") {
                return [];
              }
              const sourceLineage = endpointLineage(
                edge.id, source, edge.source.attributePath, edge.source.value, projection.facts);
              const targetLineage = endpointLineage(
                edge.id, target, edge.target.attributePath, edge.target.value, projection.facts);
              const evidenceIds = unique([...sourceLineage.evidenceIds, ...targetLineage.evidenceIds]);
              const citationIds = unique([...sourceLineage.citationIds, ...targetLineage.citationIds]);
              return [{
                mappingId: [
                  "WC_CODEBEAMER_PART_REQUIREMENT",
                  encodeURIComponent(edge.source.entityId),
                  encodeURIComponent(edge.target.entityId),
                ].join(":"),
                ruleId: "WC_CODEBEAMER_PART_REQUIREMENT",
                canonicalType: "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
                sourceApplication: "windchill" as const,
                sourceEntityId: edge.source.entityId,
                targetApplication: "codebeamer" as const,
                targetEntityId: edge.target.entityId,
                resolutionMethod: "approved-field-wiring",
                sourceFieldPath: edge.source.attributePath,
                targetFieldPath: edge.target.attributePath,
                sourceValue: edge.source.value,
                targetValue: edge.target.value,
                sourceEvidenceIds: sourceLineage.evidenceIds,
                targetEvidenceIds: targetLineage.evidenceIds,
                sourceCitationIds: sourceLineage.citationIds,
                targetCitationIds: targetLineage.citationIds,
                evidenceIds,
                citationIds,
                catalogVersion: windchillCodebeamerRawResolution.catalogVersion,
                resolverVersion: windchillCodebeamerRawResolution.resolverVersion,
                provenance: {
                  source: "windchill/codebeamer",
                  provider: "windchill-codebeamer-relationship-resolver",
                  nativeId: source.provenance.nativeId,
                  nativeRevision: String(graph.snapshotRevision),
                  artifactReference: source.id,
                  observedAt: source.provenance.observedAt,
                  authority: "source-authoritative",
                },
                investigationId,
                snapshotRevision: graph.snapshotRevision,
                sourceVersion: String(graph.snapshotRevision),
                ontologyVersion: graph.ontologyVersion,
                authorizationDecisionId: authorization.decisionId,
                requestId: authorization.requestId,
                traceId: authorization.traceId,
              }];
            })
          : [];
      const windchillConfigitRule =
        windchillConfigitRelationshipCatalog.rules.find((rule) =>
          rule.ruleId === "WC_CONFIGIT_PART_FACT_SCOPE");
      const requestedConfigitFieldIds = new Set(
        plan.fieldIds.filter((fieldId) =>
          windchillConfigitRule?.targetFieldIds.includes(fieldId) === true),
      );
      const windchillConfigitPairRequested =
        windchillConfigitRule !== undefined &&
        (crossApplicationPathPair?.includes("configit") === true ||
          plan.sourceApplications.some((application) =>
            application.toLowerCase() === "windchill") &&
          plan.sourceApplications.some((application) =>
            application.toLowerCase() === "configit") &&
          (reverseStartingApplication === "configit" ||
            (plan.fieldIds.includes("windchill.part.identity") &&
             requestedConfigitFieldIds.size > 0)));
      const windchillConfigitRawResolution =
        resolveWindchillConfigitFactScope(
          windchillConfigitPairRequested ? canonicalEntities : [],
          {
            linkedEntityIds: unique([
              ...selectedPartIds,
              ...plan.linkedEntityIds.filter((entityId) =>
                sourceEntities.some((entity) => entity.id === entityId)),
            ]),
            exactIdentifiers: plan.exactIdentifiers,
            fieldIds: plan.fieldIds,
          },
        );
      const forwardConfigitEdges = crossApplicationPathPair
        ? crossApplicationPathEdges.filter((edge) =>
            edge.ruleId === "WC_PART_TO_CONFIGIT_MODEL")
        : acceptedCanonical
        ? selectedPartIds.flatMap((sourceEntityId) =>
            acceptedUniversalEdges(
              acceptedCanonical,
              snapshot.acceptedEvidenceIds,
              "WC_PART_TO_CONFIGIT_MODEL",
              "configit",
              "windchill",
              sourceEntityId,
            ).filter((edge) => isVerifiedUniversalEdge(edge, graphEntityById, projection.facts)))
        : [];
      const evidencedConfigitEdges = crossApplicationPathPair
        ? forwardConfigitEdges
        : reverseStartingApplication === "configit"
        ? reverseConfigitEdges
        : forwardConfigitEdges;
      const windchillConfigitMappings: readonly WindchillConfigitMappingEvidence[] =
        windchillConfigitPairRequested
          ? evidencedConfigitEdges.flatMap((edge) => {
              const source = graphEntityById.get(edge.source.entityId);
              const target = graphEntityById.get(edge.target.entityId);
              if (!source || !target ||
                  !sourceAuthoritative(source) ||
                  !sourceAuthoritative(target) ||
                  target.provenance.source !== "configit") {
                return [];
              }
              const sourceLineage = endpointLineage(
                edge.id, source, edge.source.attributePath, edge.source.value, projection.facts);
              const targetLineage = endpointLineage(
                edge.id, target, edge.target.attributePath, edge.target.value, projection.facts);
              const evidenceIds = unique([...sourceLineage.evidenceIds, ...targetLineage.evidenceIds]);
              const citationIds = unique([...sourceLineage.citationIds, ...targetLineage.citationIds]);
              return [{
                mappingId: [
                  "WC_CONFIGIT_PART_FACT_SCOPE",
                  encodeURIComponent(edge.source.entityId),
                  encodeURIComponent(edge.target.entityId),
                ].join(":"),
                ruleId: "WC_CONFIGIT_PART_FACT_SCOPE",
                canonicalType: "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
                sourceApplication: "windchill" as const,
                sourceEntityId: edge.source.entityId,
                targetApplication: "configit" as const,
                targetEntityId: edge.target.entityId,
                resolutionMethod: "approved-field-wiring",
                sourceFieldPath: edge.source.attributePath,
                targetFieldPath: edge.target.attributePath,
                sourceValue: edge.source.value,
                targetValue: edge.target.value,
                sourceEvidenceIds: sourceLineage.evidenceIds,
                targetEvidenceIds: targetLineage.evidenceIds,
                sourceCitationIds: sourceLineage.citationIds,
                targetCitationIds: targetLineage.citationIds,
                evidenceIds,
                citationIds,
                catalogVersion: windchillConfigitRawResolution.catalogVersion,
                resolverVersion: windchillConfigitRawResolution.resolverVersion,
                provenance: {
                  source: "windchill/configit",
                  provider: "windchill-configit-relationship-resolver",
                  nativeId: source.provenance.nativeId,
                  nativeRevision: String(graph.snapshotRevision),
                  artifactReference: source.id,
                  observedAt: source.provenance.observedAt,
                  authority: "source-authoritative",
                },
                investigationId,
                snapshotRevision: graph.snapshotRevision,
                sourceVersion: String(graph.snapshotRevision),
                ontologyVersion: graph.ontologyVersion,
                authorizationDecisionId: authorization.decisionId,
                requestId: authorization.requestId,
                traceId: authorization.traceId,
              }];
            })
          : [];
      const windchillConfigitCandidateIds = new Set(
        windchillConfigitRawResolution.candidateEntityIds.filter((entityId) =>
          graphEntityIds.has(entityId) &&
          graphEntityById.get(entityId)?.provenance.source === "configit"),
      );
      const windchillConfigitRelationshipResolution: WindchillConfigitRelationshipResolutionEvidenceV1 = {
        resolutionState: reverseStartingApplication === "configit"
          ? windchillConfigitMappings.length > 1
            ? "ambiguous"
            : windchillConfigitMappings.length === 1
              ? "resolved"
              : "unresolved"
          : windchillConfigitMappings.length > 1
            ? "ambiguous"
            : windchillConfigitMappings.length === 1
              ? "resolved"
              : windchillConfigitPairRequested
                ? windchillConfigitCandidateIds.size > 0 ? "assumed" : "unresolved"
                : "not-applicable",
        targetEntityIds: windchillConfigitMappings.length > 0
          ? windchillConfigitMappings.map((mapping) => mapping.targetEntityId).sort()
          : windchillConfigitPairRequested
            ? [...windchillConfigitCandidateIds].sort()
          : [],
        candidateEntityIds: windchillConfigitMappings.length > 0
          ? windchillConfigitMappings.map((mapping) => mapping.targetEntityId).sort()
          : windchillConfigitPairRequested
            ? [...windchillConfigitCandidateIds].sort()
          : [],
        catalogVersion: windchillConfigitRawResolution.catalogVersion,
        resolverVersion: windchillConfigitRawResolution.resolverVersion,
      };
      const isStockQuery = plan.fieldIds.some((fieldId) =>
        fieldId.startsWith("sap.stock."),
      );
      const isMovementQuery = !isStockQuery && plan.fieldIds.some((fieldId) =>
        fieldId.startsWith("sap.material-movement.") ||
        fieldId.toLowerCase().includes("material-movement"),
      );
      const directMappings = acceptedMatches.map((match) => ({
        ruleId: isMovementQuery
          ? "WC_SAP_PART_TO_STOCK"
          : isStockQuery
            ? "WC_SAP_PART_TO_STOCK"
            : match.matchMethod === "preferred-product-id"
            ? "WC_SAP_PREFERRED_PRODUCT_CONTEXT"
            : "WC_SAP_PART_MATERIAL",
        sourceApplication: "windchill" as const,
        sourceEntityId: match.sourceEntityId,
        targetApplication: "sap" as const,
        targetEntityId: match.targetEntityId,
        resolutionMethod: match.matchMethod,
        ...(match.fuzzyScore !== undefined ? { fuzzyScore: match.fuzzyScore } : {}),
        sourceFieldPath: match.sourceFieldPath,
        targetFieldPath: match.targetFieldPath,
        sourceValue: match.sourceValue,
        targetValue: match.targetValue,
        sourceEvidenceIds: match.sourceEvidenceIds,
        targetEvidenceIds: match.targetEvidenceIds,
        sourceCitationIds: match.sourceCitationIds,
        targetCitationIds: match.targetCitationIds,
        evidenceIds: match.evidenceIds,
        citationIds: match.citationIds,
        catalogVersion: rawResolution.catalogVersion,
        resolverVersion: rawResolution.resolverVersion,
      }));
      const crossApplicationSapMappings = crossApplicationPathEdges
        .filter((edge) => edge.ruleId === "WC_PART_TO_SAP_MATERIAL")
        .map((edge) => {
          const source = graphEntityById.get(edge.source.entityId)!;
          const target = graphEntityById.get(edge.target.entityId)!;
          const sourceLineage = endpointLineage(
            edge.id, source, edge.source.attributePath, edge.source.value, projection.facts);
          const targetLineage = endpointLineage(
            edge.id, target, edge.target.attributePath, edge.target.value, projection.facts);
          return {
            ruleId: "WC_SAP_PART_MATERIAL",
            sourceApplication: "windchill" as const,
            sourceEntityId: edge.source.entityId,
            targetApplication: "sap" as const,
            targetEntityId: edge.target.entityId,
            resolutionMethod: "accepted-evidence",
            sourceFieldPath: edge.source.attributePath,
            targetFieldPath: edge.target.attributePath,
            sourceValue: edge.source.value,
            targetValue: edge.target.value,
            sourceEvidenceIds: sourceLineage.evidenceIds,
            targetEvidenceIds: targetLineage.evidenceIds,
            sourceCitationIds: sourceLineage.citationIds,
            targetCitationIds: targetLineage.citationIds,
            evidenceIds: unique([...sourceLineage.evidenceIds, ...targetLineage.evidenceIds]),
            citationIds: unique([...sourceLineage.citationIds, ...targetLineage.citationIds]),
            catalogVersion: rawResolution.catalogVersion,
            resolverVersion: rawResolution.resolverVersion,
          };
        });
      const stockMetricFactsByMaterialNumber = new Map<string, GenericFactV1[]>();
      if (isStockQuery) {
        for (const fact of projection.facts) {
          const materialNumber = stockMetricMaterialNumber(fact);
          if (!materialNumber ||
              !resolvedMaterialNumbers.has(materialNumber) ||
              fact.sourceApplication !== "sap" ||
              plan.fieldIds.length === 0 ||
              !containsIgnoreCase(plan.fieldIds, fact.fieldId) ||
              !hasAuthoritativeFactEvidence(fact) ||
              !sourceAuthoritative(graphEntityById.get(fact.sourceEntityId))) {
            continue;
          }
          const stockFacts = stockMetricFactsByMaterialNumber.get(materialNumber) ?? [];
          stockFacts.push(fact);
          stockMetricFactsByMaterialNumber.set(materialNumber, stockFacts);
        }
      }
      const stockMetricMappings = isStockQuery
        ? acceptedMatches.flatMap((match) => {
            const materialNumberFacts = materialNumberFactsByTargetId.get(match.targetEntityId) ?? [];
            const materialFactsByNumber = new Map<string, GenericFactV1[]>();
            for (const fact of materialNumberFacts) {
              const materialNumber = scalarString(fact.exactSourceValue)?.trim();
              if (!materialNumber) continue;
              const facts = materialFactsByNumber.get(materialNumber) ?? [];
              facts.push(fact);
              materialFactsByNumber.set(materialNumber, facts);
            }
            return [...materialFactsByNumber].flatMap(([materialNumber, identityFacts]) => {
              const stockFactsByEntityId = new Map<string, GenericFactV1[]>();
              for (const fact of stockMetricFactsByMaterialNumber.get(materialNumber) ?? []) {
                const facts = stockFactsByEntityId.get(fact.sourceEntityId) ?? [];
                facts.push(fact);
                stockFactsByEntityId.set(fact.sourceEntityId, facts);
              }
              return [...stockFactsByEntityId].map(([stockEntityId, stockFacts]) => {
                const targetEvidenceIds = unique([
                  ...match.targetEvidenceIds,
                  ...identityFacts.flatMap(evidenceIdsOf),
                  ...stockFacts.flatMap(evidenceIdsOf),
                ]);
                const targetCitationIds = unique([
                  ...match.targetCitationIds,
                  ...identityFacts.flatMap((fact) => fact.citationIds),
                  ...stockFacts.flatMap((fact) => fact.citationIds),
                ]);
                return {
                  ruleId: "WC_SAP_PART_TO_STOCK",
                  sourceApplication: "windchill" as const,
                  sourceEntityId: match.sourceEntityId,
                  targetApplication: "sap" as const,
                  targetEntityId: stockEntityId,
                  resolutionMethod: match.matchMethod,
                  ...(match.fuzzyScore !== undefined ? { fuzzyScore: match.fuzzyScore } : {}),
                  sourceFieldPath: match.sourceFieldPath,
                  targetFieldPath: `${match.targetFieldPath} -> materialNumber -> stock-metric.sourceNativeId.materialNumberPrefix`,
                  sourceValue: match.sourceValue,
                  targetValue: materialNumber,
                  sourceEvidenceIds: match.sourceEvidenceIds,
                  targetEvidenceIds,
                  sourceCitationIds: match.sourceCitationIds,
                  targetCitationIds,
                  evidenceIds: unique([...match.evidenceIds, ...targetEvidenceIds]),
                  citationIds: unique([...match.citationIds, ...targetCitationIds]),
                  catalogVersion: rawResolution.catalogVersion,
                  resolverVersion: rawResolution.resolverVersion,
                };
              });
            });
          })
        : [];
      const causalMappings = affectedPartLinks.flatMap((link) =>
        acceptedMatches
          .filter((match) => match.sourceEntityId === link.part.id)
          .flatMap((match) => {
            const materialIdentityFacts = projection.facts.filter((fact) =>
              fact.sourceEntityId === match.targetEntityId &&
              isMaterialNumberFact(fact) &&
              fact.sourceAuthority === "source-authoritative" &&
              evidenceIdsOf(fact).length > 0 &&
              fact.citationEligible &&
              fact.citationIds.length > 0,
            );
            const resolvedMaterialNumbers = new Set(
              materialIdentityFacts.map((fact) => String(fact.exactSourceValue)),
            );
            const movementEntities = canonicalEntities.filter((entity) =>
              entity.provenance.source === "sap" &&
              entity.provenance.authority === "source-authoritative" &&
              entity.assertion === "fact" &&
              entity.kind === "material-movement",
            );
            return movementEntities.flatMap((movement) =>
              projection.facts
                .filter((fact) =>
                  fact.sourceEntityId === movement.id &&
                  isMaterialNumberFact(fact) &&
                  fact.sourceAuthority === "source-authoritative" &&
                  evidenceIdsOf(fact).length > 0 &&
                  fact.citationEligible &&
                  fact.citationIds.length > 0 &&
                  resolvedMaterialNumbers.has(String(fact.exactSourceValue)),
                )
                .map((movementIdentity) => {
                  const matchingMaterialIdentityFacts = materialIdentityFacts.filter((fact) =>
                    String(fact.exactSourceValue) === String(movementIdentity.exactSourceValue),
                  );
                  const materialIdentityFieldPath = unique(
                    matchingMaterialIdentityFacts.map((fact) => fact.sourceFieldName),
                  ).join(", ");
                  const sourceEvidenceIds = unique([
                    ...evidenceIdsOf(link.fact),
                    ...match.sourceEvidenceIds,
                  ]);
                  const targetEvidenceIds = unique([
                    ...match.targetEvidenceIds,
                    ...matchingMaterialIdentityFacts.flatMap(evidenceIdsOf),
                    ...evidenceIdsOf(movementIdentity),
                  ]);
                  const sourceCitationIds = unique([
                    ...link.fact.citationIds,
                    ...match.sourceCitationIds,
                  ]);
                  const targetCitationIds = unique([
                    ...match.targetCitationIds,
                    ...matchingMaterialIdentityFacts.flatMap((fact) => fact.citationIds),
                    ...movementIdentity.citationIds,
                  ]);
                  return {
                    ruleId: "WC_CHANGE_TO_SAP_MOVEMENT",
                    sourceApplication: "windchill" as const,
                    sourceEntityId: link.notice.id,
                    targetApplication: "sap" as const,
                    targetEntityId: movement.id,
                    resolutionMethod: "causal-inference" as const,
                    ...(match.fuzzyScore !== undefined ? { fuzzyScore: match.fuzzyScore } : {}),
                    sourceFieldPath: `${link.fact.sourceFieldName} -> ${match.sourceFieldPath}`,
                    targetFieldPath: `${match.targetFieldPath} -> ${materialIdentityFieldPath} -> ${movementIdentity.sourceFieldName}`,
                    sourceValue: link.reference,
                    targetValue: String(movementIdentity.exactSourceValue),
                    sourceEvidenceIds,
                    targetEvidenceIds,
                    sourceCitationIds,
                    targetCitationIds,
                    evidenceIds: unique([...sourceEvidenceIds, ...targetEvidenceIds]),
                    citationIds: unique([...sourceCitationIds, ...targetCitationIds]),
                    catalogVersion: rawResolution.catalogVersion,
                    resolverVersion: rawResolution.resolverVersion,
                  };
                }),
            );
          }),
      );
      const directChangeMappings = changeNotices.flatMap((notice) => {
        const changeNumberFacts = projection.facts.filter((fact) =>
          fact.sourceEntityId === notice.id &&
          isChangeNoticeNumberFact(fact) &&
          fact.sourceAuthority === "source-authoritative" &&
          evidenceIdsOf(fact).length > 0 &&
          fact.citationEligible &&
          fact.citationIds.length > 0,
        );
        const movementEntities = canonicalEntities.filter((entity) =>
          entity.provenance.source === "sap" &&
          entity.provenance.authority === "source-authoritative" &&
          entity.assertion === "fact" &&
          entity.kind === "material-movement",
        );
        return changeNumberFacts.flatMap((changeNumberFact) => {
          const changeNumber = String(changeNumberFact.exactSourceValue);
          const matchingDocumentFacts = projection.facts.filter((fact) =>
            movementEntities.some((entity) => entity.id === fact.sourceEntityId) &&
            isMaterialDocumentFact(fact) &&
            fact.sourceAuthority === "source-authoritative" &&
            String(fact.exactSourceValue) === changeNumber &&
            evidenceIdsOf(fact).length > 0 &&
            fact.citationEligible &&
            fact.citationIds.length > 0,
          );
          return matchingDocumentFacts.map((documentFact) => ({
            ruleId: "WC_CHANGE_TO_SAP_MOVEMENT",
            sourceApplication: "windchill" as const,
            sourceEntityId: notice.id,
            targetApplication: "sap" as const,
            targetEntityId: documentFact.sourceEntityId,
            resolutionMethod: "identity-exact" as const,
            sourceFieldPath: changeNumberFact.sourceFieldName,
            targetFieldPath: documentFact.sourceFieldName,
            sourceValue: changeNumber,
            targetValue: String(documentFact.exactSourceValue),
            sourceEvidenceIds: evidenceIdsOf(changeNumberFact),
            targetEvidenceIds: evidenceIdsOf(documentFact),
            sourceCitationIds: changeNumberFact.citationIds,
            targetCitationIds: documentFact.citationIds,
            evidenceIds: unique([
              ...evidenceIdsOf(changeNumberFact),
              ...evidenceIdsOf(documentFact),
            ]),
            citationIds: unique([
              ...changeNumberFact.citationIds,
              ...documentFact.citationIds,
            ]),
            catalogVersion: rawResolution.catalogVersion,
            resolverVersion: rawResolution.resolverVersion,
          }));
        });
      });
      const relationshipMappings = (crossApplicationPathPair
        ? [
            ...crossApplicationSapMappings,
            ...windchillCodebeamerMappings.filter((mapping) =>
              crossApplicationPathPair.includes(mapping.targetApplication)),
            ...windchillConfigitMappings.filter((mapping) =>
              crossApplicationPathPair.includes(mapping.targetApplication)),
          ]
        : [
            ...directMappings,
            ...stockMetricMappings,
            ...causalMappings,
            ...directChangeMappings,
            ...windchillCodebeamerMappings,
            ...windchillConfigitMappings,
          ]).map((mapping) => {
        const sourceEntity = graphEntityById.get(mapping.sourceEntityId);
        return {
          ...mapping,
          mappingId: [
            mapping.ruleId,
            encodeURIComponent(mapping.sourceEntityId),
            encodeURIComponent(mapping.targetEntityId),
          ].join(":"),
          provenance: {
            source: `${mapping.sourceApplication}/${mapping.targetApplication}`,
            provider: mapping.targetApplication === "codebeamer"
              ? "windchill-codebeamer-relationship-resolver"
              : mapping.targetApplication === "configit"
                ? "windchill-configit-relationship-resolver"
                : "windchill-sap-relationship-resolver",
            ...(sourceEntity?.provenance.nativeId
              ? { nativeId: sourceEntity.provenance.nativeId }
              : {}),
            nativeRevision: String(graph.snapshotRevision),
            artifactReference: mapping.sourceEntityId,
            observedAt: sourceEntity?.provenance.observedAt ?? snapshot.updatedAt,
            authority: "source-authoritative" as const,
          },
          investigationId,
          snapshotRevision: graph.snapshotRevision,
          sourceVersion: String(graph.snapshotRevision),
          ontologyVersion: graph.ontologyVersion,
          authorizationDecisionId: authorization.decisionId,
          requestId: authorization.requestId,
          traceId: authorization.traceId,
        };
      });
      const selectedMovementIds = new Set([
        ...causalMappings.map((mapping) => mapping.targetEntityId),
        ...directChangeMappings.map((mapping) => mapping.targetEntityId),
      ]);
      const relationshipSelectionRequested =
        (plan.sourceApplications.some((application) => application.toLowerCase() === "windchill") &&
         plan.sourceApplications.some((application) => application.toLowerCase() === "sap")) &&
        (selectedPartIds.length > 0 || changeNotices.length > 0);
      let resolutionState: WindchillSapFactScopeResolutionState =
        reverseStartingApplication === "sap"
          ? acceptedMatches.length > 1
            ? "ambiguous"
            : acceptedMatches.length === 1
              ? "resolved"
              : "unresolved"
          : relationshipSelectionRequested
            ? rawResolution.resolutionState
            : "not-applicable";
      if (relationshipSelectionRequested && isMovementQuery &&
          rawResolution.resolutionState !== "ambiguous") {
        resolutionState = causalMappings.length > 0 || directChangeMappings.length > 0
          ? "resolved"
          : "unresolved";
      } else if (relationshipSelectionRequested &&
          rawResolution.resolutionState === "resolved" &&
          acceptedMatches.length === 0) {
        resolutionState = "unresolved";
      }
      const relationshipResolution = {
        resolutionState,
        candidateEntityIds,
        fuzzyCandidates: exposedFuzzyCandidates,
        catalogVersion: rawResolution.catalogVersion,
        resolverVersion: rawResolution.resolverVersion,
      };
      const windchillCodebeamerRelationshipResolution = {
        resolutionState: reverseStartingApplication === "codebeamer"
          ? windchillCodebeamerMappings.length > 1
            ? "ambiguous" as const
            : windchillCodebeamerMappings.length === 1
              ? "resolved" as const
              : "unresolved" as const
          : windchillCodebeamerMappings.length > 1
            ? "ambiguous" as const
            : windchillCodebeamerMappings.length === 1
              ? "resolved" as const
              : windchillCodebeamerPairRequested
                ? windchillCodebeamerRawResolution.resolutionState
                : "not-applicable" as const,
        targetEntityIds: windchillCodebeamerMappings.length > 0
          ? windchillCodebeamerMappings.map((mapping) => mapping.targetEntityId).sort()
          : windchillCodebeamerPairRequested
            ? windchillCodebeamerRawResolution.targetEntityIds
          : [],
        candidateEntityIds: windchillCodebeamerMappings.length > 0
          ? windchillCodebeamerMappings.map((mapping) => mapping.targetEntityId).sort()
          : windchillCodebeamerPairRequested
            ? windchillCodebeamerRawResolution.candidateEntityIds
          : [],
        catalogVersion: windchillCodebeamerRawResolution.catalogVersion,
        resolverVersion: windchillCodebeamerRawResolution.resolverVersion,
      };
      const allProjectedFacts = projection.facts;
      const generallySelectedFacts = allProjectedFacts
        .filter((fact) =>
          (plan.fieldIds.length === 0 || containsIgnoreCase(plan.fieldIds, fact.fieldId)) &&
          (plan.sourceApplications.length === 0 ||
            containsIgnoreCase(plan.sourceApplications, fact.sourceApplication)) &&
          matchesExactIdentifier(fact, plan.exactIdentifiers) &&
          (plan.linkedEntityIds.length === 0 ||
            plan.linkedEntityIds.includes(fact.subjectId ?? "") ||
            plan.linkedEntityIds.includes(fact.sourceEntityId))
        );
      const expandedSapFacts = relationshipSelectionRequested
        ? allProjectedFacts.filter((fact) =>
            fact.sourceApplication === "sap" &&
            plan.fieldIds.length > 0 &&
            containsIgnoreCase(plan.fieldIds, fact.fieldId) &&
            (isMovementQuery
              ? selectedMovementIds.has(fact.sourceEntityId)
              : acceptedMatches.some((match) => match.targetEntityId === fact.sourceEntityId) ||
                isStockQuery &&
                  hasAuthoritativeFactEvidence(fact) &&
                  sourceAuthoritative(graphEntityById.get(fact.sourceEntityId)) &&
                  resolvedMaterialNumbers.has(stockMetricMaterialNumber(fact) ?? "")),
          )
        : [];
      const expandedCodebeamerFacts = windchillCodebeamerPairRequested
        ? allProjectedFacts.filter((fact) =>
            fact.sourceApplication === "codebeamer" &&
            plan.fieldIds.length > 0 &&
            containsIgnoreCase(plan.fieldIds, fact.fieldId),
          )
        : [];
      const selectedWindchillPartIds = new Set(selectedPartIds);
      const expandedWindchillConfigitPartFacts = windchillConfigitPairRequested
        ? allProjectedFacts.filter((fact) =>
            fact.sourceApplication === "windchill" &&
            selectedWindchillPartIds.has(fact.sourceEntityId) &&
            containsIgnoreCase(plan.fieldIds, fact.fieldId) &&
            hasAuthoritativeFactEvidence(fact) &&
            sourceAuthoritative(graphEntityById.get(fact.sourceEntityId)),
          )
        : [];
      const expandedConfigitFacts = windchillConfigitPairRequested
        ? allProjectedFacts.filter((fact) =>
            fact.sourceApplication === "configit" &&
            windchillConfigitCandidateIds.has(fact.sourceEntityId) &&
            requestedConfigitFieldIds.has(fact.fieldId) &&
            hasAuthoritativeFactEvidence(fact) &&
            sourceAuthoritative(graphEntityById.get(fact.sourceEntityId)),
          )
        : [];
      const expandedSourceApplications = new Set([
        ...(relationshipSelectionRequested ? ["sap"] : []),
        ...(windchillCodebeamerPairRequested ? ["codebeamer"] : []),
        ...(windchillConfigitPairRequested ? ["windchill", "configit"] : []),
      ]);
      const selectedFacts = plan.relationshipTraversal
        ? []
        : [
            ...generallySelectedFacts.filter((fact) =>
              !expandedSourceApplications.has(fact.sourceApplication),
            ),
            ...(relationshipSelectionRequested ? expandedSapFacts : []),
            ...(windchillCodebeamerPairRequested ? expandedCodebeamerFacts : []),
            ...(windchillConfigitPairRequested
              ? [...expandedWindchillConfigitPartFacts, ...expandedConfigitFacts]
              : []),
          ];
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
      const reverseCounterpartIds = new Set(
        reverseTraversal
          ? [
              ...acceptedMatches.map((match) => match.sourceEntityId),
              ...windchillConfigitMappings.map((mapping) => mapping.sourceEntityId),
              ...windchillCodebeamerMappings.map((mapping) => mapping.sourceEntityId),
            ]
          : [],
      );
      if (plan.relationshipTraversal &&
          !reverseTraversal &&
          (!plan.relationshipTraversal.resolvedTargetEntityIds ||
           plan.relationshipTraversal.resolvedTargetEntityIds.length === 0)) {
        throw new FactualEvidenceServiceError(
          400,
          "Fact retrieval requires pre-resolved relationship target IDs.",
        );
      }
      const relationshipTraversal = plan.relationshipTraversal && !reverseTraversal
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
        : reverseTraversal
          ? projection.facts.filter((fact) =>
              reverseCounterpartIds.size > 0 &&
              containsIgnoreCase([
                ...plan.fieldIds,
                ...(plan.fieldIds.includes("windchill.part.identity")
                  ? ["windchill.part.native-id", "windchill.part.number"]
                  : []),
              ], fact.fieldId) &&
              containsIgnoreCase(
                plan.sourceApplications,
                fact.sourceApplication,
              ) &&
              reverseCounterpartIds.has(fact.sourceEntityId) &&
              hasAuthoritativeFactEvidence(fact) &&
              sourceAuthoritative(graphEntityById.get(fact.sourceEntityId)))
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
      const combinedFacts = new Map(
        [...selectedFacts, ...baseFacts].map((fact) => [fact.factId, fact]),
      );
      const facts = [...combinedFacts.values()].map((fact) => ({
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
          relationshipMappings,
          relationshipResolution,
          windchillCodebeamerRelationshipMappings: windchillCodebeamerMappings,
          windchillCodebeamerRelationshipResolution,
          windchillConfigitRelationshipMappings: windchillConfigitMappings,
          windchillConfigitRelationshipResolution,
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
