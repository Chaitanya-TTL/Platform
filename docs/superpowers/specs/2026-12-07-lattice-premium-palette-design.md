# Lattice Premium Palette Direction

## Intent

Make the Lattice investigation Copilot feel calmer and more premium while retaining Tata Technologies branding. The current screenshot gives Deep Blue and bright selection colors too much surface area, and justified answer copy creates uneven word spacing.

## Goals

- Start with the investigation Copilot drawer: conversation list, answer surface, and composer.
- Use the selected Tata palette anchors: Steel Grey `#272727`, Aerospace Purple `#340635`, White `#FFFFFF`, and Deep Blue `#001B5B`.
- Use a dark-first treatment: Steel Grey and carefully derived Steel Grey tones form the main surfaces; Deep Blue is reserved for navigation and primary actions; Aerospace Purple is a restrained secondary signal; White carries readable text and contrast.
- Derive surface, hover, pressed, selected, and disabled tones from the anchors in OKLCH. Use small perceptual lightness steps, not a literal 100-point jump across the full lightness scale, and verify contrast for every resulting pairing.
- Keep answer prose left-aligned, with a readable line length and consistent paragraph rhythm.
- Keep iconography coherent with the existing UI: one line-icon family per surface, consistent sizing and stroke weight, and no new icon dependency.
- Preserve the current light/dark theme toggle, DM Sans typography, existing interactions, and semantic loading/error states.

## Non-goals

- Do not change the Lattice graph/canvas, its toolbar, inspectors, nodes, edges, or graph-specific colors.
- Do not change non-Lattice routes, logos, banners, APIs, conversation behavior, or typography. Defer NewPanam Skyline until approved local font files are available.
- Do not redesign every Lattice screen in this first pass. Validate the Copilot drawer first; reuse the palette system on other non-graph surfaces only in a later approved pass.

## Approaches

1. **Dark-first (selected):** Steel Grey-derived surfaces dominate; Deep Blue anchors a small number of primary controls; Aerospace Purple marks a limited secondary emphasis or selected-state detail. This keeps the technical character while reducing the current saturated-blue field. It requires deliberate tonal separation because the three dark anchors are visually close.
2. **Neutral-first:** White and light neutrals dominate, with Steel Grey for structure and the two brand colors used as accents. This is calmer but does not follow the preferred dark-first direction.

## Color and interaction constraints

White against the three dark anchors measures at least `14.94:1`. However, pairwise contrast among Steel Grey, Deep Blue, and Aerospace Purple is only `1.07:1` to `1.15:1`; do not rely on adjacent dark anchor colors alone to distinguish nested surfaces. Use measured tonal variants, spacing, and clear separators, and verify the actual rendered states in both themes. Hover and pressed states should be subtle perceptual shifts rather than full hue or lightness changes.

## Acceptance criteria

- The Copilot drawer reads as a layered, dark enterprise workspace rather than a single saturated-blue panel.
- Selected conversation, primary actions, and secondary emphasis are distinct without competing.
- Answer text is left-aligned and readable at desktop and mobile widths.
- Hover, pressed, selected, disabled, and keyboard-focus states are visible and contrast-checked in light and dark themes.
- Graph/canvas visuals and behavior, non-Lattice routes, DM Sans, and all existing conversation behavior remain unchanged.
