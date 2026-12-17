import { describe, expect, it } from "vitest";
import type { GenericFactV1 } from "../../contracts/factual-evidence-v1";
import type {
  EngineeringProvenance,
  IntelligenceEntity,
} from "../../contracts/intelligence-v1";
import { resolveWindchillSapFactScope } from "./windchill-sap-relationship-resolver";

const observedAt = "2026-12-01T10:00:00Z";

function provenance(
  source: "windchill" | "sap",
  nativeId: string,
): EngineeringProvenance {
  return {
    source,
    provider: `${source}-fixture`,
    nativeId,
    observedAt,
    authority: "source-authoritative",
  };
}

function entity(
  id: string,
  source: "windchill" | "sap",
  kind: "part" | "material",
  properties: Record<string, string>,
): IntelligenceEntity {
  const entityProvenance = provenance(source, `${source}:${id}`);
  return {
    id,
    kind,
    displayName: id,
    identityQuality: "native",
    assertion: "fact",
    properties: Object.fromEntries(
      Object.entries(properties).map(([key, text]) => [key, { type: "text", text }]),
    ),
    provenance: entityProvenance,
    temporal: { assembledAt: observedAt, capturedAt: observedAt, freshness: "current" },
  };
}

function fact(
  owner: IntelligenceEntity,
  fieldId: string,
  sourceFieldName: string,
  value: string,
): GenericFactV1 {
  return {
    contractVersion: "1.0",
    factId: `fact:${owner.id}:${fieldId}`,
    investigationId: "accepted-investigation",
    subjectId: "windchill:part-1",
    sourceApplication: owner.provenance.source!,
    sourceEntityId: owner.id,
    sourceNativeId: owner.provenance.nativeId,
    canonicalEntityKind: owner.kind,
    fieldId,
    sourceFieldName,
    displayLabel: sourceFieldName,
    factRole: "entity-identity",
    exactSourceValue: value,
    sourceValueType: "identifier",
    valueType: "identifier",
    dimensions: [],
    evidenceIds: [`evidence:${owner.id}:${fieldId}`],
    freshness: "current",
    completeness: "complete",
    derivationStatus: "raw",
    transformationTrace: [],
    citationIds: [`citation:${owner.id}:${fieldId}`],
    citationEligible: true,
    sourceAuthority: "source-authoritative",
    provenance: owner.provenance,
  };
}

const plan = {
  linkedEntityIds: ["windchill:part-1"],
  exactIdentifiers: [],
  fieldIds: ["sap.stock.available"],
} as const;

