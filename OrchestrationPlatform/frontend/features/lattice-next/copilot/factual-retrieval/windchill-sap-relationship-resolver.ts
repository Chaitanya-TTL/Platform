import type { GenericFactV1 } from "../../contracts/factual-evidence-v1";
import type {
  IntelligenceEntity,
  IntelligenceProperty,
  IntelligenceSourceFieldMetadata,
} from "../../contracts/intelligence-v1";
import { WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION } from "../../plm-brain/universal/catalog/windchill-sap-relationship-catalog";

export const WINDCHILL_SAP_RELATIONSHIP_RESOLVER_VERSION =
  "windchill-sap-relationship-resolver-v1";

export type WindchillSapFuzzyCalibration = {
  algorithm: "normalized-levenshtein-v1";
  acceptanceThreshold: number;
  ambiguityMargin: number;
  datasetVersion: string;
};

export type AcceptedWindchillSapRelationshipEvidence = {
  sourceEntityId: string;
  targetEntityId: string;
  ruleId: string;
  sourcePath: string;
  targetPath: string;
  sourceValue: string;
  targetValue: string;
  evidenceIds: readonly string[];
  citationIds: readonly string[];
};

export type WindchillSapFactScopePlan = {
  readonly linkedEntityIds: readonly string[];
  readonly exactIdentifiers: readonly string[];
  readonly fieldIds: readonly string[];
  readonly acceptedRelationshipEvidence?: readonly AcceptedWindchillSapRelationshipEvidence[];
  readonly fuzzyCalibration?: WindchillSapFuzzyCalibration;
};

export type WindchillSapRelationshipMatchMethod =
  | "identity-exact"
  | "preferred-product-id"
  | "accepted-evidence"
  | "fuzzy-high-confidence";

export type WindchillSapRelationshipMatch = {
  sourceEntityId: string;
  targetEntityId: string;
  sourceFieldPath: string;
  targetFieldPath: string;
  sourceValue: string;
  targetValue: string;
  matchMethod: WindchillSapRelationshipMatchMethod;
  fuzzyScore?: number;
  sourceEvidenceIds: readonly string[];
  targetEvidenceIds: readonly string[];
  sourceCitationIds: readonly string[];
  targetCitationIds: readonly string[];
  evidenceIds: readonly string[];
  citationIds: readonly string[];
};

export type WindchillSapFuzzyCandidate = {
  sourceEntityId: string;
  targetEntityId: string;
  sourceFieldPath: string;
  targetFieldPath: string;
  sourceValue: string;
  targetValue: string;
  score: number;
  sourceEvidenceIds: readonly string[];
  targetEvidenceIds: readonly string[];
  sourceCitationIds: readonly string[];
  targetCitationIds: readonly string[];
  evidenceIds: readonly string[];
  citationIds: readonly string[];
  resolverVersion: string;
  catalogVersion: string;
};

export type WindchillSapFactScopeResolutionState =
  | "resolved"
  | "unresolved"
  | "ambiguous"
  | "not-applicable";

export type WindchillSapFactScopeResolution = {
  targetEntityIds: readonly string[];
  candidateEntityIds: readonly string[];
  matches: readonly WindchillSapRelationshipMatch[];
  fuzzyCandidates: readonly WindchillSapFuzzyCandidate[];
  resolutionState: WindchillSapFactScopeResolutionState;
  catalogVersion: string;
  resolverVersion: string;
};

type IdentityKey = "materialNumber" | "enterpriseIdentity" | "preferredProductId";

type IdentityValue = {
  key: IdentityKey;
  path: string;
  value: string;
  evidenceIds: readonly string[];
  citationIds: readonly string[];
};

type IdentityFieldDefinition = {
  key: IdentityKey;
  aliases: readonly string[];
  fieldIds: readonly string[];
};

const sourceIdentityFields: readonly IdentityFieldDefinition[] = [
  {
    key: "materialNumber",
    aliases: [
      "partNumber",
      "esiMaterialNumber",
      "requirements.part.number",
      "versions.number",
      "windchill.sourceMetadata.partNumber",
      "number",
    ],
    fieldIds: ["windchill.part.number"],
  },
  {
    key: "enterpriseIdentity",
    aliases: ["enterpriseIdentity"],
    fieldIds: [],
  },
  {
    key: "preferredProductId",
    aliases: ["preferredProductId"],
    fieldIds: [],
  },
];

