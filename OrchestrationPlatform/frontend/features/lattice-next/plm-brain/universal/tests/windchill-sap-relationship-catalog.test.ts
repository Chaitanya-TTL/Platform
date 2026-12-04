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

  it("does not define identifier-string equality for the Part-to-Material rule", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PART_MATERIAL",
    );
    expect(rule).toBeDefined();
    expect(rule?.joinStrategy).not.toBe("identifier-string-equality");
    expect(rule?.joinStrategy).not.toMatch(/identifier.*equality/i);
    expect(rule?.joinEligible).toBe(true);
    expect(rule?.relationshipKind).toBe("RELATED_PRODUCT_RECORD");
  });

  it("stores the canonical shared-product relationship type without its deprecated alias", () => {
    const relationshipTypes = windchillSapRelationshipCatalog.rules.map(
      (rule) => rule.relationshipKind,
    );

    expect(relationshipTypes).toContain("REPRESENTS_SAME_PRODUCT");
    expect(relationshipTypes).not.toContain("REPRESENTS_SAME_PRODUCT_AS");
  });

  it("keeps preferred product context non-join-eligible", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
    );
    expect(rule?.joinEligible).toBe(false);
  });

  it("requires a governed taxonomy mapping for material-type resolution", () => {
    const rule = windchillSapRelationshipCatalog.rules.find(
      (candidate) => candidate.ruleId === "WC_SAP_MATERIAL_TYPE_TAXONOMY",
    );
    expect(rule?.taxonomyMappingRequired).toBe(true);
    expect(rule?.joinStrategy).toBe("governed-taxonomy-mapping");
  });

  it("preserves the five rule statuses and explicit mapping join semantics", () => {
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

    expect(partMaterial?.joinStrategy).toBe(
      "validated-mapping-evidence",
    );
    expect(partStock?.joinStrategy).toBe(
      "explicit-part-to-material-mapping-evidence",
    );
    expect(changeMovement?.joinStrategy).toBe(
      "explicit-change-part-and-part-material-mapping-evidence",
    );
    expect(preferredProduct?.joinEligible).toBe(false);
    expect(materialType?.evidenceStatus).toBe("mapping-required");
  });
});
