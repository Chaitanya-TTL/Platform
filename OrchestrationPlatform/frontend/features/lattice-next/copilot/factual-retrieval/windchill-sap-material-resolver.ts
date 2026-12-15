import type { IntelligenceEntity } from "../../contracts/intelligence-v1";
import { scalar } from "../../plm-brain/universal/resolvers/verified-property";
import { WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION } from "../../plm-brain/universal/catalog/windchill-sap-relationship-catalog";

export type WindchillSapMaterialRelationshipEvidence = {
  sourceEntityId: string;
  targetEntityId: string;
  relationshipType: string;
  relationshipBasis: string;
  evidenceIds?: string[];
};

export type WindchillSapMaterialIdentityFieldPair = {
  sourceProperty: string;
  targetProperty: string;
};

export type WindchillSapSourceCanonicalKind = "part" | "part-occurrence";
export type WindchillSapTargetCanonicalKind = "material" | "source-representation";

export type WindchillSapMaterialResolverConfig = {
  ruleId: string;
  relationshipType: string;
  relationshipBasis: string;
  sourceCanonicalKinds: WindchillSapSourceCanonicalKind[];
  targetCanonicalKinds: WindchillSapTargetCanonicalKind[];
  exactIdentityFieldPairs: WindchillSapMaterialIdentityFieldPair[];
  preferredProductIdProperty: string;
  fuzzyIdentityFieldPairs: WindchillSapMaterialIdentityFieldPair[];
  minimumFuzzyScore: number;
  ambiguityScoreDelta: number;
};

export type WindchillSapMaterialResolutionMethod =
  | "accepted-relationship-evidence"
  | "shared-subject-representative"
  | "exact-identity-field"
  | "exact-preferred-product-id"
  | "fuzzy-identity-field"
  | "none";

export type WindchillSapMaterialCandidateDisposition =
  | "selected"
  | "rejected"
  | "ambiguous";

export type WindchillSapMaterialCandidateRejectionReason =
  | "no-accepted-relationship-evidence"
  | "not-shared-subject-representative"
  | "identity-fields-unavailable"
  | "no-exact-identity-match"
  | "no-exact-preferred-product-id-match"
  | "fuzzy-score-below-threshold"
  | "outside-ambiguity-window"
  | "lower-fuzzy-score";

export type WindchillSapMaterialCandidate = {
  targetEntityId: string;
  score?: number;
  matchedFieldPair?: WindchillSapMaterialIdentityFieldPair;
  supportingEvidenceIds: string[];
  disposition: WindchillSapMaterialCandidateDisposition;
  rejectionReason?: WindchillSapMaterialCandidateRejectionReason;
};

export type WindchillSapMaterialResolution = {
  status: "resolved" | "ambiguous" | "unresolved";
  resolutionMethod: WindchillSapMaterialResolutionMethod;
  targetEntityIds: string[];
  resolutionScore: number | null;
  resolutionPolicyVersion: string;
  candidates: WindchillSapMaterialCandidate[];
  ambiguityStatus: "ambiguous" | "not-ambiguous";
  supportingEvidenceIds: string[];
};

type WindchillSapMaterialCandidateEvidence = Omit<
  WindchillSapMaterialCandidate,
  "disposition" | "rejectionReason"
>;

export function normalizeRelationshipType(value: string): "REPRESENTS_SAME_PRODUCT" | string {
  return value === "REPRESENTS_SAME_PRODUCT_AS"
    ? "REPRESENTS_SAME_PRODUCT"
    : value;
}

const dispositionCandidate = (
  candidate: WindchillSapMaterialCandidateEvidence,
  disposition: WindchillSapMaterialCandidateDisposition,
  rejectionReason?: WindchillSapMaterialCandidateRejectionReason,
): WindchillSapMaterialCandidate => ({
  ...candidate,
  disposition,
  ...(rejectionReason ? { rejectionReason } : {}),
});

const emptyResolution = (
  candidates: WindchillSapMaterialCandidate[] = [],
): WindchillSapMaterialResolution => ({
  status: "unresolved",
  resolutionMethod: "none",
  targetEntityIds: [],
  resolutionScore: null,
  resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
  candidates,
  ambiguityStatus: "not-ambiguous",
  supportingEvidenceIds: [],
});

const exactMatch = (left?: string, right?: string) =>
  left !== undefined && right !== undefined && left === right;

