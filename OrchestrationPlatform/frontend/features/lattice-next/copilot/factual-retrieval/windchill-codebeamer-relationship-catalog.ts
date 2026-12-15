import catalog from "./windchill-codebeamer-relationship-catalog.json";

export type WindchillCodebeamerRelationshipRule = {
  ruleId: "WC_CODEBEAMER_PART_REQUIREMENT";
  canonicalType: "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT";
  sourceApplication: "windchill";
  targetApplication: "codebeamer";
  direction: "windchill-to-codebeamer";
  sourceFieldIds: readonly string[];
  targetFieldIds: readonly string[];
  relationshipBasis: "approved-field-wiring";
};

export type WindchillCodebeamerRelationshipCatalog = {
  version: "windchill-codebeamer-v2";
  rules: readonly WindchillCodebeamerRelationshipRule[];
};

const isRecord = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === "object";

function isCatalog(value: unknown): value is WindchillCodebeamerRelationshipCatalog {
  if (!isRecord(value) || value.version !== "windchill-codebeamer-v2" ||
      !Array.isArray(value.rules) || value.rules.length !== 1) {
    return false;
  }
  return value.rules.every((rule) =>
    isRecord(rule) &&
    rule.ruleId === "WC_CODEBEAMER_PART_REQUIREMENT" &&
    rule.canonicalType === "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT" &&
    rule.sourceApplication === "windchill" &&
    rule.targetApplication === "codebeamer" &&
    rule.direction === "windchill-to-codebeamer" &&
    Array.isArray(rule.sourceFieldIds) &&
    rule.sourceFieldIds.length === 3 &&
    rule.sourceFieldIds.includes("windchill.part.identity") &&
    rule.sourceFieldIds.includes("windchill.part.native-id") &&
    rule.sourceFieldIds.includes("windchill.part.number") &&
    Array.isArray(rule.targetFieldIds) &&
    rule.targetFieldIds.includes("requirement.native-id") &&
    rule.targetFieldIds.includes("requirement.title") &&
    rule.targetFieldIds.includes("requirement.status") &&
    rule.targetFieldIds.includes("requirement.description") &&
    rule.targetFieldIds.length === 18 &&
    rule.targetFieldIds.includes("codebeamer.requirement.priority") &&
    rule.targetFieldIds.includes("codebeamer.requirement.requirement-id") &&
    rule.targetFieldIds.includes("codebeamer.requirement.version") &&
    rule.targetFieldIds.includes("codebeamer.requirement.project-id") &&
    rule.targetFieldIds.includes("codebeamer.requirement.project-name") &&
    rule.targetFieldIds.includes("codebeamer.requirement.tracker-id") &&
    rule.targetFieldIds.includes("codebeamer.requirement.tracker-name") &&
    rule.targetFieldIds.includes("codebeamer.requirement.catalog-revision") &&
    rule.targetFieldIds.includes("codebeamer.requirement.catalog-status") &&
    rule.targetFieldIds.includes("codebeamer.requirement.categories") &&
    rule.targetFieldIds.includes("codebeamer.requirement.child-names") &&
    rule.targetFieldIds.includes("codebeamer.requirement.severities") &&
    rule.targetFieldIds.includes("codebeamer.requirement.source-execution-id") &&
    rule.targetFieldIds.includes("codebeamer.requirement.stale") &&
    rule.relationshipBasis === "approved-field-wiring",
  );
}

const catalogDocument: unknown = catalog;
if (!isCatalog(catalogDocument)) {
  throw new Error("The Windchill-Codebeamer relationship catalog is malformed.");
}

export const windchillCodebeamerRelationshipCatalog: WindchillCodebeamerRelationshipCatalog =
  catalogDocument;
