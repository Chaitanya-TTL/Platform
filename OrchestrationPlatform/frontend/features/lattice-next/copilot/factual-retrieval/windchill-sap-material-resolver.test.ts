import { describe, expect, it } from "vitest";
import type { IntelligenceEntity, IntelligenceProperty } from "../../contracts/intelligence-v1";
import {
  normalizeRelationshipType,
  resolveWindchillSapMaterial,
  type WindchillSapMaterialResolverConfig,
} from "./windchill-sap-material-resolver";
import { verifiedIdentityProperties } from "../../plm-brain/universal/resolvers/verified-property";
import { WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION } from "../../plm-brain/universal/catalog/windchill-sap-relationship-catalog";

const config: WindchillSapMaterialResolverConfig = {
  ruleId: "WC_SAP_PART_MATERIAL",
  relationshipType: "REPRESENTS_SAME_PRODUCT",
  relationshipBasis: "approved-project-assumption",
  sourceCanonicalKinds: ["part", "part-occurrence"],
  targetCanonicalKinds: ["material", "source-representation"],
  exactIdentityFieldPairs: [
    { sourceProperty: "partNumber", targetProperty: "materialNumber" },
  ],
  preferredProductIdProperty: "preferredProductId",
  fuzzyIdentityFieldPairs: [
    { sourceProperty: "partNumber", targetProperty: "materialNumber" },
  ],
  minimumFuzzyScore: 0.92,
  ambiguityScoreDelta: 0.03,
};

const text = (value: string): IntelligenceProperty => ({ type: "text", text: value });

const entity = (
  id: string,
  source: "windchill" | "sap",
  nativeId: string,
  properties: Record<string, IntelligenceProperty> = {},
  kind = source === "windchill" ? "part" : "material",
): IntelligenceEntity => ({
  id,
  kind,
  displayName: id,
  identityQuality: "native",
  assertion: "fact",
  properties,
  provenance: {
    source,
    provider: `${source}-connector`,
    nativeId,
    observedAt: "2026-12-03T00:00:00Z",
    authority: "source-authoritative",
  },
  temporal: {
    capturedAt: "2026-12-03T00:00:00Z",
    assembledAt: "2026-12-03T00:00:00Z",
    freshness: "current",
  },
});

const resolve = (
  source: IntelligenceEntity,
  targets: IntelligenceEntity[],
  evidence: Parameters<typeof resolveWindchillSapMaterial>[2] = [],
  options: Partial<WindchillSapMaterialResolverConfig> = {},
  subjectRepresentativeTargetIds: readonly string[] = [],
) => resolveWindchillSapMaterial(
  source,
  targets,
  evidence,
  { ...config, ...options },
  subjectRepresentativeTargetIds,
);