const allowedSourceCanonicalKinds = new Set<WindchillSapSourceCanonicalKind>([
  "part",
  "part-occurrence",
]);
const allowedTargetCanonicalKinds = new Set<WindchillSapTargetCanonicalKind>([
  "material",
  "source-representation",
]);

const pairCandidates = (
  source: IntelligenceEntity,
  targets: IntelligenceEntity[],
  pairs: WindchillSapMaterialIdentityFieldPair[],
  scorePair: (left: string, right: string) => number,
): WindchillSapMaterialCandidateEvidence[] =>
  targets.map((target) => {
    let best: WindchillSapMaterialCandidateEvidence | undefined;
    for (const pair of pairs) {
      const sourceValue = scalar(source, "windchill", pair.sourceProperty);
      const targetValue = scalar(target, "sap", pair.targetProperty);
      if (sourceValue === undefined || targetValue === undefined) continue;

      const score = scorePair(sourceValue, targetValue);
      if (!best || score > (best.score ?? Number.NEGATIVE_INFINITY)) {
        best = {
          targetEntityId: target.id,
          score,
          matchedFieldPair: pair,
          supportingEvidenceIds: [],
        };
      }
    }
    return best ?? {
      targetEntityId: target.id,
      supportingEvidenceIds: [],
    };
  });

const normalizedForFuzzyMatch = (value: string) => value.trim().toLocaleLowerCase();

const similarityScore = (left: string, right: string): number => {
  const a = normalizedForFuzzyMatch(left);
  const b = normalizedForFuzzyMatch(right);
  if (a === b) return 1;
  if (!a.length || !b.length) return 0;

  let previous = Array.from({ length: b.length + 1 }, (_, index) => index);
  for (let row = 1; row <= a.length; row += 1) {
    const current = [row];
    for (let column = 1; column <= b.length; column += 1) {
      current[column] = Math.min(
        current[column - 1] + 1,
        previous[column] + 1,
        previous[column - 1] + (a[row - 1] === b[column - 1] ? 0 : 1),
      );
    }
    previous = current;
  }
  return 1 - previous[b.length] / Math.max(a.length, b.length);
};

const ambiguousResult = (
  method: Exclude<WindchillSapMaterialResolutionMethod, "none">,
  candidates: WindchillSapMaterialCandidate[],
  resolutionScore: number | null,
): WindchillSapMaterialResolution => ({
  status: "ambiguous",
  resolutionMethod: method,
  targetEntityIds: [],
  resolutionScore,
  resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
  candidates,
  ambiguityStatus: "ambiguous",
  supportingEvidenceIds: [
    ...new Set(candidates.flatMap((candidate) => candidate.supportingEvidenceIds)),
  ],
});

const exactResult = (
  method: "exact-identity-field" | "exact-preferred-product-id",
  candidates: WindchillSapMaterialCandidateEvidence[],
): WindchillSapMaterialResolution => {
  const reason = method === "exact-identity-field"
    ? "no-exact-identity-match"
    : "no-exact-preferred-product-id-match";
  const disposedCandidates = candidates.map((candidate) =>
    candidate.score === 1
      ? dispositionCandidate(candidate, "selected")
      : dispositionCandidate(
        candidate,
        "rejected",
        candidate.matchedFieldPair ? reason : "identity-fields-unavailable",
      ),
  );
  const selected = [
    ...new Map(
      disposedCandidates
        .filter((candidate) => candidate.disposition === "selected")
        .map((candidate) => [candidate.targetEntityId, candidate]),
    ).values(),
  ];
  return {
    status: "resolved",
    resolutionMethod: method,
    targetEntityIds: selected.map((candidate) => candidate.targetEntityId),
    resolutionScore: 1,
    resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
    candidates: disposedCandidates,
    ambiguityStatus: "not-ambiguous",
    supportingEvidenceIds: [
      ...new Set(selected.flatMap((candidate) => candidate.supportingEvidenceIds)),
    ],
  };
};

