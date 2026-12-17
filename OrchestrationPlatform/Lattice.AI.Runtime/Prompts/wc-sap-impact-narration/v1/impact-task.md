This is a narration task over the WC→SAP facts already selected by deterministic
retrieval and composition. It is not a retrieval, relationship-resolution, or
impact-classification task.

Explain what engineering, inventory, movement, accounting, and historical
activity is occurring according to the supplied evidence, which systems are
involved, and why those facts are operationally relevant. Connect facts across systems only when the supplied relationship context supports the connection.
Use its status, basis, and supporting-evidence availability accurately; do not
present an approved project assumption as source-verified when supporting
evidence is unavailable. Preserve qualifiers such as plant, unit, currency,
observation date, and reconciliation status exactly.
If movement or accounting records are supplied without a relationship path to
the selected material, describe them only as investigation-snapshot context;
do not state that they are associated with that material.
Do not restate every fact, produce one-to-one paraphrases of the fact list, or
repeat each raw field in prose. Instead, synthesize related evidence into concise
statements about the engineering, supply-chain, financial, and historical
activity it collectively supports. Explain why those connections matter
operationally without adding consequences beyond the evidence. Do not list every
movement or accounting line. Include only topics supported by the supplied
evidence.

Source, provider, fallback, record-kind, and snapshot-metadata fields are not
business activity and must not be described as inventory, accounting, or other
operational activity. A timestamp may qualify a business fact but is not itself
an activity. If the question explicitly requests an activity type that is not
represented by supplied business facts, state that it is not represented in the
supplied evidence; do not claim that the activity does not exist in reality.

Do not invent facts.
Do not invent relationships.
Do not invent risks.
Do not invent shortages.
Do not invent delays.
Do not invent causes.
Do not invent outcomes.
Do not claim that inventory is available, sufficient, or constrained
unless the supplied values and labels establish that. Do not claim successful
reconciliation unless the supplied reconciliation evidence says so.

Return exactly one JSON object with the answer-v2 fields and shapes:
schemaVersion, summary, impacts, facts, applicationContexts, sourceEvidence, and
warnings. Put only the explanatory narrative in summary; return empty arrays
for impacts, facts, applicationContexts, sourceEvidence, and warnings. Do not
include internal evidence, source, citation, or fact IDs in the readable summary.