const targetIdentityFields: readonly IdentityFieldDefinition[] = [
  {
    key: "materialNumber",
    aliases: ["materialNumber"],
    fieldIds: ["sap.material.material-number"],
  },
  {
    key: "enterpriseIdentity",
    aliases: ["enterpriseIdentity"],
    fieldIds: [],
  },
  {
    key: "preferredProductId",
    aliases: ["preferredProductId"],
    fieldIds: ["sap.material.preferred-product-id"],
  },
];

function isSourceEndpoint(entity: IntelligenceEntity): boolean {
  return entity.provenance.source === "windchill" &&
    entity.provenance.authority === "source-authoritative" &&
    entity.assertion === "fact" &&
    entity.identityQuality !== "provisional" &&
    entity.kind === "part";
}

function isTargetEndpoint(entity: IntelligenceEntity): boolean {
  return entity.provenance.source === "sap" &&
    entity.provenance.authority === "source-authoritative" &&
    entity.assertion === "fact" &&
    entity.identityQuality !== "provisional" &&
    entity.kind === "material";
}

function scalarText(property: IntelligenceProperty | undefined): string | undefined {
  if (!property) return undefined;
  const raw = property.text ?? property.number ?? property.reference;
  if (raw === undefined) return undefined;
  const value = String(raw);
  return value.trim() ? value : undefined;
}

function sourceFieldDefinition(
  source: "windchill" | "sap",
  fieldId: string,
  sourceFieldName: string,
): IdentityFieldDefinition | undefined {
  const definitions = source === "windchill"
    ? sourceIdentityFields
    : targetIdentityFields;
  return definitions.find((definition) =>
    definition.aliases.includes(sourceFieldName) ||
    definition.fieldIds.includes(fieldId),
  );
}

function addIdentityValue(
  values: IdentityValue[],
  candidate: IdentityValue,
): void {
  const existing = values.find((value) =>
    value.key === candidate.key &&
    value.value === candidate.value,
  );
  if (existing) {
    values[values.indexOf(existing)] = {
      ...existing,
      ...(existing.evidenceIds.length === 0 && candidate.evidenceIds.length > 0
        ? { path: candidate.path }
        : {}),
      evidenceIds: unique([...existing.evidenceIds, ...candidate.evidenceIds]),
      citationIds: unique([...existing.citationIds, ...candidate.citationIds]),
    };
    return;
  }
  values.push(candidate);
}

function unique(values: readonly string[]): readonly string[] {
  return [...new Set(values.filter(Boolean))].sort();
}

function collectIdentityValues(
  entity: IntelligenceEntity,
  source: "windchill" | "sap",
  facts: readonly GenericFactV1[],
): IdentityValue[] {
  const definitions = source === "windchill"
    ? sourceIdentityFields
    : targetIdentityFields;
  const values: IdentityValue[] = [];

  for (const definition of definitions) {
    const propertyName = definition.aliases.find((name) =>
      Object.prototype.hasOwnProperty.call(entity.properties, name),
    );
    if (!propertyName) continue;
    const property = entity.properties[propertyName];
    const value = scalarText(property);
    if (!value) continue;
    addIdentityValue(values, {
      key: definition.key,
      path: `properties.${propertyName}`,
      value,
      evidenceIds: [],
      citationIds: property.citationIds ?? [],
    });
  }

  for (const [metadataName, metadataValues] of Object.entries(
    entity.sourceFieldMetadata ?? {},
  )) {
    for (const metadata of metadataValues) {
      const definition = sourceFieldDefinition(
        source,
        "",
        metadata.sourceFieldName,
      );
      if (!definition || !validMetadata(metadata, entity)) continue;
      const value = scalarValue(metadata.sourceValue);
      if (!value) continue;
      addIdentityValue(values, {
        key: definition.key,
        path: `sourceFieldMetadata.${metadataName}.${metadata.sourceFieldName}`,
        value,
        evidenceIds: [],
        citationIds: metadata.citationIds ?? [],
      });
    }
  }

  for (const fact of facts) {
    if (fact.sourceEntityId !== entity.id ||
        fact.sourceApplication !== source ||
        fact.sourceAuthority !== "source-authoritative") continue;
    const definition = sourceFieldDefinition(
      source,
      fact.fieldId,
      fact.sourceFieldName,
    );
    if (!definition) continue;
    const value = scalarValue(fact.exactSourceValue);
    if (!value) continue;
    addIdentityValue(values, {
      key: definition.key,
      path: fact.sourceFieldName,
      value,
      evidenceIds: evidenceIdsOf(fact),
      citationIds: fact.citationEligible ? fact.citationIds : [],
    });
    for (const propertyValue of values.filter((candidate) =>
      candidate.key === definition.key &&
      candidate.value === value &&
      candidate.path.startsWith("properties."),
    )) {
      addIdentityValue(values, {
        ...propertyValue,
        evidenceIds: evidenceIdsOf(fact),
        citationIds: fact.citationEligible ? fact.citationIds : [],
      });
    }
  }

  return values;
}

