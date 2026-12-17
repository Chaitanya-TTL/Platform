import { describe, expect, it } from "vitest";
import {
  WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
  windchillSapRelationshipCatalog,
} from "../catalog/windchill-sap-relationship-catalog";
import { getFieldDefinitionsById } from "../../../contracts/factual-field-registry.v1";

const stableRuleIds = [
  "WC_SAP_PART_MATERIAL",
  "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
  "WC_SAP_PART_TO_STOCK",
  "WC_CHANGE_TO_SAP_MOVEMENT",
  "WC_SAP_MATERIAL_TYPE_TAXONOMY",
] as const;

describe("Windchill-SAP relationship catalog", () => {
  it("defines the five stable rules exactly once", () => {
    expect(WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION).toBeTruthy();
    expect(windchillSapRelationshipCatalog.version).toBe(
      WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
    );
    expect(
      windchillSapRelationshipCatalog.rules
        .map((rule) => rule.ruleId)
        .sort(),
    ).toEqual([...stableRuleIds].sort());
    for (const ruleId of stableRuleIds) {
      expect(
        windchillSapRelationshipCatalog.rules.filter((rule) => rule.ruleId === ruleId),
      ).toHaveLength(1);
    }
  });

  it("references only factual fields registered in the factual-field registry", () => {
    for (const rule of windchillSapRelationshipCatalog.rules) {
      for (const fieldId of rule.factualFieldIds) {
        expect(getFieldDefinitionsById(fieldId).length, fieldId).toBeGreaterThan(0);
      }
    }
  });

  it("separates the accepted Part-to-Material relationship from record resolution", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PART_MATERIAL",
    );
    expect(rule).toBeDefined();
    expect(rule?.joinStrategy).toBe("bounded-target-record-resolution");
    expect(rule?.joinEligible).toBe(true);
    expect(rule?.relationshipKind).toBe("REPRESENTS_SAME_PRODUCT");
    expect(rule?.relationshipBasis).toBe("approved-project-assumption");
    expect(rule?.sourceKinds).toEqual(["part"]);
    expect(rule?.targetKinds).toEqual(["material"]);
    expect(rule?.resolution?.sourceCanonicalKinds).toEqual([
      "part",
      "part-occurrence",
    ]);
    expect(rule?.resolution?.targetCanonicalKinds).toEqual([
      "material",
      "source-representation",
    ]);
    expect(rule?.resolutionOrder).toEqual([
      "accepted-relationship-evidence",
      "shared-subject-representative",
      "exact-supported-identity-fields",
      "exact-shared-preferred-product-id",
      "high-confidence-fuzzy-product-identity",
    ]);
    expect(rule?.resolution?.minimumFuzzyScore).toBe(0.92);
    expect(rule?.resolution?.fuzzyIdentityFieldPairs).toEqual([
      { sourceProperty: "partNumber", targetProperty: "materialNumber" },
    ]);
  });

  it("stores the canonical shared-product relationship type without its deprecated alias", () => {
    const relationshipTypes = windchillSapRelationshipCatalog.rules.map(
      (rule) => rule.relationshipKind,
    );

    expect(relationshipTypes).toContain("REPRESENTS_SAME_PRODUCT");
    expect(relationshipTypes).not.toContain("REPRESENTS_SAME_PRODUCT_AS");
  });

  it("follows affected Parts without inferring Change Notice causality", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_CHANGE_TO_SAP_MOVEMENT",
    );
    expect(rule?.factualFieldIds).toContain("windchill.change-notice.number");
    expect(rule?.factualFieldIds).toContain("sap.material-movement.material-document");
    expect(rule?.joinStrategy).toBe(
      "bounded-target-record-resolution-after-affected-part-selection",
    );
    expect(rule?.evidenceStatus).toBe("non-causal");
    expect(rule?.path).toContain("affected-parts");
  });

  it("allows a shared preferredProductId to join product records", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
    );
    expect(rule?.joinEligible).toBe(true);
    expect(rule?.joinStrategy).toBe("preferred-product-id-equality");
  });

  it("requires a governed taxonomy mapping for material-type resolution", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_MATERIAL_TYPE_TAXONOMY",
    );
    expect(rule?.taxonomyMappingRequired).toBe(true);
    expect(rule?.joinStrategy).toBe("governed-taxonomy-mapping");
  });

  it("preserves the five rule statuses and bounded Part-to-Material resolution semantics", () => {
    const statuses = Object.fromEntries(
      windchillSapRelationshipCatalog.rules.map((rule) => [
        rule.ruleId,
        rule.evidenceStatus,
      ]),
    );
    expect(statuses).toEqual({
      WC_SAP_PART_MATERIAL: "project-assumption",
      WC_SAP_PREFERRED_PRODUCT_CONTEXT: "unverified-context",
      WC_SAP_PART_TO_STOCK: "source-authoritative",
      WC_CHANGE_TO_SAP_MOVEMENT: "non-causal",
      WC_SAP_MATERIAL_TYPE_TAXONOMY: "mapping-required",
    });

    const partMaterial = windchillSapRelationshipCatalog.rules.find(
      (rule) => rule.ruleId === "WC_SAP_PART_MATERIAL",
    );
    const partStock = windchillSapRelationshipCatalog.rules.find(
      (rule) => rule.ruleId === "WC_SAP_PART_TO_STOCK",
    );
    const changeMovement = windchillSapRelationshipCatalog.rules.find(
      (rule) => rule.ruleId === "WC_CHANGE_TO_SAP_MOVEMENT",
    );
    const preferredProduct = windchillSapRelationshipCatalog.rules.find(
      (rule) => rule.ruleId === "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
    );
    const materialType = windchillSapRelationshipCatalog.rules.find(
      (rule) => rule.ruleId === "WC_SAP_MATERIAL_TYPE_TAXONOMY",
    );

    expect(partMaterial?.joinStrategy).toBe("bounded-target-record-resolution");
    expect(partStock?.joinStrategy).toBe(
      "bounded-target-record-resolution",
    );
    expect(changeMovement?.joinStrategy).toBe(
      "bounded-target-record-resolution-after-affected-part-selection",
    );
    expect(preferredProduct?.joinEligible).toBe(true);
    expect(materialType?.evidenceStatus).toBe("mapping-required");
  });
});
