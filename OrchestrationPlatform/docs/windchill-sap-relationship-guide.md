# Windchill-SAP Relationship Retrieval Guide

This guide documents the five Windchill-SAP relationship rules used by the pilot. The executable authority is the versioned relationship catalog. Runtime requests receive only selected catalog entries; the full human-readable guide is not loaded into prompts.

Source: **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.

The supplied PDF establishes the project relationship between Windchill Parts and SAP Materials. They represent the same enterprise product identity even when their system-native identifier values differ. Resolve corresponding records using exact identity fields and shared `preferredProductId` values first, then allow a high-confidence fuzzy match over available product identity fields. Preserve the match method and score as relationship evidence; if multiple fuzzy candidates remain similarly plausible, report ambiguity rather than silently selecting one. Do not treat the absence of a separate mapping table as proof that no relationship exists.

## Stable catalog rules

### WC_SAP_PART_MATERIAL — `RELATED_PRODUCT_RECORD`

**Evidence status:** `project-assumption`.

The project-approved identity rule connects a Windchill Part and its related SAP Material as views of the same product. Resolve exact identity keys and accepted relationship evidence first, including exact shared `preferredProductId` values. Calibrated high-confidence fuzzy matching over available product identity fields may be used only as a fallback. Native identifier formats may differ. A low-confidence match or multiple similarly plausible candidates remains unresolved/ambiguous; endpoint/application co-presence is not relationship evidence. Preserve every SAP Material supported by accepted evidence when the relationship is one-to-many. No numeric fuzzy threshold is selected by this catalog.

### WC_SAP_PREFERRED_PRODUCT_CONTEXT

**Evidence status:** `project-assumption`.

Use a shared `preferredProductId` to connect Windchill and SAP product records. Preserve all records with the shared value; do not assume uniqueness where the data shows multiple matches.

### WC_SAP_PART_TO_STOCK

**Evidence status:** `source-authoritative`.

Use the Part/Material identity relationship and `preferredProductId` where available to resolve the SAP Material records, then retrieve their SAP stock records. SAP supplies stock quantities, plants, units, currency, freshness, and technical record metadata. Keep SAP stock values grounded in SAP evidence.

### WC_CHANGE_TO_SAP_MOVEMENT

**Evidence status:** `causal-inference`.

Follow a Change Notice's `affectedParts` to Windchill Parts, resolve the related SAP Materials through the Part/Material identity and `preferredProductId` relationship, and inspect SAP material movements. You may infer that a movement is related to or caused by the change when the connected part/material path and movement evidence support that conclusion. Identify the conclusion as an inference and cite the supporting evidence; do not describe an inferred conclusion as an explicit SAP assertion.

### WC_SAP_MATERIAL_TYPE_TAXONOMY

**Evidence status:** `mapping-required`.

This mapping-required rule compares Windchill product view/material composition context with SAP material type only through a governed taxonomy mapping. Raw or similar values must not be treated as equal; resolution is unavailable without an approved mapping.

This guide documents policy only and does not supply record-level mappings. It is based on **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.
