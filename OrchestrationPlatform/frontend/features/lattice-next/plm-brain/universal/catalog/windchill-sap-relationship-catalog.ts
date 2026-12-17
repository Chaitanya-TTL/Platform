export const WINDCHILL_SAP_RELATIONSHIP_CATALOG_VERSION = "windchill-sap-v2";

export type WindchillSapIdentityFieldPair = {
  readonly sourceProperty: string;
  readonly targetProperty: string;
};

export type WindchillSapSourceCanonicalKind = "part" | "part-occurrence";
export type WindchillSapTargetCanonicalKind = "material" | "source-representation";

export type WindchillSapRecordResolutionConfiguration = {
  readonly sourceCanonicalKinds: readonly WindchillSapSourceCanonicalKind[];
  readonly targetCanonicalKinds: readonly WindchillSapTargetCanonicalKind[];
  readonly exactIdentityFieldPairs: readonly WindchillSapIdentityFieldPair[];
  readonly preferredProductIdProperty: string;
  readonly fuzzyIdentityFieldPairs: readonly WindchillSapIdentityFieldPair[];
  readonly minimumFuzzyScore: number;
  readonly ambiguityScoreDelta: number;
};

export type WindchillSapStableRuleId =
  | "WC_SAP_PART_MATERIAL"
  | "WC_SAP_PREFERRED_PRODUCT_CONTEXT"
  | "WC_SAP_PART_TO_STOCK"
  | "WC_CHANGE_TO_SAP_MOVEMENT"
  | "WC_SAP_MATERIAL_TYPE_TAXONOMY";

export type WindchillSapRelationshipRule = {
  readonly ruleId: WindchillSapStableRuleId;
  readonly relationshipKind: string;
  readonly relationshipBasis?: string;
  readonly sourceApplication: "windchill";
  readonly targetApplication: "sap";
  readonly sourceKinds: readonly string[];
  readonly targetKinds: readonly string[];
  readonly factualFieldIds: readonly string[];
  readonly direction: "windchill-to-sap";
  readonly path: readonly string[];
  readonly cardinality: string;
  readonly evidenceStatus: "project-assumption" | "unverified-context" | "source-authoritative" | "non-causal" | "causal-inference" | "mapping-required";
  readonly allowedUse: string;
  readonly limitations: readonly string[];
  readonly joinEligible: boolean;
  readonly joinStrategy: string;
  readonly resolutionOrder?: readonly string[];
  readonly resolution?: WindchillSapRecordResolutionConfiguration;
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

import catalogJson from "./windchill-sap-relationship-catalog.json";

export const windchillSapRelationshipCatalog =
  catalogJson as WindchillSapRelationshipCatalog;
