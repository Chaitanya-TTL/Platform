export const WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION = "windchill-sap-v1";

export type WindchillSapStableRuleId =
  | "WC_SAP_PART_MATERIAL"
  | "WC_SAP_PREFERRED_PRODUCT_CONTEXT"
  | "WC_SAP_PART_TO_STOCK"
  | "WC_CHANGE_TO_SAP_MOVEMENT"
  | "WC_SAP_MATERIAL_TYPE_TAXONOMY";

export type WindchillSapRelationshipRule = {
  readonly ruleId: WindchillSapStableRuleId;
  readonly relationshipKind: string;
  readonly sourceApplication: "windchill";
  readonly targetApplication: "sap";
  readonly sourceKinds: readonly string[];
  readonly targetKinds: readonly string[];
  readonly factualFieldIds: readonly string[];
  readonly direction: "windchill-to-sap";
  readonly path: readonly string[];
  readonly cardinality: string;
  readonly evidenceStatus: "project-assumption" | "unverified-context" | "source-authoritative" | "non-causal" | "mapping-required";
  readonly allowedUse: string;
  readonly limitations: readonly string[];
  readonly joinEligible: boolean;
  readonly joinStrategy: string;
  readonly taxonomyMappingRequired?: boolean;
  readonly provenance: {
    readonly title: "SAP-Windchill Relationship Mapping";
    readonly revision: "Corrected Review Draft - Version 3";
  };
};

export type WindchillSapRelationshipCatalog = {
  readonly version: typeof WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION;
  readonly rules: readonly WindchillSapRelationshipRule[];
};

const pdfProvenance = {
  title: "SAP-Windchill Relationship Mapping",
  revision: "Corrected Review Draft - Version 3",
} as const;

