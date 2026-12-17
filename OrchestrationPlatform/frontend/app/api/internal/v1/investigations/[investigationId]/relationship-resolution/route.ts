import { NextResponse } from "next/server";
import {
  ImpactEvidenceAuthorizationError,
  authorizeImpactEvidenceRequest,
  loadImpactEvidenceAuthorizationConfiguration,
} from "@/features/lattice-next/plm-brain/universal/impact-evidence-authorization";
import {
  createFactualEvidenceService,
  FactualEvidenceServiceError,
  type RelationshipTraversalPlanV1,
} from "@/features/lattice-next/copilot/factual-retrieval/factual-evidence-service";
import { serverKernel } from "@/features/lattice-next/kernel/server/server-kernel-runtime";
import { windchillSapRelationshipCatalog } from "@/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog";

export const dynamic = "force-dynamic";
export const runtime = "nodejs";
type Context = { params: Promise<{ investigationId: string }> };

const service = createFactualEvidenceService((id) => serverKernel.load(id));

function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

function isStringArray(value: unknown): value is string[] {
  return Array.isArray(value) && value.every((item) => typeof item === "string");
}

function isRelationshipTraversal(value: unknown): value is RelationshipTraversalPlanV1 {
  if (!isRecord(value)) return false;
  const rule = windchillSapRelationshipCatalog.rules.find(
    (candidate) => candidate.ruleId === value.ruleId,
  );
  return value.ruleId === "WC_SAP_PART_MATERIAL" &&
    rule?.joinEligible === true &&
    value.sourceApplication === "windchill" &&
    rule.sourceKinds.some((kind) => kind.toLowerCase() === String(value.sourceEntityType).toLowerCase()) &&
    typeof value.sourceEntityId === "string" &&
    value.sourceEntityId.length > 0 &&
    value.targetApplication === "sap" &&
    rule.targetKinds.some((kind) => kind.toLowerCase() === String(value.targetEntityType).toLowerCase()) &&
    isStringArray(value.requestedFieldIds) &&
    value.requestedFieldIds.every((fieldId) =>
      fieldId.length > 0 && rule.factualFieldIds.includes(fieldId)) &&
    value.resolvedTargetEntityIds === undefined;
}

function isRequest(value: unknown): value is {
  plan: RelationshipTraversalPlanV1;
  sourceVersion?: string | null;
  ontologyVersion?: string | null;
} {
  if (!isRecord(value) || !isRelationshipTraversal(value.plan)) return false;
  const isUnbound = value.sourceVersion == null && value.ontologyVersion == null;
  const isBound = typeof value.sourceVersion === "string" &&
    typeof value.ontologyVersion === "string";
  return isUnbound || isBound;
}

export async function POST(request: Request, context: Context) {
  try {
    const { investigationId } = await context.params;
    const authorization = await authorizeImpactEvidenceRequest(
      request,
      investigationId,
      "investigation:read-impact-evidence",
      { configuration: loadImpactEvidenceAuthorizationConfiguration() },
    );
    const body: unknown = await request.json();
    if (!isRequest(body)) {
      return NextResponse.json({
        code: "INVALID_RELATIONSHIP_RESOLUTION_REQUEST",
        message: "A valid Windchill-to-SAP relationship resolution plan is required.",
      }, { status: 400 });
    }

    const binding = typeof body.sourceVersion === "string" &&
        typeof body.ontologyVersion === "string"
      ? { sourceVersion: body.sourceVersion, ontologyVersion: body.ontologyVersion }
      : undefined;
    return NextResponse.json(await service.resolveRelationship(
      investigationId,
      body.plan,
      binding,
      authorization,
    ));
  } catch (error) {
    if (error instanceof ImpactEvidenceAuthorizationError) {
      return NextResponse.json({ message: "The service request is not authorized." }, { status: error.status });
    }
    if (error instanceof FactualEvidenceServiceError) {
      return NextResponse.json({ message: error.message }, { status: error.status });
    }
    if (error instanceof SyntaxError) {
      return NextResponse.json({ message: "The request body is invalid." }, { status: 400 });
    }
    console.error("The protected relationship-resolution service failed.", error);
    return NextResponse.json({ message: "The relationship-resolution service is unavailable." }, { status: 503 });
  }
}