function validMetadata(
  metadata: IntelligenceSourceFieldMetadata,
  entity: IntelligenceEntity,
): boolean {
  const authority = metadata.sourceAuthority ??
    metadata.sourceProvenance?.authority ??
    entity.provenance.authority;
  const source = metadata.sourceProvenance?.source ?? entity.provenance.source;
  return authority === "source-authoritative" && source === entity.provenance.source;
}

function scalarValue(value: unknown): string | undefined {
  if (typeof value !== "string" && typeof value !== "number") return undefined;
  const text = String(value);
  return text.trim() ? text : undefined;
}

function evidenceIdsOf(fact: GenericFactV1): readonly string[] {
  if (fact.evidenceIds) return fact.evidenceIds;
  if ("evidence" in fact.provenance) {
    return fact.provenance.evidence.map((evidence) => evidence.id);
  }
  return [];
}

function mergeIds(
  left: readonly string[],
  right: readonly string[],
): readonly string[] {
  return unique([...left, ...right]);
}

function calibrationIsValid(
  calibration: WindchillSapFuzzyCalibration | undefined,
): calibration is WindchillSapFuzzyCalibration {
  return calibration?.algorithm === "normalized-levenshtein-v1" &&
    Number.isFinite(calibration.acceptanceThreshold) &&
    calibration.acceptanceThreshold > 0 &&
    calibration.acceptanceThreshold <= 1 &&
    Number.isFinite(calibration.ambiguityMargin) &&
    calibration.ambiguityMargin >= 0 &&
    calibration.ambiguityMargin <= 1 &&
    typeof calibration.datasetVersion === "string" &&
    calibration.datasetVersion.trim().length > 0;
}

function normalizedValue(value: string): string {
  return value.normalize("NFKC").trim().toLowerCase();
}

function normalizedLevenshteinScore(left: string, right: string): number | undefined {
  const first = Array.from(normalizedValue(left));
  const second = Array.from(normalizedValue(right));
  const denominator = Math.max(first.length, second.length);
  if (denominator === 0) return undefined;

  let previous = Array.from({ length: second.length + 1 }, (_, index) => index);
  for (let row = 1; row <= first.length; row += 1) {
    const current = [row];
    for (let column = 1; column <= second.length; column += 1) {
      const substitutionCost = first[row - 1] === second[column - 1] ? 0 : 1;
      current[column] = Math.min(
        current[column - 1] + 1,
        previous[column] + 1,
        previous[column - 1] + substitutionCost,
      );
    }
    previous = current;
  }
  return 1 - previous[second.length] / denominator;
}

function evidenceFor(
  sourceValue: IdentityValue,
  targetValue: IdentityValue,
): Pick<
  WindchillSapRelationshipMatch,
  | "sourceEvidenceIds"
  | "targetEvidenceIds"
  | "sourceCitationIds"
  | "targetCitationIds"
  | "evidenceIds"
  | "citationIds"
> {
  return {
    sourceEvidenceIds: unique(sourceValue.evidenceIds),
    targetEvidenceIds: unique(targetValue.evidenceIds),
    sourceCitationIds: unique(sourceValue.citationIds),
    targetCitationIds: unique(targetValue.citationIds),
    evidenceIds: mergeIds(sourceValue.evidenceIds, targetValue.evidenceIds),
    citationIds: mergeIds(sourceValue.citationIds, targetValue.citationIds),
  };
}

function hasSourceAndTargetProof(
  match: Pick<
    WindchillSapRelationshipMatch,
    "sourceEvidenceIds" | "targetEvidenceIds" | "sourceCitationIds" | "targetCitationIds"
  >,
): boolean {
  return match.sourceEvidenceIds.length > 0 &&
    match.targetEvidenceIds.length > 0 &&
    match.sourceCitationIds.length > 0 &&
    match.targetCitationIds.length > 0;
}

function isValidAcceptedEvidence(
  evidence: AcceptedWindchillSapRelationshipEvidence,
  sources: ReadonlySet<string>,
  targets: ReadonlySet<string>,
): boolean {
  return sources.has(evidence.sourceEntityId) &&
    targets.has(evidence.targetEntityId) &&
    Boolean(evidence.ruleId.trim()) &&
    Boolean(evidence.sourcePath.trim()) &&
    Boolean(evidence.targetPath.trim()) &&
    Boolean(evidence.sourceValue.trim()) &&
    Boolean(evidence.targetValue.trim()) &&
    evidence.evidenceIds.length > 0 &&
    evidence.citationIds.length > 0 &&
    evidence.evidenceIds.every(Boolean) &&
    evidence.citationIds.every(Boolean);
}

