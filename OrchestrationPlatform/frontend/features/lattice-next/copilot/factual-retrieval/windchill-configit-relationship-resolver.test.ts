import { describe, expect, it } from "vitest";
import type { EngineeringProvenance, IntelligenceEntity } from "../../contracts/intelligence-v1";
import { FACTUAL_FIELD_REGISTRY } from "../../contracts/factual-field-registry.v1";
import { windchillConfigitRelationshipCatalog } from "./windchill-configit-relationship-catalog";
import { resolveWindchillConfigitFactScope } from "./windchill-configit-relationship-resolver";

const observedAt = "2026-12-10T00:00:00Z";
const configitFields = FACTUAL_FIELD_REGISTRY.fields.filter(
  (field) => field.sourceApplication === "configit",
);
const configitKinds = [...new Set(configitFields.flatMap((field) => field.canonicalEntityKinds))];

function provenance(source: "windchill" | "configit", nativeId: string): EngineeringProvenance {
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
  source: "windchill" | "configit",
  kind: string,
  nativeId: string,
): IntelligenceEntity {
  return {
    id,
    kind,
    displayName: id,
    identityQuality: "native",
    assertion: "fact",
    properties: {},
    sourceFieldMetadata: {},
    provenance: provenance(source, nativeId),
    temporal: { assembledAt: observedAt, capturedAt: observedAt, freshness: "current" },
  };
}

describe("Windchill-Configit field-wired candidate scope", () => {
  it("does not reverse-resolve a Windchill Part from a Configit identifier", () => {
    const part = entity("wc-part-3874", "windchill", "part", "OR:wt.part.WTPart:3874");
    const workItemKind = configitFields.find((field) =>
      field.fieldId === "configit.work-item.identity")!.canonicalEntityKinds[0];
    const workItem = entity("configit-item-3874", "configit", workItemKind, "3874");

    const result = resolveWindchillConfigitFactScope(
      [part, workItem],
      { linkedEntityIds: [], exactIdentifiers: [workItem.provenance.nativeId], fieldIds: ["configit.work-item.identity"] },
    );

    expect(result.targetEntityIds).toEqual([]);
    expect(result.candidateEntityIds).toEqual([]);
    expect(result.resolutionState).toBe("unresolved");
  });

  it("defines the complete three-by-forty-four approved mapping", () => {
    const rule = windchillConfigitRelationshipCatalog.rules[0];
    const registeredConfigitIds = configitFields.map((field) => field.fieldId).sort();

    expect(rule.sourceFieldIds).toEqual([
      "windchill.part.identity",
      "windchill.part.native-id",
      "windchill.part.number",
    ]);
    expect(rule.targetFieldIds).toHaveLength(44);
    expect(new Set(rule.targetFieldIds).size).toBe(44);
    expect([...rule.targetFieldIds].sort()).toEqual(registeredConfigitIds);
    expect(rule.sourceFieldIds.flatMap((sourceId) =>
      rule.targetFieldIds.map((targetId) => `${sourceId}::${targetId}`),
    )).toHaveLength(132);
  });

  it("includes all authoritative Configit candidates without URI or cross-system ID matching", () => {
    const part = entity("wc-part-3874", "windchill", "part", "OR:wt.part.WTPart:3874");
    const workItemKind = configitFields.find((field) =>
      field.fieldId === "configit.work-item.identity")!.canonicalEntityKinds[0];
    const featureKind = configitFields.find((field) =>
      field.fieldId === "configit.feature.identity")!.canonicalEntityKinds[0];
    const workItem = entity("configit-item-3874", "configit", workItemKind, "3874");
    const feature = entity("configit-feature-91", "configit", featureKind, "91");
    const derived: IntelligenceEntity = {
      ...entity("configit-derived-1", "configit", workItemKind, "derived-1"),
      provenance: { ...provenance("configit", "derived-1"), authority: "backend-derived" },
    };

    const result = resolveWindchillConfigitFactScope(
      [part, workItem, feature, derived],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["configit.work-item.identity"] },
    );

    expect(result.resolutionState).toBe("assumed");
    expect(result.targetEntityIds).toEqual([workItem.id, feature.id].sort());
    expect(result.candidateEntityIds).toEqual([workItem.id, feature.id].sort());
    expect(result.matches).toEqual([]);
  });

  it("does not select a Part by matching its native ID to a Configit native ID", () => {
    const part = entity("wc-part-42", "windchill", "part", "42");
    const workItemKind = configitFields.find((field) =>
      field.fieldId === "configit.work-item.identity")!.canonicalEntityKinds[0];
    const workItem = entity("configit-item-42", "configit", workItemKind, "42");

    const result = resolveWindchillConfigitFactScope(
      [part, workItem],
      { linkedEntityIds: [], exactIdentifiers: [], fieldIds: ["configit.work-item.identity"] },
    );

    expect(result.resolutionState).toBe("unresolved");
    expect(result.targetEntityIds).toEqual([]);
  });

  it("excludes provisional and non-authoritative Configit candidates without dropping valid ones", () => {
    const part = entity("wc-part-1", "windchill", "part", "wc-native-1");
    const workItemKind = configitFields.find((field) =>
      field.fieldId === "configit.work-item.identity")!.canonicalEntityKinds[0];
    const valid = entity("configit-valid", "configit", workItemKind, "cfg-valid");
    const provisional: IntelligenceEntity = {
      ...entity("configit-provisional", "configit", workItemKind, "cfg-provisional"),
      identityQuality: "provisional",
    };
    const derived: IntelligenceEntity = {
      ...entity("configit-derived", "configit", workItemKind, "cfg-derived"),
      provenance: { ...provenance("configit", "cfg-derived"), authority: "backend-derived" },
    };

    const result = resolveWindchillConfigitFactScope(
      [part, valid, provisional, derived],
      { linkedEntityIds: [part.id], exactIdentifiers: [], fieldIds: ["configit.work-item.identity"] },
    );

    expect(result.targetEntityIds).toEqual([valid.id]);
  });
});
