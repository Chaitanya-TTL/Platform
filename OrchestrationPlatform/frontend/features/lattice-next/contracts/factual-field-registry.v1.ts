import registryJson from "./factual-field-registry.v1.json";
import type {
  FactValueTypeV1,
  GenericFactRoleV1,
} from "./factual-evidence-v1";

type FreshnessRequirement = "preserve" | "require-known" | "not-applicable";

export type FactualFieldDefinitionV1 = {
  fieldId: string;
  sourceApplication: string;
  canonicalEntityKinds: readonly string[];
  nativeRecordKinds: readonly string[];
  sourceFieldNames: readonly string[];
  sourceDisplayLabels: readonly string[];
  displayLabel: string;
  aliases: readonly string[];
  valueType: FactValueTypeV1 | null;
  unitPolicy: string;
  currencyPolicy: string;
  temporalFields: readonly string[];
  evidenceRequired: boolean;
  citationRequired: boolean;
  factRole?: GenericFactRoleV1;
  repeatable?: boolean;
  normalizationAllowed?: boolean;
  requiredContextDimensions?: readonly string[];
  freshnessRequirement?: FreshnessRequirement;
  conflictScope?: readonly string[];
};

export type FactualRecordLabelsV1 = {
  sourceApplication: string;
  canonicalEntityKind: string;
  labels: readonly string[];
};

type FactualFieldRegistryDocumentV1 = {
  version: string;
  fields: readonly FactualFieldDefinitionV1[];
  recordLabels: readonly FactualRecordLabelsV1[];
};

const isRecord = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === "object" && !Array.isArray(value);

const isString = (value: unknown): value is string =>
  typeof value === "string";

const isStringArray = (value: unknown): value is string[] =>
  Array.isArray(value) && value.every(isString);

const factValueTypes: readonly string[] = [
  "scalar",
  "text",
  "boolean",
  "date",
  "status",
  "identifier",
  "quantity",
  "money",
  "list",
  "structured",
];

const factRoles: readonly string[] = [
  "entity-identity",
  "entity-attribute",
  "metric",
  "transaction",
  "transaction-delta",
  "snapshot-balance",
  "derived-value",
];

const isFactValueType = (value: unknown): value is FactValueTypeV1 =>
  isString(value) && factValueTypes.includes(value);

const isFactRole = (value: unknown): value is GenericFactRoleV1 =>
  isString(value) && factRoles.includes(value);

const isFreshnessRequirement = (value: unknown): value is FreshnessRequirement =>
  value === "preserve" || value === "require-known" || value === "not-applicable";

function parseOptionalStringArray(
  value: Record<string, unknown>,
  key: string,
  fieldId: string,
): readonly string[] | undefined {
  const candidate = value[key];
  if (candidate === undefined) return undefined;
  if (!isStringArray(candidate)) {
    throw new Error(`The factual field registry has an invalid ${key} for ${fieldId}.`);
  }
  return candidate;
}

