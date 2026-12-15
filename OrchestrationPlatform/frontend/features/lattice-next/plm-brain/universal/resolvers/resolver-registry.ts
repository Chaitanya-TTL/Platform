import type {
  EvidenceMechanism,
  EvidenceResolver,
  UniversalRuleId,
} from "../contracts/universal-relationship";
import { exact, list, scalar } from "./verified-property";
const match = (
  mechanism: EvidenceMechanism,
  sourceApplication: "windchill" | "sap" | "configit" | "codebeamer",
  sourcePath: string,
  targetApplication: "windchill" | "sap" | "configit" | "codebeamer",
  targetPath: string,
  source: Parameters<EvidenceResolver>[0],
  target: Parameters<EvidenceResolver>[1],
  status: "confirmed" | "source-explicit" = "source-explicit",
) => {
  const sourceValue = scalar(source, sourceApplication, sourcePath),
    targetValue = scalar(target, targetApplication, targetPath);
  return exact(sourceValue, targetValue)
    ? {
        status,
        mechanism,
        sourcePath: `properties.${sourcePath}`,
        targetPath: `properties.${targetPath}`,
        sourceValue,
        targetValue,
        reason:
          "exact match of an allowlisted, source-authoritative application identity",
      }
    : undefined;
};
const member = (
  mechanism: EvidenceMechanism,
  sourceApplication: "windchill" | "sap" | "configit" | "codebeamer",
  sourcePath: string,
  targetApplication: "windchill" | "sap" | "configit" | "codebeamer",
  targetPath: string,
  source: Parameters<EvidenceResolver>[0],
  target: Parameters<EvidenceResolver>[1],
) => {
  const sourceValue = scalar(source, sourceApplication, sourcePath),
    targetValues = list(target, targetApplication, targetPath);
  return sourceValue && targetValues.includes(sourceValue)
    ? {
        status: "source-explicit" as const,
        mechanism,
        sourcePath: `properties.${sourcePath}`,
        targetPath: `properties.${targetPath}`,
        sourceValue,
        targetValue: sourceValue,
        reason:
          "source-authoritative target reference explicitly identifies this endpoint",
      }
    : undefined;
};
export const universalEvidenceResolvers: Record<
  UniversalRuleId,
  EvidenceResolver
> = {
  WC_PART_TO_SAP_MATERIAL: (s, t) =>
    match(
      "windchill-esi-material-publication",
      "windchill",
      "esiMaterialNumber",
      "sap",
      "materialNumber",
      s,
      t,
    ) ||
    match(
      "governed-enterprise-identity",
      "windchill",
      "partNumber",
      "sap",
      "materialNumber",
      s,
      t,
      "confirmed",
    ) ||
    match(
      "governed-enterprise-identity",
      "windchill",
      "preferredProductId",
      "sap",
      "preferredProductId",
      s,
      t,
      "confirmed",
    ) ||
    match(
      "governed-enterprise-identity",
      "windchill",
      "enterpriseIdentity",
      "sap",
      "enterpriseIdentity",
      s,
      t,
      "confirmed",
    ) || {
      status: "not-resolvable",
      reason:
        "no exact ESI material number, shared preferred product identity, or shared controlled part/material identifier",
    },
  WC_PART_TO_CONFIGIT_MODEL: (s, t) =>
    member(
      "configit-plm-component-reference",
      "windchill",
      "partNumber",
      "configit",
      "plmComponentReferences",
      s,
      t,
    ) ||
    match(
      "governed-product-context",
      "windchill",
      "productContextId",
      "configit",
      "productContextId",
      s,
      t,
      "confirmed",
    ) || {
      status: "not-resolvable",
      reason: "no explicit component reference or governed product context",
    },
  WC_PART_TO_CB_REQUIREMENT: (s, t) =>
    member(
      "codebeamer-oslc-trace-link",
      "windchill",
      "windchillResourceUri",
      "codebeamer",
      "oslcTraceLinkTargetUris",
      s,
      t,
    ) ||
    member(
      "codebeamer-reference-field",
      "windchill",
      "windchillResourceUri",
      "codebeamer",
      "externalReferences",
      s,
      t,
    ) || {
      status: "not-resolvable",
      reason: "no exact OSLC or source reference target",
    },
  SAP_MATERIAL_TO_CONFIGIT_MODEL: (s, t) =>
    member(
      "configit-sap-material-reference",
      "sap",
      "materialNumber",
      "configit",
      "sapMaterialReferences",
      s,
      t,
    ) ||
    member(
      "configit-model-membership",
      "sap",
      "materialNumber",
      "configit",
      "materialMembership",
      s,
      t,
    ) || {
      status: "not-resolvable",
      reason: "no explicit imported SAP material or model membership",
    },
  CB_REQUIREMENT_SET_TO_CONFIGIT_MODEL: (s, t) =>
    match(
      "codebeamer-configit-model-reference",
      "codebeamer",
      "configitModelCode",
      "configit",
      "productModelCode",
      s,
      t,
    ) ||
    match(
      "governed-product-context",
      "codebeamer",
      "productContextId",
      "configit",
      "productContextId",
      s,
      t,
      "confirmed",
    ) || {
      status: "not-resolvable",
      reason: "no explicit model reference or governed product context",
    },
};
