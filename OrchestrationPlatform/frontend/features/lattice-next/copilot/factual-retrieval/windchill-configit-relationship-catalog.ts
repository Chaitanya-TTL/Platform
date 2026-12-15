import catalog from "./windchill-configit-relationship-catalog.json";
import { FACTUAL_FIELD_REGISTRY } from "../../contracts/factual-field-registry.v1";

export type WindchillConfigitRelationshipRule = {
  ruleId: "WC_CONFIGIT_PART_FACT_SCOPE";
  sourceApplication: "windchill";
  targetApplication: "configit";
  direction: "windchill-to-configit";
  sourceFieldIds: readonly string[];
  targetFieldIds: readonly string[];
  relationshipBasis: "approved-field-wiring";
};

export type WindchillConfigitRelationshipCatalog = {
  version: "windchill-configit-v1";
  rules: readonly WindchillConfigitRelationshipRule[];
};

const isRecord = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === "object" && !Array.isArray(value);

const sourceFieldIds = [
  "windchill.part.identity",
  "windchill.part.native-id",
  "windchill.part.number",
];

const registeredConfigitFieldIds = new Set(
  FACTUAL_FIELD_REGISTRY.fields
    .filter((field) => field.sourceApplication === "configit")
    .map((field) => field.fieldId),
);

function isCatalog(value: unknown): value is WindchillConfigitRelationshipCatalog {
  if (!isRecord(value) || value.version !== "windchill-configit-v1" ||
      !Array.isArray(value.rules) || value.rules.length !== 1) {
    return false;
  }
  return value.rules.every((rule) =>
    isRecord(rule) &&
    rule.ruleId === "WC_CONFIGIT_PART_FACT_SCOPE" &&
    rule.sourceApplication === "windchill" &&
    rule.targetApplication === "configit" &&
    rule.direction === "windchill-to-configit" &&
    rule.relationshipBasis === "approved-field-wiring" &&
    Array.isArray(rule.sourceFieldIds) &&
    rule.sourceFieldIds.length === sourceFieldIds.length &&
    sourceFieldIds.every((fieldId) => rule.sourceFieldIds.includes(fieldId)) &&
    Array.isArray(rule.targetFieldIds) &&
    rule.targetFieldIds.length === 44 &&
    new Set(rule.targetFieldIds).size === 44 &&
    rule.targetFieldIds.every((fieldId) =>
      typeof fieldId === "string" && registeredConfigitFieldIds.has(fieldId)) &&
    rule.targetFieldIds.length === registeredConfigitFieldIds.size,
  );
}

const catalogDocument: unknown = catalog;
if (!isCatalog(catalogDocument)) {
  throw new Error("The Windchill-Configit relationship catalog is malformed.");
}

export const windchillConfigitRelationshipCatalog: WindchillConfigitRelationshipCatalog =
  catalogDocument;