describe("resolveWindchillSapMaterial", () => {
  it("normalizes only the deprecated shared-product relationship alias", () => {
    expect(normalizeRelationshipType("REPRESENTS_SAME_PRODUCT"))
      .toBe("REPRESENTS_SAME_PRODUCT");
    expect(normalizeRelationshipType("REPRESENTS_SAME_PRODUCT_AS"))
      .toBe("REPRESENTS_SAME_PRODUCT");
    expect(normalizeRelationshipType("RELATED_TO"))
      .toBe("RELATED_TO");
  });

  it("accepts deprecated relationship evidence as its canonical relationship type", () => {
    const source = entity("wc:part:40", "windchill", "OR:wt.part.WTPart:40");
    const target = entity("sap:material:40", "sap", "MAT-40");

    expect(resolve(source, [target], [{
      sourceEntityId: source.id,
      targetEntityId: target.id,
      relationshipType: "REPRESENTS_SAME_PRODUCT_AS",
      relationshipBasis: config.relationshipBasis,
      evidenceIds: ["approved-relationship-evidence-40"],
    }])).toMatchObject({
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: [target.id],
    });
  });

  it("resolves an exact preferredProductId match after exact identity fields", () => {
    const source = entity("wc:part:42", "windchill", "OR:wt.part.WTPart:42", {
      partNumber: text("WC-42"),
      preferredProductId: text("PRD-STEER-7"),
    });
    const target = entity("sap:material:900", "sap", "900", {
      materialNumber: text("MAT-900"),
      preferredProductId: text("PRD-STEER-7"),
    });

    expect(resolve(source, [target])).toMatchObject({
      status: "resolved",
      resolutionMethod: "exact-preferred-product-id",
      targetEntityIds: ["sap:material:900"],
      resolutionScore: 1,
      ambiguityStatus: "not-ambiguous",
    });
  });

  it("keeps preferredProductId out of generic verified identity summaries", () => {
    const source = entity("wc:part:43", "windchill", "OR:wt.part.WTPart:43", {
      preferredProductId: text("PRD-STEER-8"),
    });

    expect(verifiedIdentityProperties(source, "windchill"))
      .not.toHaveProperty("preferredProductId");
  });

  it("preserves every material in an exact one-to-many identity tier", () => {
    const source = entity("wc:part:6", "windchill", "OR:wt.part.WTPart:6", {
      partNumber: text("WC-6"),
      preferredProductId: text("PRD-6"),
    });
    const targets = [
      entity("sap:material:61", "sap", "MAT-61", {
        materialNumber: text("WC-6"),
        preferredProductId: text("PRD-6"),
      }),
      entity("sap:material:62", "sap", "MAT-62", {
        materialNumber: text("WC-6"),
        preferredProductId: text("PRD-6"),
      }),
    ];

    expect(resolve(source, targets)).toMatchObject({
      status: "resolved",
      resolutionMethod: "exact-identity-field",
      targetEntityIds: ["sap:material:61", "sap:material:62"],
      resolutionScore: 1,
      ambiguityStatus: "not-ambiguous",
    });
  });

  it("retains every eligible candidate considered by an exact identity tier", () => {
    const source = entity("wc:part:60", "windchill", "OR:wt.part.WTPart:60", {
      partNumber: text("WC-60"),
    });
    const selected = entity("sap:material:61", "sap", "MAT-61", {
      materialNumber: text("WC-60"),
    });
    const rejected = entity("sap:material:62", "sap", "MAT-62", {
      materialNumber: text("MAT-62"),
    });
    const missingIdentity = entity("sap:material:63", "sap", "MAT-63");

    const result = resolve(source, [selected, rejected, missingIdentity]);

    expect(result).toMatchObject({
      status: "resolved",
      resolutionMethod: "exact-identity-field",
      targetEntityIds: [selected.id],
      resolutionPolicyVersion: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
      candidates: [
        {
          targetEntityId: selected.id,
          score: 1,
          matchedFieldPair: config.exactIdentityFieldPairs[0],
          disposition: "selected",
        },
        {
          targetEntityId: rejected.id,
          score: 0,
          matchedFieldPair: config.exactIdentityFieldPairs[0],
          disposition: "rejected",
          rejectionReason: "no-exact-identity-match",
        },
        {
          targetEntityId: missingIdentity.id,
          disposition: "rejected",
          rejectionReason: "identity-fields-unavailable",
        },
      ],
    });
    expect(result.candidates[2]).not.toHaveProperty("score");
    expect(result.candidates[2]).not.toHaveProperty("matchedFieldPair");
  });

  it("retains all considered candidates and rejection reasons for preferred-product resolution", () => {
    const source = entity("wc:part:64", "windchill", "OR:wt.part.WTPart:64", {
      preferredProductId: text("PRD-64"),
    });
    const selected = entity("sap:material:65", "sap", "MAT-65", {
      preferredProductId: text("PRD-64"),
    });
    const rejected = entity("sap:material:66", "sap", "MAT-66", {
      preferredProductId: text("PRD-66"),
    });
    const missingIdentity = entity("sap:material:67", "sap", "MAT-67");

    expect(resolve(source, [selected, rejected, missingIdentity])).toMatchObject({
      status: "resolved",
      resolutionMethod: "exact-preferred-product-id",
      targetEntityIds: [selected.id],
      candidates: [
        {
          targetEntityId: selected.id,
          score: 1,
          disposition: "selected",
        },
        {
          targetEntityId: rejected.id,
          score: 0,
          disposition: "rejected",
          rejectionReason: "no-exact-preferred-product-id-match",
        },
        {
          targetEntityId: missingIdentity.id,
          disposition: "rejected",
          rejectionReason: "identity-fields-unavailable",
        },
      ],
    });
  });

  it("resolves observed Windchill Part and SAP Material canonical representations", () => {
    const source = entity(
      "windchill:part-occurrence:42",
      "windchill",
      "OR:wt.part.WTPart:42",
      { partNumber: text("WC-42") },
      "part-occurrence",
    );
    const target = entity(
      "sap:material:42",
      "sap",
      "MAT-42",
      {
        materialNumber: text("MAT-42"),
        preferredProductId: text("PRD-42"),
      },
      "source-representation",
    );

    expect(resolve(source, [target], [{
      sourceEntityId: source.id,
      targetEntityId: target.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
      evidenceIds: ["snapshot-mapping-42"],
    }])).toMatchObject({
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: [target.id],
      supportingEvidenceIds: ["snapshot-mapping-42"],
    });
  });

  it("resolves a backend-derived Windchill Part only through accepted relationship evidence", () => {
    const sourceEntity = entity("wc:subject:42", "windchill", "OR:wt.part.WTPart:42", {}, "part");
    const source = {
      ...sourceEntity,
      provenance: {
        ...sourceEntity.provenance,
        authority: "backend-derived" as const,
      },
    };
    const target = entity(
      "sap:material:42",
      "sap",
      "MAT-42",
      {},
      "source-representation",
    );

    expect(resolve(source, [target], [{
      sourceEntityId: source.id,
      targetEntityId: target.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
      evidenceIds: ["approved-project-assumption-42"],
    }])).toMatchObject({
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: [target.id],
      supportingEvidenceIds: ["approved-project-assumption-42"],
      candidates: [{
        targetEntityId: target.id,
        disposition: "selected",
        supportingEvidenceIds: ["approved-project-assumption-42"],
      }],
    });
  });

  it("does not use identifier fallback for a backend-derived Windchill Part", () => {
    const sourceEntity = entity("wc:subject:43", "windchill", "OR:wt.part.WTPart:43", {
      partNumber: text("MAT-43"),
    });
    const source = {
      ...sourceEntity,
      provenance: {
        ...sourceEntity.provenance,
        authority: "backend-derived" as const,
      },
    };
    const target = entity("sap:material:43", "sap", "MAT-43", {
      materialNumber: text("MAT-43"),
    });

    const withoutRelationshipEvidence = resolve(source, [target]);
    const withoutEvidenceId = resolve(source, [target], [{
      sourceEntityId: source.id,
      targetEntityId: target.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
    }]);

    for (const result of [withoutRelationshipEvidence, withoutEvidenceId]) {
      expect(result).toMatchObject({
        status: "unresolved",
        resolutionMethod: "none",
        targetEntityIds: [],
      });
    }
  });

  it("resolves a fuzzy identity only when it meets the configured threshold", () => {
    const source = entity("wc:part:1", "windchill", "OR:wt.part.WTPart:1", {
      partNumber: text("WC-STEER-001"),
    });
    const close = entity("sap:material:1", "sap", "MAT-1", {
      materialNumber: text("WC-STEER-0001"),
    });
    const distant = entity("sap:material:2", "sap", "MAT-2", {
      materialNumber: text("WC-STEER-01"),
    });
    const missingIdentity = entity("sap:material:3", "sap", "MAT-3");

    const accepted = resolve(source, [close, distant, missingIdentity]);
    const rejected = resolve(source, [distant]);

    expect(accepted.status).toBe("resolved");
    expect(accepted.resolutionMethod).toBe("fuzzy-identity-field");
    expect(accepted.targetEntityIds).toEqual(["sap:material:1"]);
    expect(accepted.resolutionScore).toBeGreaterThanOrEqual(config.minimumFuzzyScore);
    expect(accepted.candidates[0].matchedFieldPair).toEqual(config.fuzzyIdentityFieldPairs[0]);
    expect(accepted.resolutionPolicyVersion).toBe(
      WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
    );
    expect(accepted.candidates[0].disposition).toBe("selected");
    expect(accepted.candidates[1]).toMatchObject({
      targetEntityId: "sap:material:2",
      disposition: "rejected",
      rejectionReason: "fuzzy-score-below-threshold",
    });
    expect(accepted.candidates[2]).toMatchObject({
      targetEntityId: missingIdentity.id,
      disposition: "rejected",
      rejectionReason: "identity-fields-unavailable",
    });
    expect(rejected).toMatchObject({
      status: "unresolved",
      resolutionMethod: "none",
      targetEntityIds: [],
    });
    expect(rejected.candidates[0].score).toBeLessThan(config.minimumFuzzyScore);
    expect(rejected.candidates[0].disposition).toBe("rejected");
  });

  it("marks close high-confidence fuzzy candidates ambiguous", () => {
    const source = entity("wc:part:2", "windchill", "OR:wt.part.WTPart:2", {
      partNumber: text("WC-STEER-001"),
    });
    const first = entity("sap:material:1", "sap", "MAT-1", {
      materialNumber: text("WC-STEER-0001"),
    });
    const second = entity("sap:material:2", "sap", "MAT-2", {
      materialNumber: text("WC-STEER-0010"),
    });
    const hardNegative = entity("sap:material:3", "sap", "MAT-3", {
      materialNumber: text("WC-STEER-01"),
    });

    const result = resolve(source, [first, second, hardNegative]);
    expect(result).toMatchObject({
      status: "ambiguous",
      resolutionMethod: "fuzzy-identity-field",
      targetEntityIds: [],
      ambiguityStatus: "ambiguous",
      candidates: [
        { targetEntityId: first.id, disposition: "ambiguous" },
        { targetEntityId: second.id, disposition: "ambiguous" },
        {
          targetEntityId: hardNegative.id,
          disposition: "rejected",
          rejectionReason: "fuzzy-score-below-threshold",
        },
      ],
    });
    expect(result.candidates.map((candidate) => candidate.targetEntityId))
      .toEqual([first.id, second.id, hardNegative.id]);
    expect(result.candidates.slice(0, 2).every((candidate) =>
      candidate.score !== undefined &&
      candidate.matchedFieldPair?.sourceProperty === "partNumber" &&
      candidate.matchedFieldPair.targetProperty === "materialNumber",
    )).toBe(true);
    expect(result.candidates.some((candidate) => candidate.disposition === "selected"))
      .toBe(false);
  });

  it("accepts matching project relationship evidence before considering property scores", () => {
    const source = entity("wc:part:3", "windchill", "OR:wt.part.WTPart:3", {
      partNumber: text("WC-3"),
    });
    const target = entity("sap:material:3", "sap", "MAT-3", {
      materialNumber: text("MAT-3"),
    });
    const additionalTarget = entity("sap:material:4", "sap", "MAT-4", {
      materialNumber: text("MAT-4"),
    });
    const consideredButUnmapped = entity("sap:material:5", "sap", "MAT-5");

    const result = resolve(source, [target, additionalTarget, consideredButUnmapped], [
      {
        sourceEntityId: source.id,
        targetEntityId: target.id,
        relationshipType: "REPRESENTS_SAME_PRODUCT",
        relationshipBasis: "approved-project-assumption",
        evidenceIds: ["mapping-evidence-3"],
      },
      {
        sourceEntityId: source.id,
        targetEntityId: additionalTarget.id,
        relationshipType: "REPRESENTS_SAME_PRODUCT",
        relationshipBasis: "approved-project-assumption",
        evidenceIds: ["mapping-evidence-4"],
      },
    ]);

    expect(result).toMatchObject({
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: [target.id, additionalTarget.id],
      resolutionScore: null,
      supportingEvidenceIds: ["mapping-evidence-3", "mapping-evidence-4"],
      candidates: [
        { targetEntityId: target.id, disposition: "selected" },
        { targetEntityId: additionalTarget.id, disposition: "selected" },
        {
          targetEntityId: consideredButUnmapped.id,
          disposition: "rejected",
          rejectionReason: "no-accepted-relationship-evidence",
        },
      ],
    });
  });

  it("prefers an explicit accepted pair mapping over a shared-subject representative", () => {
    const source = entity("wc:part:10", "windchill", "OR:wt.part.WTPart:10");
    const explicitTarget = entity("sap:material:10", "sap", "MAT-10");
    const subjectTarget = entity("sap:material:11", "sap", "MAT-11");

    expect(resolve(source, [explicitTarget, subjectTarget], [{
      sourceEntityId: source.id,
      targetEntityId: explicitTarget.id,
      relationshipType: config.relationshipType,
      relationshipBasis: config.relationshipBasis,
      evidenceIds: ["approved-pair-10"],
    }], {}, [subjectTarget.id])).toMatchObject({
      status: "resolved",
      resolutionMethod: "accepted-relationship-evidence",
      targetEntityIds: [explicitTarget.id],
    });
  });

  it("resolves one shared-subject SAP representative before identity matching", () => {
    const source = entity("wc:part:11", "windchill", "OR:wt.part.WTPart:11", {
      partNumber: text("WC-11"),
    });
    const target = entity("sap:material:11", "sap", "MAT-11");

    expect(resolve(source, [target], [], {}, [target.id])).toMatchObject({
      status: "resolved",
      resolutionMethod: "shared-subject-representative",
      targetEntityIds: [target.id],
      resolutionScore: null,
      ambiguityStatus: "not-ambiguous",
    });
  });

  it("accepts a backend-derived source when it is a member of the accepted subject", () => {
    const source = entity("wc:part:14", "windchill", "OR:wt.part.WTPart:14");
    const target = entity("sap:material:14", "sap", "MAT-14");
    const backendDerivedSource: IntelligenceEntity = {
      ...source,
      provenance: { ...source.provenance, authority: "backend-derived" },
    };

    expect(resolve(backendDerivedSource, [target], [], {}, [target.id])).toMatchObject({
      status: "resolved",
      resolutionMethod: "shared-subject-representative",
      targetEntityIds: [target.id],
    });
  });

  it("returns ambiguous for multiple same-subject SAP representatives without identity tie-breaking", () => {
    const source = entity("wc:part:12", "windchill", "OR:wt.part.WTPart:12", {
      partNumber: text("MATCH"),
    });
    const first = entity("sap:material:12", "sap", "MAT-12", {
      materialNumber: text("MATCH"),
    });
    const second = entity("sap:material:13", "sap", "MAT-13");

    expect(resolve(source, [first, second], [], {}, [second.id, first.id])).toMatchObject({
      status: "ambiguous",
      resolutionMethod: "shared-subject-representative",
      targetEntityIds: [],
      resolutionScore: null,
      ambiguityStatus: "ambiguous",
      candidates: [
        { targetEntityId: first.id, disposition: "ambiguous" },
        { targetEntityId: second.id, disposition: "ambiguous" },
      ],
    });
  });

  it("never resolves by comparing entity or native IDs across applications", () => {
    const source = entity("same-id", "windchill", "CROSS-SYSTEM-42", {
      partNumber: text("WC-42"),
    });
    const target = entity("same-id", "sap", "CROSS-SYSTEM-42", {
      materialNumber: text("MAT-42"),
    });

    expect(resolve(source, [target])).toMatchObject({
      status: "unresolved",
      resolutionMethod: "none",
      targetEntityIds: [],
    });
  });

  it("does not read configured properties outside the source-application allowlists", () => {
    const source = entity("wc:part:5", "windchill", "OR:wt.part.WTPart:5", {
      externalIdentifier: text("SHARED"),
    });
    const target = entity("sap:material:5", "sap", "SHARED", {
      externalIdentifier: text("SHARED"),
    });

    expect(resolve(source, [target], [], {
      exactIdentityFieldPairs: [
        { sourceProperty: "externalIdentifier", targetProperty: "externalIdentifier" },
      ],
    })).toMatchObject({
      status: "unresolved",
      resolutionMethod: "none",
      targetEntityIds: [],
    });
  });

  it("uses only source-authoritative Windchill Parts and SAP Materials", () => {
    const source = entity("wc:part:7", "windchill", "OR:wt.part.WTPart:7", {
      partNumber: text("WC-7"),
    });
    const target = entity("sap:material:7", "sap", "MAT-7", {
      materialNumber: text("WC-7"),
    });
    const derivedTarget = {
      ...target,
      provenance: { ...target.provenance, authority: "backend-derived" as const },
    };

    expect(resolve(source, [derivedTarget])).toMatchObject({
      status: "unresolved",
      targetEntityIds: [],
    });
  });

  it("does not treat SAP stock metrics as Material records", () => {
    const source = entity("wc:part:8", "windchill", "OR:wt.part.WTPart:8", {
      partNumber: text("WC-8"),
    });
    const stockMetric = entity(
      "sap:stock-metric:8",
      "sap",
      "STOCK-8",
      { materialNumber: text("WC-8") },
      "stock-metric",
    );

    expect(resolve(source, [stockMetric])).toMatchObject({
      status: "unresolved",
      resolutionMethod: "none",
      targetEntityIds: [],
    });
  });

  it("rejects canonical kinds outside the resolver allowlists", () => {
    const source = entity("wc:part:9", "windchill", "OR:wt.part.WTPart:9", {
      partNumber: text("WC-9"),
    });

    expect(() => resolve(source, [], [], {
      sourceCanonicalKinds: ["change-task" as "part"],
    })).toThrow(RangeError);
  });
});
