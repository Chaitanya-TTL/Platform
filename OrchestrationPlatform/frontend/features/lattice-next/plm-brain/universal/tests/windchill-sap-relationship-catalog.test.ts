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

  it("treats the Part and Material as identity-equivalent product records", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PART_MATERIAL",
    );
    expect(rule).toBeDefined();
    expect(rule?.joinStrategy).toBe(
      "cross-application-product-identity-exact-then-fuzzy-all-candidates",
    );
    expect(rule?.joinEligible).toBe(true);
    expect(rule?.relationshipKind).toBe("RELATED_PRODUCT_RECORD");
  });

  it("retains every fuzzy field-mapping candidate without a score gate", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PART_MATERIAL",
    );
    expect(rule?.allowedUse).toContain("exact");
    expect(rule?.allowedUse).toContain("retain every fuzzy candidate");
    expect(rule?.limitations).toContain(
      "Fuzzy scores are descriptive only and do not filter, rank, or cap candidates.",
    );
    expect(rule?.joinStrategy).toBe(
      "cross-application-product-identity-exact-then-fuzzy-all-candidates",
    );
  });

  it("supports direct Change Notice number to SAP material document mapping", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_CHANGE_TO_SAP_MOVEMENT",
    );
    expect(rule?.factualFieldIds).toContain("windchill.change-notice.number");
    expect(rule?.factualFieldIds).toContain("sap.material-movement.material-document");
    expect(rule?.joinStrategy).toBe(
      "change-notice-number-to-material-document-or-affected-part-path",
    );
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

  it("preserves the five rule statuses and approved relationship joins", () => {
    const statuses = Object.fromEntries(
      windchillSapRelationshipCatalog.rules.map((rule) => [
        rule.ruleId,
        rule.evidenceStatus,
      ]),
    );
    expect(statuses).toEqual({
      WC_SAP_PART_MATERIAL: "project-assumption",
      WC_SAP_PREFERRED_PRODUCT_CONTEXT: "project-assumption",
      WC_SAP_PART_TO_STOCK: "source-authoritative",
      WC_CHANGE_TO_SAP_MOVEMENT: "causal-inference",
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

    expect(partMaterial?.joinStrategy).toBe(
      "cross-application-product-identity-exact-then-fuzzy-all-candidates",
    );
    expect(partStock?.joinStrategy).toBe("cross-application-product-identity-or-preferred-product-id");
    expect(changeMovement?.joinStrategy).toBe(
      "change-notice-number-to-material-document-or-affected-part-path",
    );
    expect(preferredProduct?.joinEligible).toBe(true);
    expect(materialType?.evidenceStatus).toBe("mapping-required");
  });
});