export function resolveWindchillSapFactScope(
  entities: readonly IntelligenceEntity[],
  projectedFacts: readonly GenericFactV1[],
  plan: WindchillSapFactScopePlan,
): WindchillSapFactScopeResolution {
  const sourceEndpoints = entities.filter(isSourceEndpoint);
  const targetEndpoints = entities.filter(isTargetEndpoint);
  const hasSelection = plan.linkedEntityIds.length > 0 ||
    plan.exactIdentifiers.length > 0;
  const selectedSources = hasSelection
    ? sourceEndpoints.filter((entity) =>
        plan.linkedEntityIds.includes(entity.id) ||
        plan.exactIdentifiers.includes(entity.id) ||
        Boolean(entity.provenance.nativeId &&
          plan.exactIdentifiers.includes(entity.provenance.nativeId)) ||
        collectIdentityValues(entity, "windchill", projectedFacts)
          .some((value) => plan.exactIdentifiers.includes(value.value)),
      )
    : [];
  const targetIds = new Set(targetEndpoints.map((entity) => entity.id));
  const selectedSourceIds = new Set(selectedSources.map((entity) => entity.id));
  const matches: WindchillSapRelationshipMatch[] = [];
  const fuzzyCandidates: WindchillSapFuzzyCandidate[] = [];
  const ambiguousSourceIds = new Set<string>();

  for (const evidence of plan.acceptedRelationshipEvidence ?? []) {
    if (!isValidAcceptedEvidence(evidence, selectedSourceIds, targetIds)) continue;
    matches.push({
      sourceEntityId: evidence.sourceEntityId,
      targetEntityId: evidence.targetEntityId,
      sourceFieldPath: evidence.sourcePath,
      targetFieldPath: evidence.targetPath,
      sourceValue: evidence.sourceValue,
      targetValue: evidence.targetValue,
      matchMethod: "accepted-evidence",
      sourceEvidenceIds: unique(evidence.evidenceIds),
      targetEvidenceIds: unique(evidence.evidenceIds),
      sourceCitationIds: unique(evidence.citationIds),
      targetCitationIds: unique(evidence.citationIds),
      evidenceIds: unique(evidence.evidenceIds),
      citationIds: unique(evidence.citationIds),
    });
  }

  for (const source of selectedSources) {
    const sourceValues = collectIdentityValues(source, "windchill", projectedFacts);
    const sourceHasAcceptedEvidence = matches.some((match) =>
      match.sourceEntityId === source.id &&
      match.matchMethod === "accepted-evidence",
    );
    const exactMatches: WindchillSapRelationshipMatch[] = [];

    for (const target of targetEndpoints) {
      const targetValues = collectIdentityValues(target, "sap", projectedFacts);
      for (const sourceValue of sourceValues) {
        for (const targetValue of targetValues) {
          if (sourceValue.key !== targetValue.key ||
              sourceValue.value !== targetValue.value) continue;
          exactMatches.push({
            sourceEntityId: source.id,
            targetEntityId: target.id,
            sourceFieldPath: sourceValue.path,
            targetFieldPath: targetValue.path,
            sourceValue: sourceValue.value,
            targetValue: targetValue.value,
            matchMethod: sourceValue.key === "preferredProductId"
              ? "preferred-product-id"
              : "identity-exact",
            ...evidenceFor(sourceValue, targetValue),
          });
        }
      }
    }

    const exactByTarget = new Map<string, WindchillSapRelationshipMatch>();
    for (const match of exactMatches) {
      const current = exactByTarget.get(match.targetEntityId);
      if (!current) {
        exactByTarget.set(match.targetEntityId, match);
      } else {
        exactByTarget.set(match.targetEntityId, {
          ...current,
          sourceEvidenceIds: mergeIds(current.sourceEvidenceIds, match.sourceEvidenceIds),
          targetEvidenceIds: mergeIds(current.targetEvidenceIds, match.targetEvidenceIds),
          sourceCitationIds: mergeIds(current.sourceCitationIds, match.sourceCitationIds),
          targetCitationIds: mergeIds(current.targetCitationIds, match.targetCitationIds),
          evidenceIds: mergeIds(current.evidenceIds, match.evidenceIds),
          citationIds: mergeIds(current.citationIds, match.citationIds),
        });
      }
    }
    matches.push(...exactByTarget.values());
    if (exactByTarget.size > 0 || sourceHasAcceptedEvidence) continue;

    const bestByTarget = new Map<string, WindchillSapFuzzyCandidate>();
    for (const target of targetEndpoints) {
      const targetValues = collectIdentityValues(target, "sap", projectedFacts);
      for (const sourceValue of sourceValues) {
        if (sourceValue.key === "preferredProductId") continue;
        for (const targetValue of targetValues) {
          if (sourceValue.key !== targetValue.key) continue;
          const score = normalizedLevenshteinScore(
            sourceValue.value,
            targetValue.value,
          );
          if (score === undefined || sourceValue.value === targetValue.value) continue;
          const candidate: WindchillSapFuzzyCandidate = {
            sourceEntityId: source.id,
            targetEntityId: target.id,
            sourceFieldPath: sourceValue.path,
            targetFieldPath: targetValue.path,
            sourceValue: sourceValue.value,
            targetValue: targetValue.value,
            score,
            ...evidenceFor(sourceValue, targetValue),
            resolverVersion: WINDCHILL_SAP_RELATIONSHIP_RESOLVER_VERSION,
            catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
          };
          const current = bestByTarget.get(target.id);
          if (!current || candidate.score > current.score) {
            bestByTarget.set(target.id, candidate);
          } else if (candidate.score === current.score) {
            bestByTarget.set(target.id, {
              ...current,
              sourceEvidenceIds: mergeIds(current.sourceEvidenceIds, candidate.sourceEvidenceIds),
              targetEvidenceIds: mergeIds(current.targetEvidenceIds, candidate.targetEvidenceIds),
              sourceCitationIds: mergeIds(current.sourceCitationIds, candidate.sourceCitationIds),
              targetCitationIds: mergeIds(current.targetCitationIds, candidate.targetCitationIds),
              evidenceIds: mergeIds(current.evidenceIds, candidate.evidenceIds),
              citationIds: mergeIds(current.citationIds, candidate.citationIds),
            });
          }
        }
      }
    }

    const sourceCandidates = [...bestByTarget.values()]
      .sort((left, right) =>
        right.score - left.score ||
        left.targetEntityId.localeCompare(right.targetEntityId),
      );
    fuzzyCandidates.push(...sourceCandidates);
    const calibration = plan.fuzzyCalibration;
    if (!calibrationIsValid(calibration)) continue;

    const eligible = sourceCandidates.filter((candidate) =>
      candidate.score >= calibration.acceptanceThreshold,
    );
    if (!eligible.length) continue;
    const leader = eligible[0];
    const similarlyPlausible = eligible.filter((candidate) =>
      leader.score - candidate.score <= calibration.ambiguityMargin,
    );
    if (similarlyPlausible.length > 1) {
      ambiguousSourceIds.add(source.id);
      continue;
    }
    matches.push({
      sourceEntityId: leader.sourceEntityId,
      targetEntityId: leader.targetEntityId,
      sourceFieldPath: leader.sourceFieldPath,
      targetFieldPath: leader.targetFieldPath,
      sourceValue: leader.sourceValue,
      targetValue: leader.targetValue,
      matchMethod: "fuzzy-high-confidence",
      fuzzyScore: leader.score,
      sourceEvidenceIds: leader.sourceEvidenceIds,
      targetEvidenceIds: leader.targetEvidenceIds,
      sourceCitationIds: leader.sourceCitationIds,
      targetCitationIds: leader.targetCitationIds,
      evidenceIds: leader.evidenceIds,
      citationIds: leader.citationIds,
    });
  }

  const targetEntityIds = [...new Set(
    matches.filter(hasSourceAndTargetProof).map((match) => match.targetEntityId),
  )].sort();
  const candidateEntityIds = [...new Set([
    ...matches
      .filter(hasSourceAndTargetProof)
      .map((match) => match.targetEntityId),
    ...fuzzyCandidates.map((candidate) => candidate.targetEntityId),
  ])].sort();
  const resolutionState: WindchillSapFactScopeResolutionState =
    selectedSources.length === 0
      ? "not-applicable"
      : ambiguousSourceIds.size > 0
        ? "ambiguous"
        : targetEntityIds.length > 0
          ? "resolved"
          : "unresolved";

  return {
    targetEntityIds,
    candidateEntityIds,
    matches,
    fuzzyCandidates,
    resolutionState,
    catalogVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
    resolverVersion: WINDCHILL_SAP_RELATIONSHIP_RESOLVER_VERSION,
  };
}