describe("resolveWindchillSapFactScope", () => {
  it("does not reverse-resolve a Windchill Part from a SAP Material identifier", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "PUMP-100",
    });
    const material = entity("sap:material-3874", "sap", "material", {
      materialNumber: "3874",
    });

    const result = resolveWindchillSapFactScope(
      [part, material],
      [],
      {
        linkedEntityIds: [],
        exactIdentifiers: [material.provenance.nativeId],
        fieldIds: ["sap.stock.available"],
      },
    );

    expect(result.targetEntityIds).toEqual([]);
    expect(result.candidateEntityIds).toEqual([]);
    expect(result.resolutionState).toBe("not-applicable");
  });

  it("resolves exact shared identity fields with field-level evidence", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "PUMP-100",
    });
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "PUMP-100",
    });

    const result = resolveWindchillSapFactScope(
      [part, material],
      [
        fact(part, "windchill.part.number", "requirements.part.number", "PUMP-100"),
        fact(material, "sap.material.material-number", "materialNumber", "PUMP-100"),
      ],
      plan,
    );

    expect(result.targetEntityIds).toEqual(["sap:material-1"]);
    expect(result.resolutionState).toBe("resolved");
    expect(result.matches[0]).toMatchObject({
      sourceEntityId: "windchill:part-1",
      targetEntityId: "sap:material-1",
      sourceFieldPath: "requirements.part.number",
      targetFieldPath: "materialNumber",
      sourceValue: "PUMP-100",
      targetValue: "PUMP-100",
      matchMethod: "identity-exact",
    });
    expect(result.matches[0].evidenceIds).toContain(
      "evidence:windchill:part-1:windchill.part.number",
    );
    expect(result.matches[0].citationIds).toContain(
      "citation:sap:material-1:sap.material.material-number",
    );
  });

  it("maps the registered Windchill Part identity fields to SAP Material identity", () => {
    const part = entity("windchill:part-1", "windchill", "part", {});
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "0000003874",
    });

    const result = resolveWindchillSapFactScope(
      [part, material],
      [
        fact(
          part,
          "windchill.part.identity",
          "requirements.part.id",
          "0000003874",
        ),
        fact(
          part,
          "windchill.part.native-id",
          "versions.partId",
          "0000003874",
        ),
        fact(
          material,
          "sap.material.material-number",
          "materialNumber",
          "0000003874",
        ),
      ],
      plan,
    );

    expect(result.targetEntityIds).toEqual(["sap:material-1"]);
    expect(result.matches[0]).toMatchObject({
      sourceEntityId: "windchill:part-1",
      targetEntityId: "sap:material-1",
      sourceFieldPath: "requirements.part.id",
      targetFieldPath: "materialNumber",
      sourceValue: "0000003874",
      targetValue: "0000003874",
      matchMethod: "identity-exact",
    });
    expect(result.matches[0].sourceEvidenceIds).toEqual(expect.arrayContaining([
      "evidence:windchill:part-1:windchill.part.identity",
      "evidence:windchill:part-1:windchill.part.native-id",
    ]));
  });

  it("does not authorize an exact identity pair without source and target evidence", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "PUMP-100",
    });
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "PUMP-100",
    });

    const result = resolveWindchillSapFactScope([part, material], [], plan);

    expect(result.matches).toHaveLength(1);
    expect(result.targetEntityIds).toEqual([]);
    expect(result.candidateEntityIds).toEqual([]);
    expect(result.resolutionState).toBe("unresolved");
  });

  it("resolves an exact shared preferredProductId before fuzzy matching", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      preferredProductId: "PRODUCT-77",
      partNumber: "P-100",
    });
    const material = entity("sap:material-1", "sap", "material", {
      preferredProductId: "PRODUCT-77",
      materialNumber: "M-200",
    });

    const result = resolveWindchillSapFactScope(
      [part, material],
      [
        fact(part, "windchill.part.preferred-product-id", "preferredProductId", "PRODUCT-77"),
        fact(material, "sap.material.preferred-product-id", "preferredProductId", "PRODUCT-77"),
      ],
      plan,
    );

    expect(result.targetEntityIds).toEqual(["sap:material-1"]);
    expect(result.matches[0]).toMatchObject({
      sourceFieldPath: "preferredProductId",
      targetFieldPath: "preferredProductId",
      matchMethod: "preferred-product-id",
      sourceValue: "PRODUCT-77",
      targetValue: "PRODUCT-77",
    });
  });

  it("maps differing Part and Material identifiers without a score threshold", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "PUMP-1001",
    });
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "PUMP-1002",
    });
    const facts = [
      fact(part, "windchill.part.number", "requirements.part.number", "PUMP-1001"),
      fact(material, "sap.material.material-number", "materialNumber", "PUMP-1002"),
    ];

    const result = resolveWindchillSapFactScope([part, material], facts, {
      ...plan,
    });

    expect(result.targetEntityIds).toEqual(["sap:material-1"]);
    expect(result.matches[0]).toMatchObject({
      sourceFieldPath: "requirements.part.number",
      targetFieldPath: "materialNumber",
      sourceValue: "PUMP-1001",
      targetValue: "PUMP-1002",
      matchMethod: "fuzzy-field-mapping",
      fuzzyScore: expect.any(Number),
    });
    expect(result.matches[0].fuzzyScore).toBeCloseTo(8 / 9);
    expect(result.fuzzyCandidates[0]).toMatchObject({
      targetEntityId: "sap:material-1",
      sourceValue: "PUMP-1001",
      targetValue: "PUMP-1002",
      resolverVersion: expect.any(String),
      catalogVersion: expect.any(String),
    });
  });

  it("retains every fuzzy target, including low-similarity candidates", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "PUMP-1001",
    });
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "PUMP-1002",
    });
    const unrelatedMaterial = entity("sap:material-2", "sap", "material", {
      materialNumber: "MOTOR-9000",
    });
    const facts = [
      fact(part, "windchill.part.number", "requirements.part.number", "PUMP-1001"),
      fact(material, "sap.material.material-number", "materialNumber", "PUMP-1002"),
      fact(
        unrelatedMaterial,
        "sap.material.material-number",
        "materialNumber",
        "MOTOR-9000",
      ),
    ];

    const result = resolveWindchillSapFactScope(
      [part, unrelatedMaterial, material],
      facts,
      plan,
    );

    expect(result.targetEntityIds).toEqual(["sap:material-1", "sap:material-2"]);
    expect(result.candidateEntityIds).toEqual(["sap:material-1", "sap:material-2"]);
    expect(result.resolutionState).toBe("resolved");
    expect(result.fuzzyCandidates).toHaveLength(2);
    expect(result.fuzzyCandidates.map((candidate) => candidate.targetEntityId)).toEqual([
      "sap:material-2",
      "sap:material-1",
    ]);
    expect(result.matches.map((match) => match.matchMethod)).toEqual([
      "fuzzy-field-mapping",
      "fuzzy-field-mapping",
    ]);
  });

  it("does not suppress a low-similarity Part-to-Material field mapping", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "MOTOR-17",
    });
    const material = entity("sap:material-1", "sap", "material", {
      materialNumber: "PUMP-42",
    });
    const facts = [
      fact(part, "windchill.part.number", "requirements.part.number", "MOTOR-17"),
      fact(material, "sap.material.material-number", "materialNumber", "PUMP-42"),
    ];

    const result = resolveWindchillSapFactScope([part, material], facts, plan);

    expect(result.targetEntityIds).toEqual(["sap:material-1"]);
    expect(result.resolutionState).toBe("resolved");
    expect(result.fuzzyCandidates[0].score).toBeLessThan(0.9);
    expect(result.matches[0].matchMethod).toBe("fuzzy-field-mapping");
  });

  it("preserves every competing fuzzy target without ranking or selecting one", () => {
    const part = entity("windchill:part-1", "windchill", "part", {
      partNumber: "BRACKET-100",
    });
    const first = entity("sap:material-1", "sap", "material", {
      materialNumber: "BRACKET-101",
    });
    const second = entity("sap:material-2", "sap", "material", {
      materialNumber: "BRACKET-102",
    });
    const facts = [
      fact(part, "windchill.part.number", "requirements.part.number", "BRACKET-100"),
      fact(first, "sap.material.material-number", "materialNumber", "BRACKET-101"),
      fact(second, "sap.material.material-number", "materialNumber", "BRACKET-102"),
    ];

    const result = resolveWindchillSapFactScope([part, first, second], facts, plan);

    expect(result.targetEntityIds).toEqual(["sap:material-1", "sap:material-2"]);
    expect(result.resolutionState).toBe("resolved");
    expect(result.candidateEntityIds).toEqual(["sap:material-1", "sap:material-2"]);
    expect(result.matches).toHaveLength(2);
    expect(result.fuzzyCandidates.map((candidate) => candidate.targetEntityId)).toEqual([
      "sap:material-1",
      "sap:material-2",
    ]);
  });

  it("does not infer a relationship from application co-presence alone", () => {
    const part = entity("windchill:part-1", "windchill", "part", {});
    const material = entity("sap:material-1", "sap", "material", {});

    const result = resolveWindchillSapFactScope([part, material], [], plan);

    expect(result.candidateEntityIds).toEqual([]);
    expect(result.targetEntityIds).toEqual([]);
    expect(result.resolutionState).toBe("unresolved");
  });

  it("retains every valid target from accepted one-to-many relationship evidence", () => {
    const part = entity("windchill:part-1", "windchill", "part", {});
    const first = entity("sap:material-1", "sap", "material", {});
    const second = entity("sap:material-2", "sap", "material", {});

    const result = resolveWindchillSapFactScope([part, first, second], [], {
      ...plan,
      acceptedRelationshipEvidence: [
        {
          sourceEntityId: part.id,
          targetEntityId: first.id,
          ruleId: "WC_SAP_PART_MATERIAL",
          sourcePath: "properties.partNumber",
          targetPath: "properties.materialNumber",
          sourceValue: "P-100",
          targetValue: "M-100",
          evidenceIds: ["mapping-evidence-1"],
          citationIds: ["mapping-citation-1"],
        },
        {
          sourceEntityId: part.id,
          targetEntityId: second.id,
          ruleId: "WC_SAP_PART_MATERIAL",
          sourcePath: "properties.partNumber",
          targetPath: "properties.materialNumber",
          sourceValue: "P-100",
          targetValue: "M-101",
          evidenceIds: ["mapping-evidence-2"],
          citationIds: ["mapping-citation-2"],
        },
      ],
    });

    expect(result.targetEntityIds).toEqual(["sap:material-1", "sap:material-2"]);
    expect(result.matches).toHaveLength(2);
    expect(result.matches.map((match) => match.matchMethod)).toEqual([
      "accepted-evidence",
      "accepted-evidence",
    ]);
  });
});