const validateConfig = (config: WindchillSapMaterialResolverConfig) => {
  if (
    !config.ruleId.trim() ||
    !config.relationshipType.trim() ||
    !config.relationshipBasis.trim() ||
    config.sourceCanonicalKinds.length === 0 ||
    config.sourceCanonicalKinds.some((kind) => !allowedSourceCanonicalKinds.has(kind)) ||
    config.targetCanonicalKinds.length === 0 ||
    config.targetCanonicalKinds.some((kind) => !allowedTargetCanonicalKinds.has(kind)) ||
    config.exactIdentityFieldPairs.length === 0 ||
    config.exactIdentityFieldPairs.some((pair) =>
      !pair.sourceProperty.trim() || !pair.targetProperty.trim()) ||
    config.fuzzyIdentityFieldPairs.length === 0 ||
    config.fuzzyIdentityFieldPairs.some((pair) =>
      !pair.sourceProperty.trim() || !pair.targetProperty.trim()) ||
    !config.preferredProductIdProperty.trim() ||
    !Number.isFinite(config.minimumFuzzyScore) ||
    config.minimumFuzzyScore < 0 ||
    config.minimumFuzzyScore > 1 ||
    !Number.isFinite(config.ambiguityScoreDelta) ||
    config.ambiguityScoreDelta < 0 ||
    config.ambiguityScoreDelta > 1
  ) {
    throw new RangeError("Relationship identity fields and fuzzy resolution scores must be valid.");
  }
};

