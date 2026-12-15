export type RelationshipEntityReferenceV1 = {
  application: string;
  canonicalKind: string;
  canonicalId: string;
  nativeId?: string;
};

export type RelationshipIdentityFieldPairV1 = {
  sourceProperty: string;
  targetProperty: string;
};

export type RelationshipCandidateDispositionV1 = "selected" | "rejected" | "ambiguous";

export type RelationshipResolutionCandidateV1 = {
  targetEntityId: string;
  score?: number;
  matchedFieldPair?: RelationshipIdentityFieldPairV1;
  supportingEvidenceIds: readonly string[];
  disposition: RelationshipCandidateDispositionV1;
  rejectionReason?: string;
};

export type RelationshipResolutionMethodV1 =
  | "accepted-relationship-evidence"
  | "shared-subject-representative"
  | "exact-identity-field"
  | "exact-preferred-product-id"
  | "fuzzy-identity-field"
  | "none";

export type RelationshipResolutionStatusV1 = "resolved" | "ambiguous" | "not-found";

export type RelationshipRecordResolutionInputV1 = {
  status: "resolved" | "ambiguous" | "unresolved";
  resolutionMethod: RelationshipResolutionMethodV1;
  targetEntityIds: readonly string[];
  resolutionScore: number | null;
  resolutionPolicyVersion: string;
  candidates: readonly RelationshipResolutionCandidateV1[];
  ambiguityStatus: "ambiguous" | "not-ambiguous";
};

export type RelationshipStructuralEdgeReferenceV1 = {
  edgeId: string;
  sourceEntityId: string;
  targetEntityId: string;
  relationshipKind: string;
  evidenceIds: readonly string[];
};

export type RetrievedRelationshipFactReferenceV1 = {
  factId: string;
  ownerEntityId: string;
  fieldId: string;
  materialEntityId: string;
  stockMetricEntityId?: string;
};

type RelationshipResultCountsV1 = {
  matchedTargetCount: number;
  returnedTargetCount: number;
  matchedFactCount: number;
  returnedFactCount: number;
  continuationAvailable: false;
};

export type RelationshipResultCompletenessV1 =
  | ({ status: "complete" } & RelationshipResultCountsV1)
  | ({
      status: "partial" | "ambiguous" | "unresolved" | "no-fact";
      reason: string;
    } & RelationshipResultCountsV1);

export type RelationshipResultEnvelopeV1 = {
  source: RelationshipEntityReferenceV1;
  relationship: {
    canonicalType: string;
    direction: string;
    catalogRuleId: string;
    catalogVersion: string;
    basis: string;
    policyEvidenceIds: readonly string[];
  };
  targets: readonly RelationshipEntityReferenceV1[];
  recordResolution: {
    status: RelationshipResolutionStatusV1;
    method: RelationshipResolutionMethodV1;
    selectedTargetIds: readonly string[];
    matchFields: readonly RelationshipIdentityFieldPairV1[];
    score: number | null;
    candidates: readonly RelationshipResolutionCandidateV1[];
    ambiguityStatus: "ambiguous" | "not-ambiguous";
    policyVersion: string;
  };
  traversal: {
    pathTemplateId: string;
    structuralEdgeReferences: readonly RelationshipStructuralEdgeReferenceV1[];
    stockMetricChildIds: readonly string[];
    investigationId: string;
    snapshotRevision: number;
    authorizationDecisionId: string;
  };
  retrievedFactIds: readonly RetrievedRelationshipFactReferenceV1[];
  completeness: RelationshipResultCompletenessV1;
  envelopeConstructionDurationMs: number;
};

export type RelationshipResolutionResultV1 = {
  contractVersion: "1.0";
  status: RelationshipResolutionStatusV1;
  source: RelationshipEntityReferenceV1;
  relationship: Omit<RelationshipResultEnvelopeV1["relationship"], "policyEvidenceIds">;
  targets: readonly RelationshipEntityReferenceV1[];
  recordResolution: RelationshipResultEnvelopeV1["recordResolution"] & {
    status: RelationshipResolutionStatusV1;
  };
  binding: {
    investigationId: string;
    snapshotRevision: number;
    sourceVersion: string;
    ontologyVersion: string;
    authorizationDecisionId: string;
    requestId: string;
    traceId: string;
  };
};

