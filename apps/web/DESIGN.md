# CareLoop Clinician: design notes

The palette, type, spacing, radius, shadow and motion come from `@careloop/design-tokens`; this file records where the layout came from and the rules the screens follow.

## References

Three production screens were studied through Screenrove before anything was drawn. From Twenty's company record (`twenty-product-company-record`, captured 2026-10-22) came the patient header: one identity line under the name, then key facts as a quiet label-and-value list rather than a form, which is how the Epic chart panel lays out problems, medications, results and allergies. From folk's contact side panel (`folk-product-contact`, captured 2026-10-21) came the density and the restraint: small muted section labels, generous vertical rhythm between facts, and no borders where a gap will do, which shaped the open case and medicines panels. From Grafana Cloud's dashboard (`grafana-product-dashboard`, captured 2026-10-22) came the panel grid with a title in each card and one number big enough to read from across the room, which is the "Between visits" panel's reading tiles with their tabular numerals and the five previous values underneath. Structure only was taken from each; every colour and size is CareLoop's own. Inspo's category evidence (24 sites) measured the genre at 79% light paper surfaces and grotesk sans, which the paper white and Inter choices sit with.

## Rules the screens keep

- Coral marks the one primary action and the highest clinical state; it never fills an area larger than a tag or a button.
- Priority and alert state come from one registry (`src/ui.tsx`), so Urgent and High are coral, Medium is amber and Low is slate blue on every screen.
- Readings use tabular numerals; the latest value is large, the trend below it is small and right-aligned by date.
- Elevation is a border plus a soft shadow. No gradients, no glows, no gradient text, no icons that stand in for words.
- Motion is 150 ms on hover and focus only, and the token build zeroes it under `prefers-reduced-motion`.
- Every screen carries the "Synthetic data" badge in the top bar, and the worklist shows no names: a clinician opens the patient view to see them.
- Focus is a 2 px ring in the focus token; a skip link is the first focusable element.

## Direction (from the unslop pass)

- Product. A between-visit view of a chronic-care patient for the clinician who has their Epic chart open.
- Character. Calm, exact, a little warm.
- World. Paper charts and a quiet ward desk: warm paper, ink, one coral marker.
- Moments. The reading tiles: one large tabular number per kind with its five previous values beneath it. The stale ribbon on the Epic chart.
- Signature. The coral ring in the wordmark, echoed as the left rule on an open alert.

Audit on 9 December 2026 found light slop only: an uppercase tracked eyebrow, a disabled primary button that read as a coral fill, an ambiguous alert line and a second panel row that did not share the first row's columns. All four were fixed; palette, type and layout kept.
