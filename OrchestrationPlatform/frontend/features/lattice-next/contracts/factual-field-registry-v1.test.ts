import { describe, expect, it } from "vitest";
import {
  FACTUAL_FIELD_REGISTRY,
  FACTUAL_FIELD_REGISTRY_VERSION,
  findFieldDefinitionsByAlias,
  getFieldDefinitionsById,
} from "./factual-field-registry.v1";

const suppliedSourceNames = [
  "materialNumber",
  "preferredProductId",
  "sourceRole",
  "Base unit of measure",
  "Material type",
  "Blocked stock",
  "Inventory value",
  "Physical stock",
  "Quality-inspection stock",
  "Restricted-use stock",
  "Returns stock",
  "Stock in transfer",
  "Unrestricted stock",
  "Valuated quantity",
  "plant",
  "value",
  "unit",
  "currency",
  "dataSource",
  "fallbackActive",
  "snapshotCapturedAt",
  "recordKind",
  "materialDocument",
  "movementType",
  "postingDate",
  "quantityDelta",
  "inventoryValueDelta",
  "Manufacturing Change 1",
  "Manufacturing Change 2",
  "Manufacturing Change 3",
  "accountingDocument",
  "Document type",
  "Fiscal year",
  "Ledger",
  "Posting date",
  "Related material movement",
  "line",
  "Business area",
  "Currency",
  "Debit/credit indicator",
  "G/L account",
  "Profit center",
  "Quantity",
  "Signed amount",
  "Unit",
  "Production-order reference",
  "Accounting-line count",
  "Historical reconstruction method",
  "Movement count",
  "Net inventory-value delta",
  "Net quantity delta",
  "Quantity reconciliation",
  "Quantity reconstruction",
  "Value reconciliation",
  "Value reconstruction",
  "Quantity Change",
  "Type",
  "Arithmetic rules",
  "Brand code",
  "Product model code",
  "Product model description",
  "Work-item ID",
  "Work-item name",
  "Work-item status",
  "attributeKey",
  "code",
  "enabled",
  "expression",
  "locked",
  "workItemId",
  "Enabled",
  "End event",
  "Expression",
  "Locked",
  "Start event",
  "familyType",
  "parentFamily",
  "declarationCode",
  "languageCode",
  "translatedText",
  "translationKind",
  "title",
  "status",
  "description",
  "priority",
  "requirementId",
  "externalKey",
  "itemId",
  "version",
  "projectId",
  "projectName",
  "trackerId",
  "trackerName",
  "catalogRevision",
  "catalogStatus",
  "categories",
  "childNames",
  "severities",
  "sourceExecutionId",
  "stale",
  "Lifecycle",
  "Priority",
  "Status",
  "Origin",
  "Catalog revision",
  "Catalog status",
  "Last sync",
  "Project ID",
  "Tracker ID",
  "Tracker name",
  "Overview",
  "Description",
  "Item ID",
  "Source",
  "State",
  "Version",
  "View",
  "Chemical",
  "Dimension",
  "Weight",
  "attribute",
  "rawValue",
  "category",
  "number",
  "revision",
  "affectedParts",
  "createdOn",
  "latest",
];

const suppliedDisplayLabels = [
  "Manufacturing Change 1",
  "Manufacturing Change 2",
  "Manufacturing Change 3",
];