export const windchillSapRelationshipCatalog: WindchillSapRelationshipCatalog = {
  version: WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION,
  rules: [
    {
      ruleId: "WC_SAP_PART_MATERIAL",
      relationshipKind: "RELATED_PRODUCT_RECORD",
      sourceApplication: "windchill",
      targetApplication: "sap",
      sourceKinds: ["part"],
      targetKinds: ["material"],
      factualFieldIds: [
        "windchill.part.identity",
        "windchill.part.number",
        "sap.material.material-number",
      ],
      direction: "windchill-to-sap",
      path: ["windchill-part", "sap-material"],
      cardinality: "one-to-many supported for the resolved pilot",
      evidenceStatus: "project-assumption",
      allowedUse:
        "Resolve SAP Material targets only through an accepted instance-level edge or validated deterministic mapping evidence.",
      limitations: [
        "The rule-level project assumption does not identify a record-level Part/Material pair.",
        "Distinct identifier values must not be compared by string equality or fuzzy matching.",
      ],
      joinEligible: true,
      joinStrategy: "accepted-instance-edge-or-validated-mapping-evidence",
      provenance: pdfProvenance,
    },
    {
      ruleId: "WC_SAP_PREFERRED_PRODUCT_CONTEXT",
      relationshipKind: "SHARES_PRODUCT_CONTEXT",
      sourceApplication: "windchill",
      targetApplication: "sap",
      sourceKinds: ["part"],
      targetKinds: ["material"],
      factualFieldIds: [
        "windchill.part.preferred-product-id",
        "sap.material.preferred-product-id",
      ],
      direction: "windchill-to-sap",
      path: ["windchill-part-preferred-product-id", "sap-material-preferred-product-id"],
      cardinality: "source-rule dependent",
      evidenceStatus: "unverified-context",
      allowedUse: "Provide supporting product context only.",
      limitations: [
        "Authority and population rules are not verified.",
        "A shared preferredProductId does not establish a Part-to-Material join.",
      ],
      joinEligible: false,
      joinStrategy: "none-context-only",
      provenance: pdfProvenance,
    },
    {
      ruleId: "WC_SAP_PART_TO_STOCK",
      relationshipKind: "RELATED_PRODUCT_RECORD_TO_STOCK",
      sourceApplication: "windchill",
      targetApplication: "sap",
      sourceKinds: ["part"],
      targetKinds: ["stock-metric"],
      factualFieldIds: [
        "windchill.part.identity",
        "windchill.part.number",
        "sap.material.material-number",
        "sap.stock.blocked",
        "sap.stock.inventory-value",
        "sap.stock.physical",
        "sap.stock.quality-inspection",
        "sap.stock.restricted-use",
        "sap.stock.returns",
        "sap.stock.in-transfer",
        "sap.stock.unrestricted",
        "sap.stock.valuated-quantity",
        "sap.stock.plant",
        "sap.stock.value",
        "sap.stock.unit",
        "sap.stock.currency",
        "sap.stock.data-source",
        "sap.stock.fallback-active",
        "sap.stock.snapshot-captured-at",
        "sap.stock.record-kind",
      ],
      direction: "windchill-to-sap",
      path: [
        "windchill-part",
        "accepted-part-to-sap-material-edge",
        "sap-material",
        "sap-stock-record",
      ],
      cardinality: "one-to-many",
      evidenceStatus: "source-authoritative",
      allowedUse:
        "Traverse an accepted Rule 1 edge to retrieve SAP-owned stock facts and preserve plant/dimension context.",
      limitations: [
        "Stock values are SAP-owned and must not be inferred from Windchill.",
        "The path requires an accepted instance-level Material resolution.",
      ],
      joinEligible: true,
      joinStrategy: "traverse-wc-sap-part-material",
      provenance: pdfProvenance,
    },
    {
      ruleId: "WC_CHANGE_TO_SAP_MOVEMENT",
      relationshipKind: "CHANGE_NOTICE_AFFECTED_PART_TO_MATERIAL_MOVEMENT",
      sourceApplication: "windchill",
      targetApplication: "sap",
      sourceKinds: ["change-notice"],
      targetKinds: ["material-movement"],
      factualFieldIds: [
        "windchill.change-notice.affected-parts",
        "sap.material-movement.material-document",
        "sap.material-movement.movement-type",
        "sap.material-movement.posting-date",
        "sap.material-movement.quantity-delta",
        "sap.material-movement.inventory-value-delta",
        "sap.material-movement.unit",
        "sap.material-movement.currency",
      ],
      direction: "windchill-to-sap",
      path: [
        "windchill-change-notice",
        "affected-parts",
        "windchill-part",
        "accepted-part-to-sap-material-edge",
        "sap-material",
        "sap-material-movement",
      ],
      cardinality: "one-to-many",
      evidenceStatus: "non-causal",
      allowedUse:
        "Use accepted affected-part and Material-to-movement evidence to inspect related SAP movements.",
      limitations: [
        "A later posting date or matching description does not establish causation.",
        "SAP movement facts remain the source-authoritative evidence.",
      ],
      joinEligible: true,
      joinStrategy: "traverse-change-affected-part-and-accepted-part-material-edge",
      provenance: pdfProvenance,
    },
    {
      ruleId: "WC_SAP_MATERIAL_TYPE_TAXONOMY",
      relationshipKind: "MATERIAL_TYPE_TAXONOMY",
      sourceApplication: "windchill",
      targetApplication: "sap",
      sourceKinds: ["part"],
      targetKinds: ["material"],
      factualFieldIds: [
        "windchill.part.product-view",
        "windchill.part.material-composition",
        "sap.material.material-type",
      ],
      direction: "windchill-to-sap",
      path: ["windchill-part-classification", "governed-taxonomy-mapping", "sap-material-type"],
      cardinality: "many-to-many",
      evidenceStatus: "mapping-required",
      allowedUse:
        "Resolve classification context only through an approved taxonomy mapping.",
      limitations: [
        "Raw value equality is prohibited.",
        "Resolution fails without a governed taxonomy mapping.",
      ],
      joinEligible: false,
      joinStrategy: "governed-taxonomy-mapping",
      taxonomyMappingRequired: true,
      provenance: pdfProvenance,
    },
  ],
};