export function resolveWindchillSapMaterial(
  source: IntelligenceEntity,
  targets: IntelligenceEntity[],
  relationshipEvidence: WindchillSapMaterialRelationshipEvidence[],
  config: WindchillSapMaterialResolverConfig,
  sharedSubjectTargetEntityIds: readonly string[] = [],
): WindchillSapMaterialResolution {
  validateConfig(config);

  const eligibleTargets = targets.filter((target) =>
    config.targetCanonicalKinds.includes(target.kind as WindchillSapTargetCanonicalKind) &&
    target.provenance.source === "sap" &&
    target.provenance.authority === "source-authoritative",
  );
  const targetsById = new Map(eligibleTargets.map((target) => [target.id, target]));
  const matchingRelationshipEvidence = relationshipEvidence.filter((evidence) =>
    evidence.sourceEntityId === source.id &&
    normalizeRelationshipType(evidence.relationshipType) ===
      normalizeRelationshipType(config.relationshipType) &&
    evidence.relationshipBasis === config.relationshipBasis &&
    targetsById.has(evidence.targetEntityId),
  );
  const acceptedRelationshipEvidence = source.provenance.authority === "backend-derived"
    ? matchingRelationshipEvidence.filter((evidence) =>
      evidence.evidenceIds?.some((evidenceId) => evidenceId.trim()))
    : matchingRelationshipEvidence;
  const sourceHasApprovedRelationshipEvidence = acceptedRelationshipEvidence.length > 0;
  const sharedSubjectTargets = [
    ...new Set(sharedSubjectTargetEntityIds.filter((targetEntityId) =>
      targetsById.has(targetEntityId))),
  ].sort((left, right) => left.localeCompare(right));
  if (
    !config.sourceCanonicalKinds.includes(source.kind as WindchillSapSourceCanonicalKind) ||
    source.provenance.source !== "windchill" ||
    (source.provenance.authority !== "source-authoritative" &&
      !(source.provenance.authority === "backend-derived" &&
        (sourceHasApprovedRelationshipEvidence || sharedSubjectTargets.length > 0)))
  ) {
    return emptyResolution();
  }

  const acceptedEvidenceByTarget = new Map<string, Set<string>>();
  for (const evidence of acceptedRelationshipEvidence) {
    const evidenceIds = acceptedEvidenceByTarget.get(evidence.targetEntityId) ?? new Set<string>();
    for (const evidenceId of evidence.evidenceIds ?? []) {
      if (evidenceId.trim()) evidenceIds.add(evidenceId);
    }
    acceptedEvidenceByTarget.set(evidence.targetEntityId, evidenceIds);
  }

  if (acceptedEvidenceByTarget.size > 0) {
    const consideredTargetIds = [
      ...acceptedEvidenceByTarget.keys(),
      ...eligibleTargets
        .map((target) => target.id)
        .filter((targetEntityId) => !acceptedEvidenceByTarget.has(targetEntityId)),
    ];
    const candidates = consideredTargetIds.map((targetEntityId) => {
      const evidenceIds = acceptedEvidenceByTarget.get(targetEntityId);
      return evidenceIds
        ? dispositionCandidate({
          targetEntityId,
          score: 1,
          supportingEvidenceIds: [...evidenceIds],
        }, "selected")
        : dispositionCandidate({
          targetEntityId,
          supportingEvidenceIds: [],
        }, "rejected", "no-accepted-relationship-evidence");
    });
    return {
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: candidates
        .filter((candidate) => candidate.disposition === "selected")
        .map((candidate) => candidate.targetEntityId),
      resolutionScore: null,
      resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
      candidates,
      ambiguityStatus: "not-ambiguous",
      supportingEvidenceIds: [
        ...new Set(candidates.flatMap((candidate) => candidate.supportingEvidenceIds)),
      ],
    };
  }

  if (sharedSubjectTargets.length > 0) {
    const candidates = eligibleTargets.map((target) =>
      dispositionCandidate(
        {
          targetEntityId: target.id,
          supportingEvidenceIds: [],
        },
        sharedSubjectTargets.includes(target.id) ? "selected" : "rejected",
        sharedSubjectTargets.includes(target.id)
          ? undefined
          : "not-shared-subject-representative",
      ),
    );
    if (sharedSubjectTargets.length > 1) {
      return ambiguousResult("shared-subject-representative", candidates.map((candidate) =>
        candidate.disposition === "selected"
          ? dispositionCandidate(candidate, "ambiguous")
          : candidate), null);
    }
    return {
      status: "resolved",
      resolutionMethod: "shared-subject-representative",
      targetEntityIds: sharedSubjectTargets,
      resolutionScore: null,
      resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
      candidates,
      ambiguityStatus: "not-ambiguous",
      supportingEvidenceIds: [],
    };
  }

  const exactCandidates = pairCandidates(
    source,
    eligibleTargets,
    config.exactIdentityFieldPairs,
    (left, right) => (exactMatch(left, right) ? 1 : 0),
  );
  if (exactCandidates.some((candidate) => candidate.score === 1)) {
    return exactResult("exact-identity-field", exactCandidates);
  }

  const preferredCandidates = pairCandidates(
    source,
    eligibleTargets,
    [{
      sourceProperty: config.preferredProductIdProperty,
      targetProperty: config.preferredProductIdProperty,
    }],
    (left, right) => (exactMatch(left, right) ? 1 : 0),
  );
  if (preferredCandidates.some((candidate) => candidate.score === 1)) {
    return exactResult("exact-preferred-product-id", preferredCandidates);
  }

  const fuzzyCandidates = pairCandidates(
    source,
    eligibleTargets,
    config.fuzzyIdentityFieldPairs,
    similarityScore,
  ).sort((left, right) =>
    (right.score ?? -1) - (left.score ?? -1) ||
    left.targetEntityId.localeCompare(right.targetEntityId),
  );
  const eligible = fuzzyCandidates.filter(
    (candidate) => candidate.score !== undefined &&
      candidate.score >= config.minimumFuzzyScore,
  );
  if (eligible.length === 0) {
    return emptyResolution(fuzzyCandidates.map((candidate) =>
      dispositionCandidate(
        candidate,
        "rejected",
        candidate.score === undefined
          ? "identity-fields-unavailable"
          : "fuzzy-score-below-threshold",
      ),
    ));
  }

  const bestScore = eligible[0].score!;
  const topCandidates = eligible.filter(
    (candidate) => bestScore - candidate.score! <= config.ambiguityScoreDelta,
  );
  const topTargetIds = new Set(topCandidates.map((candidate) => candidate.targetEntityId));
  if (topCandidates.length > 1) {
    return ambiguousResult(
      "fuzzy-identity-field",
      fuzzyCandidates.map((candidate) => {
        if (topTargetIds.has(candidate.targetEntityId)) {
          return dispositionCandidate(candidate, "ambiguous");
        }
        if (candidate.score === undefined) {
          return dispositionCandidate(candidate, "rejected", "identity-fields-unavailable");
        }
        return dispositionCandidate(
          candidate,
          "rejected",
          candidate.score < config.minimumFuzzyScore
            ? "fuzzy-score-below-threshold"
            : "outside-ambiguity-window",
        );
      }),
      bestScore,
    );
  }

  const selectedTargetId = topCandidates[0].targetEntityId;
  return {
    status: "resolved",
    resolutionMethod: "fuzzy-identity-field",
    targetEntityIds: [selectedTargetId],
    resolutionScore: bestScore,
    resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
    candidates: fuzzyCandidates.map((candidate) => {
      if (candidate.targetEntityId === selectedTargetId) {
        return dispositionCandidate(candidate, "selected");
      }
      if (candidate.score === undefined) {
        return dispositionCandidate(candidate, "rejected", "identity-fields-unavailable");
      }
      return dispositionCandidate(
        candidate,
        "rejected",
        candidate.score < config.minimumFuzzyScore
          ? "fuzzy-score-below-threshold"
          : "lower-fuzzy-score",
      );
    }),
    ambiguityStatus: "not-ambiguous",
    supportingEvidenceIds: [],
  };
}