describe("shared factual field registry v1", () => {
  it("contains the observed source names and labels without changing their spelling", () => {
    const observedSpellings = new Set([
      ...FACTUAL_FIELD_REGISTRY.fields.flatMap((field) => [
        ...field.sourceFieldNames,
        ...field.sourceDisplayLabels,
      ]),
      ...FACTUAL_FIELD_REGISTRY.recordLabels.flatMap((record) => record.labels),
    ]);

    expect(FACTUAL_FIELD_REGISTRY_VERSION).toBe("1.0");
    for (const name of suppliedSourceNames) {
      expect(observedSpellings, name).toContain(name);
    }
    for (const label of suppliedDisplayLabels) {
      expect(observedSpellings, label).toContain(label);
    }
  });

  it("preserves established field IDs and provides first-class SAP stock fields", () => {
    const existingFieldIds = new Set(
      FACTUAL_FIELD_REGISTRY.fields.map((field) => field.fieldId),
    );

    const establishedFieldIds = [
      "requirement.native-id",
      "requirement.title",
      "requirement.status",
      "requirement.description",
      "configit.work-item.identity",
      "configit.work-item.native-id",
      "configit.work-item.name",
      "configit.work-item.status",
      "configit.product-model.identity",
      "configit.product-model.code",
      "configit.product-model.description",
      "configit.product-context.identity",
      "configit.product-context.code",
      "configit.family.identity",
      "configit.family.code",
      "configit.family.description",
      "configit.family.type",
      "configit.family.parent-id",
      "configit.feature.identity",
      "configit.feature.code",
      "configit.feature.description",
      "configit.feature.owner-family-id",
      "configit.rule.identity",
      "configit.rule.code",
      "configit.rule.description",
      "configit.rule.expression",
      "configit.rule.enabled",
      "configit.rule.locked",
      "configit.rule.effectivity.start-event-code",
      "configit.rule.effectivity.end-event-code",
      "configit.localization.language.identity",
      "configit.localization.language.code",
      "configit.localization.language.name",
      "configit.localization.language.description",
      "configit.localization.translation.identity",
      "configit.localization.declaration-code",
      "configit.localization.translation.language-code",
      "configit.localization.text",
      "windchill.part.identity",
      "windchill.part.native-id",
      "windchill.part.number",
      "windchill.part.revision",
      "windchill.part.version",
      "windchill.part.latest",
      "windchill.part.lifecycle-state",
      "windchill.part.product-view",
      "windchill.part.dimension",
      "windchill.part.weight",
      "windchill.part.chemical-composition",
      "windchill.part.material-composition",
    ];
    for (const fieldId of establishedFieldIds) {
      expect(existingFieldIds, fieldId).toContain(fieldId);
    }

    expect(getFieldDefinitionsById("sap.stock.unrestricted")).toHaveLength(1);
    expect(getFieldDefinitionsById("sap.stock.unrestricted")[0]).toMatchObject({
      sourceApplication: "sap",
      canonicalEntityKinds: ["stock-metric"],
      sourceFieldNames: ["Unrestricted stock"],
      valueType: null,
      unitPolicy: "preserve-source",
      currencyPolicy: "preserve-source",
      evidenceRequired: true,
      citationRequired: true,
    });
  });

  it("keeps supplied names attached to their source application", () => {
    const namesByApplication = new Map<string, Set<string>>();
    for (const field of FACTUAL_FIELD_REGISTRY.fields) {
      const names = namesByApplication.get(field.sourceApplication) ?? new Set<string>();
      field.sourceFieldNames.forEach((name) => names.add(name));
      namesByApplication.set(field.sourceApplication, names);
    }

    const appSourceNames = (application: string) =>
      namesByApplication.get(application) ?? new Set<string>();
    for (const name of [
      "Arithmetic rules", "Brand code", "Product model code", "Product model description",
      "Work-item ID", "Work-item name", "Work-item status", "attributeKey", "value",
      "preferredProductId", "sourceRole", "code", "enabled", "expression", "locked",
      "workItemId", "familyType", "parentFamily", "declarationCode", "languageCode",
      "translatedText", "translationKind",
    ]) {
      expect(appSourceNames("configit"), name).toContain(name);
    }
    for (const name of [
      "title", "status", "description", "priority", "requirementId", "externalKey",
      "itemId", "version", "projectId", "projectName", "trackerId", "trackerName",
      "catalogRevision", "catalogStatus", "categories", "childNames", "severities",
      "sourceExecutionId", "stale",
    ]) {
      expect(appSourceNames("codebeamer"), name).toContain(name);
    }
    for (const name of [
      "Source", "State", "Version", "View", "preferredProductId", "sourceRole",
      "Chemical", "Dimension", "Weight", "attribute", "rawValue", "value",
      "recordKind", "description", "number", "revision", "status", "version",
      "category", "requirementId", "affectedParts", "createdOn", "latest",
    ]) {
      expect(appSourceNames("windchill"), name).toContain(name);
    }
    for (const name of [
      "materialNumber", "preferredProductId", "sourceRole", "Base unit of measure",
      "Material type", "Blocked stock", "Inventory value", "Physical stock",
      "Quality-inspection stock", "Restricted-use stock", "Returns stock",
      "Stock in transfer", "Unrestricted stock", "Valuated quantity", "plant",
      "value", "unit", "currency", "dataSource", "fallbackActive", "snapshotCapturedAt",
      "recordKind", "materialDocument", "movementType", "postingDate", "quantityDelta",
      "inventoryValueDelta", "accountingDocument", "Document type", "Fiscal year",
      "Ledger", "Posting date", "Related material movement", "line", "Business area",
      "Currency", "Debit/credit indicator", "G/L account", "Profit center", "Quantity",
      "Signed amount", "Unit", "Production-order reference", "Accounting-line count",
      "Historical reconstruction method", "Movement count", "Net inventory-value delta",
      "Net quantity delta", "Quantity reconciliation", "Quantity reconstruction",
      "Value reconciliation", "Value reconstruction",
    ]) {
      expect(appSourceNames("sap"), name).toContain(name);
    }
  });

  it("keeps material-movement record labels separate from movement attributes", () => {
    const movementFieldNames = FACTUAL_FIELD_REGISTRY.fields
      .filter((field) => field.canonicalEntityKinds.includes("material-movement"))
      .flatMap((field) => field.sourceFieldNames);

    expect(FACTUAL_FIELD_REGISTRY.recordLabels).toContainEqual({
      sourceApplication: "sap",
      canonicalEntityKind: "material-movement",
      labels: suppliedDisplayLabels,
    });
    expect(movementFieldNames).not.toContain("Manufacturing Change 1");
    expect(movementFieldNames).toContain("movementType");
    expect(movementFieldNames).toContain("postingDate");
    expect(movementFieldNames).toContain("quantityDelta");
  });

  it("returns all exact alias matches and no match for an unknown alias", () => {
    expect(findFieldDefinitionsByAlias("unrestricted SAP stock").map(({ fieldId }) => fieldId))
      .toEqual(["sap.stock.unrestricted"]);
    expect(findFieldDefinitionsByAlias("status").length).toBeGreaterThan(1);
    expect(findFieldDefinitionsByAlias("unknown unsupported field")).toEqual([]);
  });
});
