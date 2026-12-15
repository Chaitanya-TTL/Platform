# WC→SAP Envelope Phase 2 Implementation Report

Date: 2026-12-10

## 1. Change Notice Traversal

Implemented deterministic Windchill change traversal for:

- `What change notices are connected to Windchill Part OR:wt.part.WTPart:1717121?`
- `What change activities are associated with this part?`
- `Which engineering changes affected this part?`
- `What change notice introduced this revision?`

Live result:

- Change Notice: `00042`
- Native ID: `OR:wt.change2.WTChangeOrder2:1715108`
- Status: `Implementation`
- Connected Change Task: `OR:wt.change2.WTChangeActivity2:1715126`

The implementation exposes existing change facts and existing `affected-by` / `implements` context. It does not synthesize, discover, score, or re-resolve relationships.

## 2. Material Movement Traversal

Implemented deterministic SAP movement retrieval for:

- `4900000311`
- `4900000314`
- `5000000200`

Available live fields include material document, movement type, posting date, quantity delta, inventory value delta, unit, and currency.

## 3. Accounting Traversal

Implemented deterministic SAP accounting document and line retrieval for:

- Documents: `1000000050`, `1000000052`, `5000000017`
- Accounting lines: 6

Available fields include document type, fiscal year, ledger, posting date, related movement, G/L account, profit center, business area, currency, quantity, signed amount, debit/credit indicator, unit, and production-order reference.

## 4. History and Reconciliation Traversal

Implemented deterministic SAP history retrieval for:

- Movement count
- Accounting-line count
- Net quantity delta
- Net inventory-value delta
- Quantity reconstruction
- Value reconstruction
- Quantity reconciliation
- Value reconciliation
- Historical reconstruction method

No model synthesis is used for these results.

## 5. SAP Entity Inventory

Implemented bounded, fixed inventory responses for:

- `What other SAP entities are connected to SAP Material MAT7893?`
- `Show all entity types connected to SAP Material MAT7893.`
- `What records reference SAP Material MAT7893?`
- `What SAP entity types exist for MAT7893?`

Live result:

- Material: 1
- Stock Metrics: 9
- History Metrics: 9
- Material Movements: 3
- Accounting Documents: 3
- Accounting Lines: 6
- SAP Product Detail Entities: 9
- SAP Field Entities: 70

This is a fixed bounded inventory, not graph crawling or model-generated enumeration.

## 6. Remaining Missing Traversal Paths

- Windchill generic document entities are not present in the snapshot as canonical document entities.
- Plant and storage-location entities are not separate entities; plant remains a stock-dimension field.
- Direct MAT7893 graph edges to stock, history, movement, and accounting entities are not present.
- Those facts remain associated through accepted SAP facts and native-ID/snapshot traversal.
- No synthetic documents or relationships were created.

## 7. Live Validation

Verified live on the local frontend/API:

- SAP entity inventory: Answer
- SAP Material MAT7893 resolution: Answer
- Blocked stock: Answer
- Unrestricted stock: Answer
- Plant/unit: Answer
- Broad engineering/supply-chain summary: Answer

Protected WC→SAP values remained unchanged:

- MAT7893
- Blocked stock `0`
- Unrestricted stock `10`
- Plant `1001`
- Unit `EA`

## 8. Prohibited Architecture

This phase did not add:

- WC→Codebeamer relationship resolution
- WC→Configit relationship resolution
- generic graph exploration
- graph frameworks
- relationship trust or confidence systems
- relationship re-resolution or re-validation
- traversal ranking
- new relationship architectures
