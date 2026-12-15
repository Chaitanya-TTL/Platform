# Lattice Logo-Only Source Buttons

## Intent

Make the `/lattice` source selector easier to scan by showing application logos instead of logo-and-name cards.

## Goals and non-goals

- Show only the supplied Windchill, SAP, Configit, and Codebeamer logos in the source selector.
- Center each logo and use `object-cover`.
- Remove Teamcenter from this selector because no Teamcenter logo was supplied and the user requested its button be removed.
- Preserve the existing responsive layout, selection behavior, selected defaults, disabled state, and accessible source names. Hide the checkbox visually while retaining keyboard access and a visible focus indicator.
- Do not change other application-selection surfaces or search behavior.

## Approaches

- **Keep the current responsive selectable cards and replace their contents with centered logos.** This preserves the existing interaction and layout while making only the requested visual change. Selected.
- **Replace the cards with a compact icon toolbar.** This would alter sizing and interaction without being required, so it is out of scope.

## Constraints and implementation decisions

- Use the four existing image assets in `frontend/public/images`.
- Keep accessible names on the interactive controls while removing visible source-name text.
- Place the logos on a small white backing so the supplied dark marks remain legible in dark mode.
- Update focused tests that currently assert the old source names or logos.
