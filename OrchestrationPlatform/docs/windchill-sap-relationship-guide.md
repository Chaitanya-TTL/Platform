# Windchill-SAP Relationship Retrieval Guide

This guide documents the five Windchill-SAP relationship rules used by the pilot. The executable authority is the versioned relationship catalog. Runtime requests receive only selected catalog entries; the full human-readable guide is not loaded into prompts.

Source: **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.

The supplied PDF establishes the project relationship between Windchill Parts and SAP Materials. They represent the same enterprise product identity even when their system-native identifier values differ. Resolve exact identity fields, accepted relationship evidence, and shared `preferredProductId` values first. If these do not resolve the link, fuzzy matching over available product identity fields is allowed. Retain every fuzzy candidate and its compared values, score, and provenance; do not use a score threshold, rank candidates, or cap the result set. Do not treat the absence of a separate mapping table as proof that no relationship exists.

## Stable catalog rules

### WC_SAP_PART_MATERIAL — `RELATED_PRODUCT_RECORD`

**Evidence status:** `project-assumption`.

The project-approved identity rule connects a Windchill Part and its related SAP Material as views of the same product. Resolve exact identity keys and accepted relationship evidence first, including exact shared `preferredProductId` values. If those do not resolve the link, fuzzy matching over available product identity fields is an eligible fallback. Retain every fuzzy candidate, including low-scoring and competing candidates, with its score and evidence; scores do not filter, rank, or cap results. Native identifier formats may differ. Endpoint/application co-presence alone is not relationship evidence. Preserve every supported SAP Material in one-to-many results.

### WC_SAP_PREFERRED_PRODUCT_CONTEXT

**Evidence status:** `project-assumption`.

Use a shared `preferredProductId` to connect Windchill and SAP product records. Preserve all records with the shared value; do not assume uniqueness where the data shows multiple matches.

### WC_SAP_PART_TO_STOCK

**Evidence status:** `source-authoritative`.

Use the Part/Material identity relationship and `preferredProductId` where available to resolve the SAP Material records, then retrieve their SAP stock records. In the current source representation, stock values reside on separate source-authoritative `stock-metric` entities. Associate a stock metric with a resolved Material only when its source-native-ID prefix before `:` exactly matches that Material's source-authoritative material number (for example, `MAT7893` in `MAT7893:Blocked stock`). Carry the Material-to-metric linkage evidence and both records' citations into the Part-to-stock result; do not treat entity co-presence as a link. SAP supplies stock quantities, plants, units, currency, freshness, and technical record metadata. Keep SAP stock values grounded in SAP evidence.

### WC_CHANGE_TO_SAP_MOVEMENT

**Evidence status:** `causal-inference`.

Match a Change Notice's `number` directly to SAP `materialDocument` when the values match, and retrieve the requested movement facts. Also follow `affectedParts` to Windchill Parts, resolve related SAP Materials through the Part/Material identity and `preferredProductId` relationship, and inspect their movements. You may infer that a movement is related to or caused by the change when the connected path and movement evidence support that conclusion. Identify an inferred conclusion as an inference and cite its supporting evidence; do not describe it as an explicit SAP assertion.

### WC_SAP_MATERIAL_TYPE_TAXONOMY

**Evidence status:** `mapping-required`.

This mapping-required rule compares Windchill product view/material composition context with SAP material type only through a governed taxonomy mapping. Raw or similar values must not be treated as equal; resolution is unavailable without an approved mapping.

This guide documents policy only and does not supply record-level mappings. It is based on **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.
