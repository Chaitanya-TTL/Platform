import { FACTUAL_EVIDENCE_CONTRACT_VERSION } from "../../contracts/factual-evidence-v1";
import { FACTUAL_FIELD_REGISTRY } from "../../contracts/factual-field-registry.v1";
import type {
  FactValueTypeV1,
  GenericFactRoleV1,
} from "../../contracts/factual-evidence-v1";

export type WindchillPartFieldDefinitionV1 = {
  fieldId: string;
  displayLabel: string;
  sourceFieldNames: readonly string[];
  valueType: FactValueTypeV1;
  factRole: GenericFactRoleV1;
  repeatable: boolean;
  normalizationAllowed: boolean;
  citationRequired: boolean;
  freshnessRequirement: "preserve" | "require-known" | "not-applicable";
};

const fields: readonly WindchillPartFieldDefinitionV1[] =
  FACTUAL_FIELD_REGISTRY.fields
    .filter((field) => field.sourceApplication === "windchill")
    .map((field) => ({
      fieldId: field.fieldId,
      displayLabel: field.displayLabel,
      sourceFieldNames: field.sourceFieldNames,
      valueType: field.valueType ?? "structured",
      factRole: field.factRole ?? "entity-attribute",
      repeatable: field.repeatable ?? false,
      normalizationAllowed: field.normalizationAllowed ?? false,
      citationRequired: field.citationRequired,
      freshnessRequirement: field.freshnessRequirement ?? "preserve",
    }));

export const WINDCHILL_PART_FIELD_REGISTRY_V1 = {
  contractVersion: FACTUAL_EVIDENCE_CONTRACT_VERSION,
  registryId: "windchill-part-core",
  registryVersion: "1.0",
  sourceApplication: "windchill",
  adapterId: "windchill-part-facts",
  adapterVersion: "1.0",
  fields,
} as const;

export type WindchillPartFieldV1 =
  (typeof WINDCHILL_PART_FIELD_REGISTRY_V1.fields)[number];

export function resolveWindchillPartFields(
  sourceFieldName: string,
): readonly WindchillPartFieldV1[] {
  return WINDCHILL_PART_FIELD_REGISTRY_V1.fields.filter((field) =>
    field.sourceFieldNames.some((name) => name === sourceFieldName),
  );
}
