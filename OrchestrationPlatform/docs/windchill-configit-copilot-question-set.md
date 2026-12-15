# Windchill → Configit Copilot question set

## Run conditions

Use the accepted `steering` investigation snapshot and a Windchill Part
present in that snapshot. The current replay uses Part number `0000003874`.
The 3×44 catalog represents approved field wiring, not a verified
Part-to-Configit entity assignment. Preserve all supported candidate values,
conflicts, and citations; do not infer an individual assignment.

Questions E1–E5 explicitly name Windchill and Configit. E6–E10 omit the
application names and test whether the Part subject and registered field
language select the same pipeline.

## Easy (10)

| ID | Question | Expected-answer rubric |
|---|---|---|
| E1 | For Windchill Part `0000003874`, what Configit rule expression is recorded? | Report every supplied rule-expression value with its candidate identity and citations; preserve conflicts and state the values do not prove an individual assignment. |
| E2 | For Windchill Part `0000003874`, what is the Configit rule description? | Report each supplied description with candidate identity and citations; mark missing values without dropping other candidates. |
| E3 | For Windchill Part `0000003874`, is the Configit rule enabled? | Return exact source values per candidate, preserve conflicts, and cite each value. |
| E4 | For Windchill Part `0000003874`, what is the Configit feature description? | Report each supplied description with candidate identity and citations; do not infer an assignment to the Part. |
| E5 | For Windchill Part `0000003874`, what is the Configit family code? | Report every supplied family code with candidate identity and citations; retain missing candidates/values. |
| E6 | For Part `0000003874`, what rule expression is recorded? | Attribute-led routing should retrieve the same requested Configit field as E1, without requiring application names; preserve all values and the assignment caveat. |
| E7 | For Part `0000003874`, is the rule enabled? | Attribute-led routing should return the exact enabled values and citations without cross-candidate merging. |
| E8 | For Part `0000003874`, what is the feature description? | Attribute-led routing should return each supported description with candidate identity and citations. |
| E9 | For Part `0000003874`, what is the family code? | Attribute-led routing should return supported family-code values with candidate identity and citations. |
| E10 | For Part `0000003874`, what work-item status is recorded? | Attribute-led routing should return exact supplied status values with candidate identity and citations, or explicitly mark missing values. |

## Medium: explicit Windchill and Configit (10)

| ID | Question | Expected-answer rubric |
|---|---|---|
| M1 | For Windchill Part `0000003874`, compare each Configit candidate’s rule expression and enabled value. Keep candidates separate and cite each value. | Return every expression and enabled value per candidate; retain the field-wiring caveat. |
| M2 | For Windchill Part `0000003874`, list each Configit candidate’s family code and rule-enabled value; mark any missing values. | Preserve all family codes, enabled values, and missing-field coverage. |
| M3 | For Windchill Part `0000003874`, show the Configit rule expressions and family codes. Pair values only when the evidence identifies the same candidate. | Include all supported values and pair only evidence-linked records. |
| M4 | For Windchill Part `0000003874`, compare Configit rule descriptions with their expressions. Mark missing descriptions without omitting candidates that have expressions. | Include each expression and mark each absent description; do not filter candidates. |
| M5 | For Windchill Part `0000003874`, what Configit feature descriptions and family codes are available? Mark missing descriptions and cite supplied values. | Preserve all family codes and explicitly mark missing feature descriptions. |
| M6 | For Windchill Part `0000003874`, what Configit work-item status and native ID are recorded? Keep the work-item identity and status tied to their evidence. | Report exact status and native-ID evidence without joining separate records. |
| M7 | For Windchill Part `0000003874`, which Configit rules have an expression and an enabled value? Also identify missing descriptions rather than filtering those rules out. | Return all expression/enabled values and description gaps. |
| M8 | For Windchill Part `0000003874`, make a per-candidate view of Configit expressions, enabled values, and family codes; preserve conflicts and gaps. | Preserve every supplied value and gap without cross-candidate merging. |
| M9 | For Windchill Part `0000003874`, compare Configit rule-description and feature-description coverage. Include any available expressions and clearly mark absent descriptions. | Report expression coverage and separately mark missing rule and feature descriptions. |
| M10 | For Windchill Part `0000003874`, summarize the Configit expressions, enabled values, and family codes in scope. Cite each value and say whether the evidence proves a direct Part-to-candidate assignment. | Include all supplied values and explicitly state the assignment boundary. |

## Medium: attribute-led, no application names (10)

| ID | Question | Expected-answer rubric |
|---|---|---|
| A1 | For part `0000003874`, compare each rule expression with its on/off value. Keep records separate and cite the values. | Return every expression and enabled value per candidate; retain the field-wiring caveat. |
| A2 | What family codes and rule expressions can you find for part `0000003874`? Pair them only when the records share an identifier. | Preserve all supported values and pair only evidence-linked records. |
| A3 | For part `0000003874`, which rules are enabled, and what expressions are recorded for those same rules? Keep false or unknown values too. | Return exact enabled values and corresponding evidence-backed expressions, including false or unknown values. |
| A4 | Can you find descriptions for the rules in scope for part `0000003874`? Show available expressions and mark missing descriptions. | Include all expressions and explicitly mark absent descriptions. |
| A5 | For part `0000003874`, what feature descriptions and family codes are present? If a description is missing, say so without dropping the codes. | Preserve all family codes and mark missing descriptions. |
| A6 | I’m looking at part `0000003874`—what statuses and IDs are recorded for its work items? Keep each status tied to its own item. | Report exact status and ID evidence without joining separate records. |
| A7 | For part `0000003874`, show the available expressions, enabled values, and any description gaps. | Return all expressions and enabled values; preserve description gaps. |
| A8 | Are the family codes consistent across the records in scope for part `0000003874`? Give each exact code and its expression when the evidence links them. | Report each code and only evidence-linked expressions; do not infer relationships. |
| A9 | For `0000003874`, compare the available descriptions with the enabled values. Keep values separate if the records cannot be reliably linked. | Preserve exact enabled values and description gaps without unverified joins. |
| A10 | I only have part number `0000003874`. Summarize the supported expressions, enabled values, and work-item statuses; keep record types separate and don’t imply a direct assignment. | Preserve all requested values and record types without asserting an individual Part-to-candidate assignment. |

## Scoring

An answer is satisfactory only when it selects the WC–Configit pipeline,
returns all supported requested values with citations, preserves conflicts
and field-level gaps, avoids claiming an individual Part-to-Configit
assignment, and renders in under 20 seconds from submit to final answer.
A timeout is not an acceptable latency optimization. Record browser elapsed
time and correlated runtime trace information for each case; inspect logs
before patching a failure. The A-series questions intentionally omit the
application names and test attribute-led routing.

See the [replay log](./windchill-configit-copilot-test-log.md) for run results.
