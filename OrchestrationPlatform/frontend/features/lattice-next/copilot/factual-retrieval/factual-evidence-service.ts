import "server-only";

import type {
  ApplicationParticipationEvidenceV1,
  EngineeringFactEvidenceV1,
  GenericFactV1,
  WindchillCodebeamerRelationshipMappingEvidenceV1,
  WindchillCodebeamerRelationshipResolutionEvidenceV1,
  WindchillConfigitRelationshipResolutionEvidenceV1,
} from "../../contracts/factual-evidence-v1";
import type {
  EngineeringProvenance,
  IntelligenceEntity,
} from "../../contracts/intelligence-v1";
import { isEngineeringIntelligenceInvestigationV1 } from "../../contracts/intelligence-v1";
import type { InvestigationId } from "../../kernel/contracts/investigation-identity";
import { asInvestigationId } from "../../kernel/contracts/investigation-identity";
import type { InvestigationSnapshot } from "../../kernel/contracts/investigation-snapshot";
import { isAcceptedSnapshot } from "../../kernel/application/source-evidence-projection";
import { ensureInvestigationKnowledgeGraph } from "../../plm-brain/universal/ensure-investigation-knowledge-graph";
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
    )[];
    relationshipResolution: WindchillSapRelationshipResolutionEvidence;
    windchillCodebeamerRelationshipMappings: readonly WindchillCodebeamerMappingEvidence[];
    windchillCodebeamerRelationshipResolution: WindchillCodebeamerRelationshipResolutionEvidenceV1;
    windchillConfigitRelationshipMappings: readonly [];
    windchillConfigitRelationshipResolution: WindchillConfigitRelationshipResolutionEvidenceV1;
  };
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
  constructor(readonly status: 404 | 409, message: string) {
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
      const resolvedTargetIds = new Set(rawResolution.targetEntityIds.filter((entityId) =>
        graphEntityIds.has(entityId) &&
        graphEntityById.get(entityId)?.provenance.source === "sap",
      ));
      const acceptedMatches = rawResolution.matches.filter((match) =>
        resolvedTargetIds.has(match.targetEntityId) &&
        hasMatchProof(match) &&
        sourceAuthoritative(graphEntityById.get(match.sourceEntityId)) &&
        graphEntityById.get(match.sourceEntityId)?.provenance.source === "windchill" &&
        sourceAuthoritative(graphEntityById.get(match.targetEntityId)) &&
        graphEntityById.get(match.targetEntityId)?.provenance.source === "sap",
      );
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
        plan.sourceApplications.some((application) =>
          application.toLowerCase() === "windchill") &&
        plan.sourceApplications.some((application) =>
          application.toLowerCase() === "codebeamer") &&
        hasWindchillCodebeamerCandidateIdentityFields;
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
      const windchillCodebeamerMappings: readonly WindchillCodebeamerMappingEvidence[] = [];
      const windchillConfigitRule =
        windchillConfigitRelationshipCatalog.rules.find((rule) =>
          rule.ruleId === "WC_CONFIGIT_PART_FACT_SCOPE");
      const requestedConfigitFieldIds = new Set(
        plan.fieldIds.filter((fieldId) =>
          windchillConfigitRule?.targetFieldIds.includes(fieldId) === true),
      );
      const windchillConfigitPairRequested =
        windchillConfigitRule !== undefined &&
        plan.sourceApplications.some((application) =>
          application.toLowerCase() === "windchill") &&
        plan.sourceApplications.some((application) =>
          application.toLowerCase() === "configit") &&
        plan.fieldIds.includes("windchill.part.identity") &&
        requestedConfigitFieldIds.size > 0;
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
      const windchillConfigitCandidateIds = new Set(
        windchillConfigitRawResolution.candidateEntityIds.filter((entityId) =>
          graphEntityIds.has(entityId) &&
          graphEntityById.get(entityId)?.provenance.source === "configit"),
      );
      const windchillConfigitRelationshipResolution: WindchillConfigitRelationshipResolutionEvidenceV1 = {
        resolutionState: windchillConfigitPairRequested
          ? windchillConfigitCandidateIds.size > 0 ? "assumed" : "unresolved"
          : "not-applicable",
        targetEntityIds: windchillConfigitPairRequested
          ? [...windchillConfigitCandidateIds].sort()
          : [],
        candidateEntityIds: windchillConfigitPairRequested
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
      const relationshipMappings = [
        ...directMappings,
        ...stockMetricMappings,
        ...causalMappings,
        ...directChangeMappings,
        ...windchillCodebeamerMappings,
      ].map((mapping) => {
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
        relationshipSelectionRequested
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
        resolutionState: windchillCodebeamerPairRequested
          ? windchillCodebeamerRawResolution.resolutionState
          : "not-applicable" as const,
        targetEntityIds: windchillCodebeamerPairRequested
          ? windchillCodebeamerRawResolution.targetEntityIds
          : [],
        candidateEntityIds: windchillCodebeamerPairRequested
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
      const selectedFacts = [
        ...generallySelectedFacts.filter((fact) =>
          !expandedSourceApplications.has(fact.sourceApplication),
        ),
        ...(relationshipSelectionRequested ? expandedSapFacts : []),
        ...(windchillCodebeamerPairRequested ? expandedCodebeamerFacts : []),
        ...(windchillConfigitPairRequested
          ? [...expandedWindchillConfigitPartFacts, ...expandedConfigitFacts]
          : []),
      ];
      const facts = selectedFacts
        .map((fact) => ({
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
          windchillConfigitRelationshipMappings: [],
          windchillConfigitRelationshipResolution,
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