export type RelationshipResolutionResultInputV1 = {
  source: RelationshipEntityReferenceV1;
  relationship: RelationshipResolutionResultV1["relationship"];
  candidateTargets: readonly RelationshipEntityReferenceV1[];
  resolution: RelationshipRecordResolutionInputV1;
  investigationId: string;
  snapshotRevision: number;
  sourceVersion: string;
  ontologyVersion: string;
  authorizationDecisionId: string;
  requestId: string;
  traceId: string;
};

export function buildRelationshipResolutionResultV1(
  input: RelationshipResolutionResultInputV1,
): RelationshipResolutionResultV1 {
  const status: RelationshipResolutionStatusV1 =
    input.resolution.status === "unresolved" ? "not-found" : input.resolution.status;
  const selectedTargetIds = status === "resolved"
    ? [...new Set(input.resolution.targetEntityIds)].sort((left, right) => left.localeCompare(right))
    : [];
  const candidateTargetsById = new Map(
    input.candidateTargets.map((target) => [target.canonicalId, target]),
  );
  const targets = selectedTargetIds.map((targetId) => {
    const target = candidateTargetsById.get(targetId);
    if (!target) {
      throw new RangeError(`Resolved relationship target '${targetId}' is not in the accepted snapshot.`);
    }
    return target;
  });
  if (status === "resolved" && targets.length === 0) {
    throw new RangeError("A resolved relationship must contain at least one target.");
  }

  const matchFieldsByKey = new Map<string, RelationshipIdentityFieldPairV1>();
  for (const candidate of input.resolution.candidates) {
    if (!candidate.matchedFieldPair) continue;
    const key = `${candidate.matchedFieldPair.sourceProperty}\u0000${candidate.matchedFieldPair.targetProperty}`;
    matchFieldsByKey.set(key, candidate.matchedFieldPair);
  }

  return {
    contractVersion: "1.0",
    status,
    source: input.source,
    relationship: input.relationship,
    targets,
    recordResolution: {
      status,
      method: input.resolution.resolutionMethod,
      selectedTargetIds,
      matchFields: [...matchFieldsByKey.values()],
      score: input.resolution.resolutionScore,
      candidates: [...input.resolution.candidates]
        .sort((left, right) => left.targetEntityId.localeCompare(right.targetEntityId)),
      ambiguityStatus: input.resolution.ambiguityStatus,
      policyVersion: input.resolution.resolutionPolicyVersion,
    },
    binding: {
      investigationId: input.investigationId,
      snapshotRevision: input.snapshotRevision,
      sourceVersion: input.sourceVersion,
      ontologyVersion: input.ontologyVersion,
      authorizationDecisionId: input.authorizationDecisionId,
      requestId: input.requestId,
      traceId: input.traceId,
    },
  };
}

export type RelationshipResultEnvelopeInputV1 = {
  source: RelationshipEntityReferenceV1;
  relationship: RelationshipResultEnvelopeV1["relationship"];
  candidateTargets: readonly RelationshipEntityReferenceV1[];
  resolution: RelationshipRecordResolutionInputV1;
  pathTemplateId: string;
  structuralEdgeReferences: readonly RelationshipStructuralEdgeReferenceV1[];
  stockMetricChildIds: readonly string[];
  investigationId: string;
  snapshotRevision: number;
  authorizationDecisionId: string;
  targetFactEntities: readonly {
    targetEntityId: string;
    factEntityIds: readonly string[];
  }[];
  requestedFieldIds: readonly string[];
  facts: readonly {
    factId: string;
    sourceEntityId: string;
    fieldId: string;
  }[];
};