function parseField(value: unknown): FactualFieldDefinitionV1 {
  if (
    !isRecord(value) ||
    !isString(value.fieldId) ||
    !isString(value.sourceApplication) ||
    !isStringArray(value.canonicalEntityKinds) ||
    !isStringArray(value.nativeRecordKinds) ||
    !isStringArray(value.sourceFieldNames) ||
    !isStringArray(value.sourceDisplayLabels) ||
    !isString(value.displayLabel) ||
    !isStringArray(value.aliases) ||
    !(value.valueType === null || isFactValueType(value.valueType)) ||
    !isString(value.unitPolicy) ||
    !isString(value.currencyPolicy) ||
    !isStringArray(value.temporalFields) ||
    typeof value.evidenceRequired !== "boolean" ||
    typeof value.citationRequired !== "boolean"
  ) {
    throw new Error("The factual field registry contains a malformed field definition.");
  }

  if (value.factRole !== undefined && !isFactRole(value.factRole)) {
    throw new Error(`The factual field registry has an unsupported fact role for ${value.fieldId}.`);
  }
  if (value.repeatable !== undefined && typeof value.repeatable !== "boolean") {
    throw new Error(`The factual field registry has an invalid repeatable flag for ${value.fieldId}.`);
  }
  if (value.normalizationAllowed !== undefined &&
      typeof value.normalizationAllowed !== "boolean") {
    throw new Error(`The factual field registry has an invalid normalization flag for ${value.fieldId}.`);
  }
  if (value.freshnessRequirement !== undefined &&
      !isFreshnessRequirement(value.freshnessRequirement)) {
    throw new Error(`The factual field registry has an invalid freshness requirement for ${value.fieldId}.`);
  }
  const requiredContextDimensions = parseOptionalStringArray(
    value,
    "requiredContextDimensions",
    value.fieldId,
  );
  const conflictScope = parseOptionalStringArray(value, "conflictScope", value.fieldId);

  return {
    fieldId: value.fieldId,
    sourceApplication: value.sourceApplication,
    canonicalEntityKinds: value.canonicalEntityKinds,
    nativeRecordKinds: value.nativeRecordKinds,
    sourceFieldNames: value.sourceFieldNames,
    sourceDisplayLabels: value.sourceDisplayLabels,
    displayLabel: value.displayLabel,
    aliases: value.aliases,
    valueType: value.valueType,
    unitPolicy: value.unitPolicy,
    currencyPolicy: value.currencyPolicy,
    temporalFields: value.temporalFields,
    evidenceRequired: value.evidenceRequired,
    citationRequired: value.citationRequired,
    ...(value.factRole !== undefined
      ? { factRole: value.factRole }
      : {}),
    ...(value.repeatable !== undefined ? { repeatable: value.repeatable } : {}),
    ...(value.normalizationAllowed !== undefined
      ? { normalizationAllowed: value.normalizationAllowed }
      : {}),
    ...(requiredContextDimensions !== undefined
      ? { requiredContextDimensions }
      : {}),
    ...(value.freshnessRequirement !== undefined
      ? { freshnessRequirement: value.freshnessRequirement }
      : {}),
    ...(conflictScope !== undefined ? { conflictScope } : {}),
  };
}

function parseRecordLabels(value: unknown): FactualRecordLabelsV1 {
  if (
    !isRecord(value) ||
    !isString(value.sourceApplication) ||
    !isString(value.canonicalEntityKind) ||
    !isStringArray(value.labels)
  ) {
    throw new Error("The factual field registry contains malformed record labels.");
  }
  return {
    sourceApplication: value.sourceApplication,
    canonicalEntityKind: value.canonicalEntityKind,
    labels: value.labels,
  };
}

function parseRegistry(value: unknown): FactualFieldRegistryDocumentV1 {
  if (
    !isRecord(value) ||
    !isString(value.version) ||
    !Array.isArray(value.fields) ||
    !Array.isArray(value.recordLabels)
  ) {
    throw new Error("The factual field registry manifest is malformed.");
  }
  return {
    version: value.version,
    fields: value.fields.map(parseField),
    recordLabels: value.recordLabels.map(parseRecordLabels),
  };
}

const registry = parseRegistry(registryJson);

export const FACTUAL_FIELD_REGISTRY_VERSION = registry.version;
export const FACTUAL_FIELD_REGISTRY = registry;

const normalizeAlias = (alias: string): string => alias.trim().toLocaleLowerCase("en-US");

export function findFieldDefinitionsByAlias(
  alias: string,
): readonly FactualFieldDefinitionV1[] {
  const normalizedAlias = normalizeAlias(alias);
  if (!normalizedAlias) return [];
  return registry.fields.filter((field) =>
    [...field.aliases, ...field.sourceFieldNames, ...field.sourceDisplayLabels, field.displayLabel]
      .some((candidate) => normalizeAlias(candidate) === normalizedAlias),
  );
}

export function getFieldDefinitionsById(
  fieldId: string,
): readonly FactualFieldDefinitionV1[] {
  return registry.fields.filter((field) => field.fieldId === fieldId);
}