export function buildRelationshipResultEnvelopeV1(
  input: RelationshipResultEnvelopeInputV1,
): RelationshipResultEnvelopeV1 {
  const startedAt = Date.now();
  const selectedTargetIds = input.resolution.targetEntityIds;
  const candidateTargetsById = new Map(
    input.candidateTargets.map((target) => [target.canonicalId, target]),
  );
  const targets = selectedTargetIds
    .map((targetId) => candidateTargetsById.get(targetId))
    .filter((target): target is RelationshipEntityReferenceV1 => target !== undefined);
  const selectedTargetIdSet = new Set(selectedTargetIds);
  const factAssociations = input.targetFactEntities
    .filter((association) => selectedTargetIdSet.has(association.targetEntityId))
    .flatMap((association) =>
      association.factEntityIds.map((factEntityId) => ({
        factEntityId,
        materialEntityId: association.targetEntityId,
      })),
    );
  const retrievedFactIds = input.facts.flatMap((fact) =>
    factAssociations
      .filter((association) => association.factEntityId === fact.sourceEntityId)
      .map((association) => ({
        factId: fact.factId,
        ownerEntityId: fact.sourceEntityId,
        fieldId: fact.fieldId,
        materialEntityId: association.materialEntityId,
        ...(fact.sourceEntityId !== association.materialEntityId
          ? { stockMetricEntityId: fact.sourceEntityId }
          : {}),
      })),
  );
  const returnedFieldsByTarget = new Map<string, Set<string>>();
  for (const fact of retrievedFactIds) {
    const fields = returnedFieldsByTarget.get(fact.materialEntityId) ?? new Set<string>();
    fields.add(fact.fieldId.toLowerCase());
    returnedFieldsByTarget.set(fact.materialEntityId, fields);
  }
  const matchedTargetCount = selectedTargetIds.length;
  const returnedTargetCount = targets.length;
  const matchedFactCount = new Set(input.facts.map((fact) => fact.factId)).size;
  const returnedFactCount = new Set(retrievedFactIds.map((fact) => fact.factId)).size;
  const counts: RelationshipResultCountsV1 = {
    matchedTargetCount,
    returnedTargetCount,
    matchedFactCount,
    returnedFactCount,
    continuationAvailable: false,
  };
  let completeness: RelationshipResultCompletenessV1;

  if (input.resolution.status === "ambiguous") {
    completeness = { ...counts, status: "ambiguous", reason: "resolution-ambiguous" };
  } else if (input.resolution.status === "unresolved") {
    completeness = { ...counts, status: "unresolved", reason: "no-target-match" };
  } else if (matchedFactCount === 0) {
    completeness = { ...counts, status: "no-fact", reason: "no-returned-facts" };
  } else if (returnedFactCount !== matchedFactCount) {
    completeness = { ...counts, status: "partial", reason: "fact-owner-association-missing" };
  } else if (
    returnedTargetCount !== matchedTargetCount ||
    targets.some((target) => {
      const returnedFields = returnedFieldsByTarget.get(target.canonicalId);
      return !returnedFields ||
        (input.requestedFieldIds.length > 0 &&
          input.requestedFieldIds.some((fieldId) =>
            !returnedFields.has(fieldId.toLowerCase())));
    })
  ) {
    completeness = {
      ...counts,
      status: "partial",
      reason: returnedTargetCount !== matchedTargetCount
        ? "selected-target-not-returned"
        : "requested-facts-missing-for-some-targets",
    };
  } else {
    completeness = { ...counts, status: "complete" };
  }

  const matchFieldsByKey = new Map<string, RelationshipIdentityFieldPairV1>();
  for (const candidate of input.resolution.candidates) {
    if (!candidate.matchedFieldPair) continue;
    const key = `${candidate.matchedFieldPair.sourceProperty}\u0000${candidate.matchedFieldPair.targetProperty}`;
    matchFieldsByKey.set(key, candidate.matchedFieldPair);
  }

  const envelope: RelationshipResultEnvelopeV1 = {
    source: input.source,
    relationship: input.relationship,
    targets,
    recordResolution: {
      status: input.resolution.status === "unresolved" ? "not-found" : input.resolution.status,
      method: input.resolution.resolutionMethod,
      selectedTargetIds,
      matchFields: [...matchFieldsByKey.values()],
      score: input.resolution.resolutionScore,
      candidates: input.resolution.candidates,
      ambiguityStatus: input.resolution.ambiguityStatus,
      policyVersion: input.resolution.resolutionPolicyVersion,
    },
    traversal: {
      pathTemplateId: input.pathTemplateId,
      structuralEdgeReferences: input.structuralEdgeReferences,
      stockMetricChildIds: input.stockMetricChildIds,
      investigationId: input.investigationId,
      snapshotRevision: input.snapshotRevision,
      authorizationDecisionId: input.authorizationDecisionId,
    },
    retrievedFactIds,
    completeness,
    envelopeConstructionDurationMs: Math.max(0, Date.now() - startedAt),
  };

  return envelope;
}
