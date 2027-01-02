# DESIGN.md — the Paper & Ink design bible

This file is the single source of truth for the visual and UX design of every project in this repository: Flyleaf, Score, Post and Plate (the FocusPhone heads), Folio, Index, Foreword, Pulp and Constitution, and anything built here in the future. Code does not carry design opinions of its own; it carries tokens that mirror this document. **No color or type-size literal may appear outside a project's registered token files** (§19) — leak-guard tests enforce this.

Reorganized in the P4 design-system expansion: **foundations → materials → color → controls → patterns**. American English throughout (color, gray, favor, organize).

---

## 1. Principles

1. **Colored media on paper.** Every surface is warm paper; everything on it is made with real drawing media — ink, colored pencil, marker, highlighter, watercolor. The apps should feel like well-made stationery worked by hand, not software.
2. **Calm lives in the journey.** Restraint is spent on flow, density, and quiet interactions — not on withholding color. Color may be lively as long as it reads as art supplies on paper. Noisy, naggy, cluttered, or input-hungry screens fail the acceptance test; a warm palette does not.
3. **Light only.** One visual world, by decision. There is no dark mode; night comfort is the OS's job (Android Night Light / Bedtime). Every color is defined for light only.
4. **Color carries meaning by role.** Color is assigned to semantic **roles** (action, positive, resolved, reference, caution, problem, in-progress), never decoration. A role resolves to a lively value on screen and a muted, grayscale-safe value in documents (§3). (This supersedes the old "one accent, one meaning" rule; terracotta is retired.)
5. **Typography does the hierarchy.** Size, weight, and family carry structure. Serif reads, sans operates, mono is machine text, and a calligraphy hand is the owner's voice.
6. **Quiet by default.** Fewer words, sentence case, generous space. Success is a silent inline state change; only problems speak up. No toasts, ever.
7. **Act, don't ask.** Actions happen immediately with a window to undo — confirmation dialogs are not part of this language. There is no destructive button; destructive acts are undo-first.
8. **The books are part of the system.** Each app is a book with a painted cover; generated PDFs follow this bible exactly as the apps do.

---

## 2. Materials

Four drawing media, each assigned a **job** so the metaphor is systematic, not decorative. Rendered **procedurally** by one shared engine, **`Storyworthtelling.Materials`** (BCL only: the seeded tiles, their approved strengths and the tab glyphs), turned into cached Android shaders once a process by **`Storyworthtelling.Materials.Android`** for both the native and the MAUI heads, and into a Skia shader by `Storyworthtelling.Paper` for documents. (It is not in `Storyworthtelling.Paper` itself, as this section first said: that would ship SkiaSharp and PDFsharp inside every native head.) Intensity is calibrated **per material**; texture is **always on** (no opt-out) but capped so it never fails contrast (§17). Textures are baked to cached bitmaps/shaders once per size+token and reused — never regenerated per frame; **60fps scroll is a merge gate**.

| Material | Job | Rendering |
|---|---|---|
| **Paper** | The ground of every screen — one consistent warm cream, same color *and* grain everywhere. | Seeded monochrome grain, ~12.5%, on `Paper` grounds only. |
| **Watercolor** | Covers only: the app icons, the shelf covers and Flyleaf's cover. **Never on an in-app screen** (owner's ruling, W8.8): no header, empty-state or loading washes. | Soft multi-stop radial washes, painted into the cover art by IconStudio (hybrid with procedural grain). |
| **Highlighter** | Attention / active / selected. A translucent band (25–35%) behind full-strength ink that **adopts the functional hue** of what it marks. May sit over any surface, opacity-tuned so ink over it clears AA. | Translucent wash tier (T1) of the relevant role. |
| **Colored pencil** | Semantic marks: chips, ticks, finding tags, margin notes, in-app icon strokes. The hand-drawn "this means something" material. | Grainy stroke/fill of the role's mark tier (T3). |
| **Marker** | Emphasis: heading underlines (full-width, gently curved, rising from the left), tab labels, tags. Never the heading text itself. | Near-solid streaked stroke of the role's mark tier. |

Every material carries slight texture/imperfection — including functional controls — but texture behind text is capped (§17) and glyph strokes stay legible at 16dp.

**The materials table (approved W8.8).** What each texture is, concretely; `MaterialStrength` holds these numbers and `Storyworthtelling.Materials.Tests` holds the tiles to them.

| Material | Where it goes | How it is drawn | Strength |
|---|---|---|---|
| **Paper** | Every screen ground in both kits; cards on paper; the binder gutter and cloth tabs | Seeded ink flecks over the flat paper colour, one tile texel a device pixel; the same tile in the apps and in documents | ~1 pixel in 6 at 12.5% ink (tile 256, alpha 32, density 6, seed 1913) |
| **Colored pencil** | Every tab and in-app glyph; checkbox box and tick; chips' outline and on-fill; slider and Dial filled track; secondary button outline; progress meters | The role's **mark** tier with tooth: the colour flakes off in clusters that run diagonally and nibble the stroke's edges; one tooth texel is 0.5dp | About half the pixels keep 30–70% of the colour; about 1 in 10 drop out entirely |
| **Marker** | Heading underline; primary button fill; tags (New, Carried, Regressed…); the active tab's label | Near-solid **mark** (or **deep**, for a button) with fibre streaks that run along the stroke, never across it; heavier edges; thinning where the stroke ends | Neighbouring streaks differ by up to 20%; edges up to 12% darker; the last tenth thins by up to 25% |
| **Crayon** | Plate's Darkroom only: the developing tray, the line the prints hang from, their pegs and the safelight (owner's approval, Dec 2026) | The **ink** (or, for the safelight's lamp, the **Problem** mark) laid in heavy wax that the paper breaks up: bare paper and thin coats run in streaks along the stroke; one wax texel is 0.75dp | A fifth of the paper skipped; another sixth kept at 55% |
| **Highlighter** | Selected rows; the segmented control's choice; filter chips that are on; search matches; the accordion picker's choice | The **wash** tier behind full-strength ink, streaked along its length, edges wandering gently, chisel-cut ends where the colour pools | Averages 30% (wash alpha 77); streaks 22–38%; pooled ends to 45% |
| **Watercolor** | App icons, shelf covers and Flyleaf's cover only. **Never on an in-app screen** (owner's ruling, W8.8, after the mock-up of header, empty-state and loading washes was declined) | Soft radial washes in two or three stops of the identity hue, a darker bloom edge, the paper grain over the top; painted into the cover art | Peak 12–18% of the hue; bloom edge up to 8% darker |
| **Pressed** | Every button, row and chip while held | An inset hairline, and the surface's own grain or tooth lifts briefly; no colour change (§8), over Quick 150. Reduced motion keeps the hairline | The grain or tooth rises by half |

**Scrapbook materials — a scoped departure for Constitution (C-3.1.3).** Constitution's pages are a scrapbook, not a single cream sheet: a **crinkled ground** (creases and ticks), perforated edges, **tape**, magazine stock with halftone, a notepad leaf, a receipt, and a doctor's-chart grid. This departs from the one-cream-paper rule above the way Flyleaf's bookcase departs from §1/§5: scoped to that app, documented here so a later guard does not "fix" it, and drawn from `MaterialTokens` (§19) rather than app literals. What does not depart: **no shadows** (pieces are laid flat, edges and tape do the lifting), text still lies on paper-toned stock so §17 contrast holds, and every other app keeps the single cream ground.

---

## 3. Color — the role model

Color is a set of **roles**, each named semantically (so a later re-tint never renames a token). Every role carries **five tiers**:

| Tier | Name | Use |
|---|---|---|
| T1 | wash | highlighter / translucent selection |
| T2 | fill | soft fills, chart areas |
| T3 | mark | pencil strokes, chips, glyph signal |
| T4 | text | text-on-paper (meets AA) |
| T5 | deep | small text / dense contexts (AA at any size) |

Each role resolves through a **profile**: **App** (lively, on-screen) and **Document** (muted, for reMarkable/PDF — the §16 grayscale-safe set). One document surface variant renders grayscale (rM2); the color e-ink (Paper Pro) and screen-PDF variants share the muted hues. The role table below shows the App value; the muted Document set and the separable rM2 gray ramp are generated alongside it.

### Roles (App profile — OKLCH-generated, §19)

The values below are emitted from the OKLCH source spec (`PaletteSpec` + `Oklch`), which places every role on an even hue wheel and every tier on a shared perceptual-lightness ladder — so the family is coherent and the text/deep tiers meet AA by construction. A parity test regenerates and asserts these; to change the palette, change the spec.

| Role | Meaning | mark (T3) | text (T4) | deep (T5) |
|---|---|---|---|---|
| **Action** | pine — primary action / commit, active | `#38734A` | `#295E3A` | `#174025` |
| **Positive** | leaf — good news / success | `#517025` | `#405B18` | `#293E08` |
| **Resolved** | gray — a settled / closed delta | `#68645E` | `#54514B` | `#393632` |
| **Reference** | slate-blue — prior draft / context / structure | `#4C6787` | `#3B536F` | `#26384E` |
| **Caution** | ochre — a "consider" / soft heads-up | `#805F00` | `#694C00` | `#493200` |
| **Problem** | rose — regression / contradiction / blocked | `#9E434B` | `#82333B` | `#5C1F26` |
| **In-progress** | teal — currently working / running | `#18717C` | `#085C65` | `#003F46` |

Fills (T2): action `#A5C8AD` · positive `#B1C69A` · resolved `#C0BDB9` · reference `#AEC0D5` · caution `#D0BB91` · problem `#E8ACAD` · in-progress `#9BC7CD`. Washes (T1) are the mark hue at the highlighter alpha (~30%). Filled primary buttons use the **deep** tier so `PaperBright` text clears AA.

Terracotta is **retired from every screen and every document**: the old "active" accent is a **muted pine**, and report rules, bullets and covers regenerated accordingly. It survives in exactly two places, both outside any page: `PaperColorTokens.Accent` behind the legacy `PaperRole.Active`, which no renderer asks for (Folio's `ReportPalette` exists so none can), and IconStudio's `Tokens.AccentHex` in the Flyleaf bookplate icon's ornaments.

### Neutrals & the two inks

| Token | Hex | Role |
|---|---|---|
| `Paper` | `#FAF8F2` | The ground of everything |
| `PaperBright` | `#FFFFFF` | Cards that lift, primary-button text |
| `PaperDeep` | `#F1EBDD` | Inset panels, explainer cards, mono fields, overlay haze |
| `PaperShade` | `#E9E1CF` | Slider tracks, letterbox fill |
| `Hairline` | `#E3DCC9` | Borders, dividers |
| `Ink` | `#33322B` | Body & UI text, glyphs |
| `InkSoft` | `#6B6759` | Tertiary text for long runs |
| `InkMuted` | `#8A8578` | Secondary text, metadata (≥14sp) |
| `InkBlue` | `#2C3E5E` | "The pen": signatures, editorial marks, and the color of the voice |

**Ink-black** reads the body and UI. **Ink-blue** is the pen. The owner's voice is set in a **calligraphy hand** (Italianno, §4) colored ink-blue.

### Identity hues

Each app (book) has a **signature identity hue**, kept as a **separate set** from the semantic roles so a tab or accent never reads as "caution." Each app's identity is **sampled from its painted cover art** during its phase, not fixed here. Identity hues color the binder tabs (§10) and per-app accents.

Sampling is not the whole rule: a sampled hue is then **checked against the semantic roles it will sit near**, and moved if it crowds one. The binding is **≥ 20° of OKLCH hue separation from every chromatic role**, and it is enforced, not asserted — `IdentityTiersStayClearOfEverySemanticRole` reads each committed tier back through `Oklch.FromHex` and measures it against `PaletteSpec.RoleWheel` itself, so a role moving is caught too. The near-neutral *resolved* role is excluded: at 0.010 chroma it is a warm gray, and an angle measured off almost no chroma is not a hue anyone can see.

*Score* was rotated off its as-painted hue for exactly this reason, by **rotating the painting** rather than re-prompting it, so the paper texture and pigment blooms are as painted and only the hue moved. **What shipped sits at 178°, 29° clear of the in-progress teal at 207°.** (Earlier revisions of this section described that move as 174° → 165° for 21° of separation. None of those three figures matches the committed ladder or the role wheel; the outcome was always sound, the narrative was not. Nothing caught it because the per-app identity ladders are hand-committed rather than generated by `PaletteSpec`, so they sit outside the generated-vs-committed parity test — bringing them under it is open work.)

*Plate* is the case that shows the rule working. Twelve cover studies were generated from
their subjects with **no colour named in any prompt**; eleven landed between 47° and 102° —
the warm band the caution ochre and Flyleaf's amber already hold — because photography is
sepia however you render it. The twelfth, the same lens-and-tree subject as the chosen cover
regenerated under identical wording, measured **326.5°**: free wheel space, unprompted,
because its coating flare came out magenta where the chosen cover's dust is warm. So Plate's
identity is sampled from its own art and needs no departure at all. Its **binding** does
depart from Post's construction, though not from this section: it is the light `ground` tier
with the rule, brackets and lettering inverted to ink, because §12 warns that a binding
harmonising with its art makes the book hardest to pick out of the row and Plate's cover art
is a near-black lens. That is Score's construction, taken for Score's reason.

*Post* is the one deliberate departure from "sample the art". Its mailbox painting samples near **65°**, which is 14° off the resolved gray and 24° off Flyleaf's amber — an identity that would read as a status *and* look like the launcher on the shelf. §12 already allows a binding to contrast the art it wraps, so **Post's hue is sampled from the binding cloth, at 285°**, where the nearest role is the slate-blue reference a comfortable 32° away.

Registered ladders (per-app `Design/DesignTokens.cs`, §19):

| App | fill | ground | mark | text | deep | cloth | hue | nearest role |
|---|---|---|---|---|---|---|---|---|
| Flyleaf | — | `#C9803A` | `#B4552F` | — | `#8A4A22` | — | 41° | problem, 24° |
| Score | `#AFC0BC` | `#93ABA5` | `#436A61` | `#35544D` | `#263B36` | — | 178° | action, 26° |
| Post | `#B9B9D4` | `#A1A1C7` | `#5C5894` | `#494676` | `#333252` | — | 285° | reference, 32° |
| Plate | `#C8B5C8` | `#B69BB6` | `#7A4F7B` | `#613F62` | `#442D44` | — | 326° | problem, 50° |
| Folio | `#C1C197` | `#919059` | `#6B681E` | `#575410` | `#3B3902` | `#B32738` | 107° | positive, 21° |
| Index | `#B6C3A9` | `#839372` | `#596C45` | `#475735` | `#2F3C21` | `#4E5F3A` | 129° | positive, 0° |
| Foreword | `#E8B99A` | `#DFA277` | `#CA662D` | — | `#6E3512` | — | 47° | caution, 29° |
| Pulp | `#CCB8A2` | `#BCA080` | `#835618` | `#684414` | `#493113` | `#F7AC4D` | 70° | caution, 14° (recorded) |
| Constitution | `#A4C1D0` | `#82ACC1` | `#1B6A89` | `#15546E` | `#143B4C` | `#82ACC1` | 230° | progress and reference, 23° |
| Binding | `#D6B2C1` | `#BF8EA3` | `#844161` | `#6B314D` | `#461F31` | `#D2A647` | 351.5° | problem, 25° |

Flyleaf's three tiers predate the five-tier ladder and are **provisional** pending a resample.

**Cloth** is the binding (§12), and it is registered only where a ladder commits one as a hex: Folio's deep red, deliberately not its olive identity, and Index's `#4E5F3A`, which is simply the identity hue deepened. Index's is held identical in `Tools/IconStudio/Tokens.cs` (`IndexClothHex`) and in Flyleaf's shelf (`Codex.Domain` `DesignTokens.Identity.Index.Cloth`). The other bindings are described in §12 (Score's cream linen, Post's deep indigo, Plate's light ground tier) rather than registered as a hex here.

*Folio* is the **tightest ladder in the suite** at 21.4° from the positive olive — inside the floor,
but only just, and worth knowing before anything on that side of the wheel moves. The window it was
committed at the centre of (105–109°) is the only one left that clears every role and every sibling;
the wheel is nearly full. Its tiers were registered here and brought under a guard late, in P10
Release I: they lived in `Tools/IconStudio/Tokens.cs` and in no table, so the suite's hue-separation
check — which enumerates its apps by hand — simply did not know about them. `Folio.Tests`'
`IdentityLadderTests` now covers them, and adds the half the suite's copy never did: distance from
every *other* app's committed identity, which is a different failure from crowding a role.

*Index* is one of the suite's two departures the 20° floor itself does not survive (the other is Pulp's, below). Its identity hue is
the bookplate cover's own green, sampled at **129°** — the same hue the Positive role sits at, a
**0° separation** where the floor asks for 20°. It is recorded here rather than resampled or
rotated because D116 makes the collision **inert rather than ambiguous**: Index draws no Positive
role anywhere on its own pages — a paid-off loan is Resolved (settled, crossed out per D12)
rather than shown Positive, and an under-limit budget line takes no colour at all — so there is
nothing on an Index page a Positive-role green could be mistaken for. It is a single, named
exception, for Index against Positive only; every other role, and every other app's identity,
still has to clear 20° from Index. `IdentityTiersStayClearOfEverySemanticRole` gained a named exception list in P12
(`RecordedRoleDepartures`, built for Pulp); Index's tiers are not yet in that guard, so its departure
is recorded here in prose only.

*Pulp* is chosen rather than sampled, and the sampling is why. The den painting on its cover
measures warm, near **75°** — inside the band the caution ochre and Flyleaf's amber already hold.
The owner first chose a contrast blue sampled from the painting's projected sky (D201), then a
marigold at 63° (D202). Release A's app-against-app guard (`IdentitySeparationTests`) then found the
marigold **16.3° from Foreword's sunrise (47°)** — an identity this table had omitted, which is how
the gate's measurement missed it (Foreword's row is added above). **No yellow-orange clears both**
Foreword (needs ≥ 67°) and the caution ochre (needs ≤ 65°). The owner chose **Amber, 70°** (D275):
≥ 22.4° from Foreword's sunrise, ≥ 28.7° from Flyleaf's mark, clear of every other role and app — and
**14.3° from Caution, the suite's second recorded departure**. Like Index's, it is made inert by a
rule rather than tolerated: **Pulp draws no Caution on its own pages** (`Pulp.Tests`
`NoCautionOnPulpPagesTests`), so nothing amber on a Pulp page can be read as "consider this"; the
teen rating chip the gate drew in Caution takes the Reference slate instead (D276). The departure is
named in `DesignTokensTests.RecordedRoleDepartures` and pinned by
`PulpCautionDepartureStaysWhereItWasRecorded`, which fails if Pulp drifts closer to Caution or clears
it. An amber cannot carry text on paper at its own brightness, so the text-bearing tiers are browns of
that hue and the bright amber lives on the **cloth** (`#F7AC4D`) — a light binding with the rule,
flourishes and title in ink (6.72:1), Score's and Plate's construction. The ladder is held identical
in `Tools/IconStudio/Tokens.cs`, `Storyworthtelling.Paper/AppIdentityTokens.cs` and `Codex.Domain`
`DesignTokens.Identity.Pulp`. Flyleaf's warm icon ground (61.5°) is ~8.5° away; no guard compares
that tier between apps, so it is noted rather than recorded.

*Constitution* is cerulean at **230°**, taken from the binding cloth rather than the poster cover (Post's route), because the cover's own sky is an aged green-blue with no usable hue. 230° is the centre of one of the two windows left on the wheel that clear every role and every sibling by 20°: 23.0° from In-progress teal and Reference slate, 51.9° from Score, so **no departure is recorded**. The binding is the light ground tier (`#82ACC1`, Rec. 601 luma 0.635 against the 0.6 threshold, so the shelf draws rule and title in ink; a thin margin, pinned by `BookClothPaletteTests.ConstitutionClothInvertsToInk`). Its Document profile colour is the muted cerulean `#476F83`, the only identity colour its documents carry, so a greyscale rM2 loses nothing. The ladder is held identical in `Tools/IconStudio/Tokens.cs`, `Storyworthtelling.Paper/AppIdentityTokens.cs`, `Codex.Domain` `DesignTokens.Identity.Constitution` and this table, by `TokenParityTests.ConstitutionLadderIsIdenticalInEveryFile`.

*Binding*, the home app, is wine at **351.5°**, the centre of the last window that clears every role and every sibling by 20°, so **no departure is recorded**. Its binding is **gold** (`#D2A647`), the owner's choice: a light cloth with the rule, flourishes and title in ink, against the stitched house and circuit board of its cover. It stands in Google Home's place on Flyleaf's home shelf, beside Maps, whose cloth is teal (the In-progress text tier) so that the two are told apart.

### Contrast (binding)

Body text ≥ **AA (4.5:1)**; UI/large text ≥ **3:1** — computed against the **darkest textured pixel** and **behind highlighter washes**, not the flat token. A role tier that fails is darkened to its `deep` tier. The contrast table is **generated and build-failing** (§19). Colorblind redundancy is not required on screen (single known user); documents keep their non-color cues (§16) regardless.

---

## 4. Typography

Four families, committed as static fonts in `/Fonts` (OFL; see `Fonts/LICENSES.md`):

- **Source Serif 4** (Regular, SemiBold, Italic, **Black**) — headings, reading text, PDF body, covers. The literary voice. (Black is new: it anchors the reworked display sizes.)
- **Source Sans 3** (Regular, SemiBold) — UI controls, labels, list rows. The working voice.
- **Cascadia Code** (Regular) — machine text: keys, SHA-1s, URLs, paths, figures, countdowns.
- **Italianno** (Regular) — a slender italic **calligraphy** hand, colored ink-blue, used **only** for the owner's voice messages. It replaced Pinyon Script (owner's choice, W10): elegant without the copperplate flourishes that made Pinyon hard to read, especially for children and at large text. It runs small for its size, so the voice is set at 34 on screen and on its own printed rung (`PaperTypeScale.Voice`, 25.5pt) rather than sharing Title.
- **Noto Serif and Noto Serif Hebrew** (Regular) — not part of the suite's eight. Foreword alone embeds them, for the Greek and the Hebrew of its interlinear pages, which Source Serif 4 has no letters for. They sit in `Foreword.Infrastructure/Fonts` with their licenses and set nothing else.

**Serif Italic has exactly one role**, and it is the empty state's invitation (§7). It was put to the
owner a second time when Foreword's prayer page drew its past-entry quotations in it, and the answer
was to keep italic where it is — so a printed quotation carries its quotation marks and the muted ink
and nothing else. That is a deliberately weak signal, which makes both of those load-bearing rather
than decorative wherever a page quotes something.

### Type scale (reworked — bigger, more contrast at the top)

| Token | Family/weight | Android sp | Printed pt | Use |
|---|---|---|---|---|
| `Display` | Serif **Black** | 44 | 33 | Screen headers, chapter openings |
| `Title` | Serif SemiBold | 28 | 21 | Section heads |
| `Heading` | Serif SemiBold | 18 | 13.5 | Card titles, sub-heads |
| `Body` | Sans Regular (UI) / Serif Regular (reading) | 16 | 12 | Default text |
| `Secondary` | Sans Regular | 14 | 10.5 | Supporting text, status lines |
| `Label` | Sans SemiBold | 13 | 9.75 | Field labels, buttons, chips, tab labels |
| `Mono` | Cascadia Regular | 14 | 10.5 | Technical strings, figures |
| `Voice` | Italianno | 34 | 25.5 | The owner's voice, in ink-blue |
| `Countdown` | Cascadia Regular | 40 | — | Cutover / unlock timer |
| `CoverTitle` | Serif SemiBold | 72 | — | Book/report covers |

Headings are ink-black Serif with a **full-width marker underline** (a gently curved stroke rising from the left, in the section's functional or identity hue). Body reading stays at 16. Line height 1.35 for reading, 1.2 for headings. Sizes are never invented ad hoc.

---

## 5. Spacing & shape

- **Spacing scale (dp/px):** 4 · 8 · 12 · 16 · 24 · 32 · 48 · 64 · 96.
- **Airy by default, just fuller.** Screen edges 24dp; whitespace is the primary separator. Working screens may carry more content than the Flyleaf home, but the 24dp edges and whitespace-first rule hold. Hairlines only where scanning demands (list rows, tables); boxes only where grouping demands.
- **Corner radius:** soft-cornered stationery, 10–16, **never pills**. Inputs/buttons/cards 12; the switch is a **rounded rectangle** track, not a stadium.
- **Strokes:** hairline 1dp (UI) / 1.5px (PDF).
- **Touch targets:** minimum 48dp, strictly; list rows 56dp. Refined controls (switch, checkbox) keep small visuals with a padded ≥48dp hit-area.
- **No shadows, ever.** Paper does not cast digital shadow. Overlays separate by a dimmed **PaperDeep haze** + hairline (§7), not elevation.

---

## 6. Motion & feedback

- **Three durations:** `Quick` 150ms (state changes, tint fades, toggle slide, inline status), `Standard` 200ms (screen transitions, accordion expand, dog-ear entry), `Ink` 320ms (the ink-spread on hero moments and overlays only: a paper card's haze, the cover handing over). Decelerate curves; nothing springs or bounces.
- **Screen transitions** are a horizontal page-slide with a **subtle page-curl** at the leading edge. Switching binder-tab areas also uses the page-curl (every navigation is a page turn). The frameless cover-art load screen hands off to content with a page-curl.
- **Reduced-motion** drops the big movers (slides, curl, the ink-spread, ambient drift) and keeps only small opacity fades and instant state change. Animated texture freezes.
- **No haptics, no sound**, anywhere we control them — including all new controls.
- **Loading is words.** A quiet `Secondary` status sentence in the **In-progress (teal)** hue is the primary signal ("Composing page 12 of 40…"); a determinate meter shows a known count. The spinner is **retired** — unknown duration is a sentence, not an ornament.

---

## 7. Components

| Component | Recipe |
|---|---|
| **Primary button** | Marker-textured **Action (pine)** fill, `PaperBright` text, Label type, radius 12, padding 18×11. One per screen. In-flight: the button disables and a status line (In-progress hue) reports; no in-button spinner. |
| **Secondary button** | Pencil **outline** on paper, `Ink` text, radius 12. |
| **Quiet button** | No fill/border, `InkMuted` text; tertiary actions. |
| **Destructive** | *None.* Destructive acts happen immediately with an undo dog-ear (§13); truly irreversible acts use the inline countdown. |
| **Pinned bottom action bar** | Appears only when a screen has a primary action. Up to two — primary (marker-pine, right) + optional secondary (outline); a quiet Cancel may sit left. Never two primaries. 1dp hairline top rule, paper ground. |
| **Switch** | Rounded-rect track: `PaperShade` off, **functional-hue** on; ink-line paper knob, no shadow. |
| **Checkbox / radio** | Hairline at rest; functional-hue on. Indeterminate renders as a **circle** (vs the square check). ≥48dp hit-area. |
| **Segmented control** | Within-area view switch; selected shows the **highlighter wash** of the functional hue. |
| **Chips** | Four defined types: **filter/choice** (toggle, highlighter wash on), **input/removable** (× to remove), **status/read-only** (no tap target, exempt from 48dp), **assist/action**. |
| **Dial** | A circular control for a single value operated **while moving or not looking**: 270° hairline track, colored-**pencil** filled arc, paper knob, the figure in Cascadia at `Countdown` size in the centre. No shadow, no gloss. Use only where a big imprecise target genuinely beats a small precise one — a slider is the default and this is the exception. Added in P6 for Score's workout tempo. |
| **Stepper** | ±, disabled at bounds, long-press to repeat; value in mono. |
| **Slider** | Range (two-thumb) supported; filled portion is a colored-**pencil** track; value bubble on the thumb while dragging. |
| **Text field** | `PaperBright` fill, 1dp `Hairline`, radius 12. Focus = 2dp **Action** border, no glow. Mono variant: `PaperDeep` + Cascadia. Required fields carry a **faint identity-tinted fill**. Multiline auto-grows. Validation on blur, then live. Two secret variants: **masked** (dots + reveal) and **clear-secret** (mono, always visible, no clipboard block — the vault passphrase). |
| **Picker** | Inline-**accordion**: the field expands in place (no overlay, no dialog). |
| **Flip date picker** | Single-date, split-flap style: three flip columns (Month / Day / Year), flip up/down. |
| **Search field** | Leading lens glyph, clear affordance, empty-state invitation. It **filters in place** — it narrows the list it sits above; it never navigates to a results screen. **Pinned directly under the screen header**, above any sort/segment control, and it does not scroll away. It appears on **any list that cannot fit one screen** and is omitted where the content already does. The field takes the area's **identity border** while it holds a query, matches take the **highlighter wash** behind full-strength ink (§8 Selected), and the count line reports **matches of total**, not a total. Where a list spans more than one source, the filter spans them too — one field, one list, no seam. |
| **Artwork slot** | Externally-supplied imagery — album and podcast art — is **content, not palette**: it keeps whatever colour it arrives with. What the system governs is the **window** it sits in. Every piece of art is framed by a hairline keyline and **never bled to the edge** — the ex-libris plate anatomy (§12) applied to someone else's picture, which is what lets a saturated cover sit on paper without either one losing. Art earns a slot only where it **distinguishes** something: a flat list of many items leads each row with it; a list already scoped to one work (an album's tracks) carries none, because every row would repeat the same picture. Missing art falls back to the miniature bookplate, so a ragged library reads as plain bindings rather than broken images. |
| **Cards** | Four types: **warning** (`PaperDeep`, 3dp Action left rule), **explainer** (`PaperDeep`), **hairline** (`PaperBright` + 1dp hairline), **stat** (a single mono figure + label). Each carries the paper grain (§2). There is no cover card (owner's ruling, W8.8): watercolor stays on the covers themselves. |
| **List rows & tables** | 56dp rows (Sans 16 `Ink` + Sans 14 `InkMuted`), hairline dividers, no zebra. Real tables where truly tabular (header row, aligned columns, horizontal scroll). Figures in Cascadia mono, right-aligned, tabular; negatives/deltas take the functional hue. Rows expand via the one inline-accordion pattern. |
| **Action card** | Long-press → a **centered** paper card over a **PaperDeep haze** scrim (tap-out dismisses), animated in with the Ink reveal. Item actions only; never a confirm dialog. |
| **Undo dog-ear** | The confirmation replacement: the act happens, then a **dog-ear folds into the top-right corner** carrying a **back-turn arrow** (functional hue, §13). It is not a bar and it turns to nothing — **tapping it reverses the act**. It holds **6s**, then flattens. While it shows it **overrides any notice fold**, so the corner never means two things at once. Never a dialog, never a toast. |
| **Inline countdown** | For the rare irreversible act: a Cascadia countdown + Cancel; executes only when the visible countdown expires; leaving cancels it. |
| **Status line** | The loading/progress voice: one `Secondary` sentence in the In-progress hue, updated in place. |
| **Empty state** | Centered `Serif` italic invitation on plain paper + the primary action. (The frameless cover art is the *loading* screen, not the empty one.) |
| **Screen header** | Every screen opens with an in-page `Display` Serif title + full-width marker underline; **stays pinned**. No standing top app bar. |
| **Phase chip** | Hairline pill (radius 10), Label type: "scenes 12 of 40". Active `Ink`, finished `InkMuted`, problems take the Problem chip. |

**Success is an inline state change.** The screen shows the new truth. Toasts and success alerts are banned; failures surface inline where they happen, worded per §14.

---

## 8. The state matrix

One rule set for every interactive element.

| State | Treatment |
|---|---|
| Rest | Hairline border, paper fill, ink text |
| Pressed *(hover folds in on pointer surfaces)* | Inset-paper: subtle inner hairline, texture lifts briefly — no color change (Quick 150) |
| Selected / active | Highlighter wash of the functional hue, behind full-strength ink |
| On / checked | Functional-hue fill (default Action pine) |
| Indeterminate | A circle mark (vs the square check), functional hue |
| Read-only | Shown, not editable; no caret, not dimmed |
| Disabled | Desaturate + dim (~45%); never silently removed from the DOM |
| Loading | Status sentence in the In-progress hue; determinate meter when known (spinner retired) |
| Error | Problem-rose border + helper text that states the fix |
| Success | Inline state change — the row updates; no toast, no banner |

The **custom focus ring is dropped**; the platform/TalkBack focus indicator is retained for switch-access.

---

## 9. Navigation & the app frame

- **Binder tabs.** In-app navigation lives on **right-edge divider tabs**, like a school notebook. A **26dp glyph above a horizontal label** — the label is never rotated — in a **66dp gutter**. A **page-edge line** runs down the right; inactive tabs are clipped at that line and point out toward the screen edge; the **active tab is page-colored and open on the page side (no left border)**, blending to the page at the seam without crossing into content. Tabs never overlap content controls (reserved gutter); the strip scrolls if there are many. **Aim ≤5 areas; six fits the gutter without scrolling** and has been drawn — Score runs six (Music · Podcasts · Playing · Discover · Workout · Settings). Past six the strip scrolls, which costs a tab its at-a-glance position, so six is the practical ceiling rather than a second aim.
- **The tab carries the color, not the glyph.** Tabs are **color-coded per area**, and an inactive tab is cut from **its own colored cloth** — the area's `fill` tier — so the strip reads as coded dividers at rest, the way a real binder does. The **active** tab stays page-colored per the rule above and takes its area's hue **in the ink** (glyph and label) instead. Tinting an inactive glyph on a neutral tab is the inversion of this and reads as a row of disabled buttons.
- **Two areas are fixed across every app**, so the parts that are the same everywhere look the same everywhere: the **home area takes the app's identity hue** (§3), and **Settings is always the neutral gray** — never an identity or role hue, in any app.
- **The middle areas may draw on the semantic roles**, and in Post they do — filed runs to the caution ochre, rolodex to the positive leaf. This is in tension with §3's rule that an area tint must never read as a status; it was raised once and the owner chose by color feel. **A page's accents wear its tab's colour** (owner's ruling, W8, one approach for the whole suite, reversing the restraint first recorded here): the filter field, segmented control, Dial and similar accents on a page take the hue of the tab it sits behind (`Tab.Hue`), and a page behind a role tab does not reach for the identity. The home area's tab is the identity, so its page wearing the identity is the same rule. A status is still told by its role in a chip, line or fold, never by an accent alone. `AreaHueTests.EveryAccentOnThePageWearsItsOwnTabsHue` (Score, Post) and `ScreenFixesTests.APulpPageWearsItsTabsHue` hold it.
- **Constitution's tabs: deep inactive cloths (D45) and shared hues (D84).** Constitution's inactive tabs for Workouts (red), Meals (steel) and Body (green) are cut from **deep inactive cloths** with paper lettering; a light steel would be indistinguishable from Settings' grey. And its tab cloths **may share a hue** with each other or with a role colour (shared hues allowed), so a fold wearing its own tab's hue on Workouts or Body is approved, not a defect. `AreaHueTests` is amended to match; both are recorded decisions, not precedents for other apps.
- **The strip is top-aligned** under the header, not centered in the well. A centered strip moves every tab whenever an area is added or removed; a top-aligned one keeps each tab where the hand last found it.
- **The frame.** Pinned Serif header (top) · binder tabs (right, always) · action bar (bottom, only when a screen has a primary action). Content scrolls in the well between; the frame stays thin (hairlines, no fills) so it reads airy.
- **Working landing.** Apps open onto a working "now" view (not a blank hub). The shared *pattern* (not a fixed component) always carries: the in-page Serif header, a "now" status block (display-only), the binder tabs, and a reachable primary action.
- **Back** = system back + OS edge-swipe (reads as sliding the page back); **going to an area's root** = **tapping the binder tab you are already on**, from any depth, exactly as you grab a tab in a real binder rather than paging backwards. Navigation therefore adds **no chrome** — no back button, no home button. The one exception is a screen that claims horizontal swipe for itself (a transport that swipes between tracks): edge-swipe back is ambiguous there, so *that screen* carries a back affordance, not the whole app. Where a filter field is on screen, back stacks — the first press clears the query and dismisses the keyboard, the second leaves the screen. **Overflow** is inline-only — no kebab menu; item actions come from the long-press action card.

---

## 10. Iconography

In-app glyphs are single-style **colored-pencil line icons**: pencil-textured 2dp strokes, geometric, no fills, capped for legibility at 16dp. Three sizes — **16 / 20 / 24** — inside ≥48dp targets. Ink by default; a **live/active** glyph takes the relevant **functional hue** (no single fixed accent).

**One shared set (W8.8).** The tab glyphs are `Storyworthtelling.Materials.TabGlyphs`: 29 drawings approved as a sheet, 2-unit strokes on a 24 grid with round caps and joins, each SVG path data. Both kits draw them through the one pencil painter (`MaterialPainters.PencilGlyph`), so a native tab and a MAUI tab are the same pencil. A concept is one glyph wherever it appears: every Settings tab is the sliders, and Pulp's and Foreword's calendars are one calendar. Where Android needs a resource (a notification's small icon), `Tools/IconStudio` writes the vector drawable from the same data (`glyph_*.xml`, never hand-edited). A new glyph is a drawing approved before it is added; `RepoGuards.Tests/MaterialsAreOneEngineTests` refuses a hand-drawn one.

---

## 11. Generated PDF & e-ink documents

Documents render through the **Document (muted)** profile and carry **grain only** — no pencil/marker/watercolor texture in report bodies (print legibility + e-ink limits). The old terracotta rules/bullets/covers regenerate to **muted pine**. Non-color cues (dash/dot/fill/marker per role) are retained so meaning survives grayscale. All page specs (margins, folios, cover, contents) are otherwise unchanged from the prior bible; only the palette and the accent color move.

---

## 12. Launcher icons & covers

Each app is a **book with a painted cover**. The launcher icon follows the approved **Flyleaf hero template**: a watercolor ground, the ex-libris composition, real-paper texture — **no single accent detail** (color comes from the ground and glyph). Each app gets **bespoke painted cover art**; generation is **hybrid** (baked watercolor wash + procedural grain + vector glyph via IconStudio). Until an app's art is dropped in, IconStudio produces a **plain signature wash + glyph** fallback so a build is never icon-less.

**The ex-libris plate — the anatomy, in order.** The art is a **window set into the binding**, never a full-bleed image:

1. **Binding cloth** — the ground the plate sits on. Chosen per app (§3 identity hues).
2. **Fine rule** — a hairline frame inset from the edge, **all four sides**.
3. **Corner flourishes** — the quarter-curve motif at each corner, **bilaterally symmetrical**: each corner is a *reflection* of the top-left, not a rotation of it. Rotating one asymmetric curl through 90° produces a pinwheel with no mirror line and reads wrong on a plate. The window's inset must clear the flourishes or it paints over them.
4. **Illustration window** — the painted art, framed by a keyline. Rectangular by default; a shaped window (Flyleaf's arch) is a per-app choice, and dropping the shape does **not** drop the frame.
5. **Title band** — beneath the window, on the cloth.

**Two variants, one plate.** The **shelf cover** (cover-out on the Flyleaf home, portrait at `CoverPortraitRatio`) carries the title — a book with no title cannot be identified on a shelf. The **launcher icon** (square) omits it: Android already prints the app name beneath the icon.

**Binding cloth is chosen per app and may contrast its own art.** It is not required to match the identity hue: a binding that harmonises with the cover art makes the book the hardest of six to pick out of the row. *Score's binding is **cream linen** with the rule, flourishes and lettering inverted to ink* — chosen because it is the only light book on the shelf and so is findable at a glance. *Post's binding is **deep indigo** against a warm mid-century mailbox painting* — and because that contrast is where the book's only cool color lives, Post's identity hue is sampled from the **cloth** rather than the art (§3).

**A corner motif need not be a curve.** The quarter-curve is the default, not the requirement — the rule that matters is the reflection. Post's corners are a **mitred bracket** (an L with an inner rule), chosen because the art it frames is flat and geometric, where a curl fights it, and because a bracket is the variant that stays crisp at 48dp.

**The maker's mark is not on the launcher icon or the shelf cover.** It appears on PDF/report covers, settings screens, and on the cover art **when that art is expanded into the app-open (frameless cover) load screen** — nowhere else.

---

## 13. Notifications

Two markers, taking their cue from the Mockup 01 icon direction:

- **Bookmark (out-of-app / launcher).** A ribbon bound at the spine that sticks out the **top** of the book near the left spine, **squared** end, in the functional hue — the launcher's "this app has a notification" marker.
- **Dog-ear (in-app).** A real **folded page corner** (top-right): a cream flap folded down revealing a **functional-hue** notice triangle behind it, with a crease line and a highlight along the fold. **One dog-ear, no count** (presence, not quantity) — so when several things wait at once, one fold carries them all and turning it lists them. It appears with a quiet fold-in (Quick 150) and never buzzes.

  The fold has **two jobs, and never both at once**. As a **notice** it marks something waiting and you *turn* to it when ready, with no clock running; it is **scoped to its page**, so on a list it holds what waits for the app and inside an item it holds what waits for that item. As an **undo** it carries a **back-turn arrow**, turns to nothing, and *reverses the act* on tap; it holds 6s (§7) and **overrides any notice fold** for that window, because an undo is a closing window rather than something that waits. Nothing else in the app announces itself: errors and pending decisions live behind the fold, never as banners or cards on the page.

  **Turning a notice fold turns the page to a Waiting page** (mockup 17, D162) — not an action card over the page: a Serif header, the page rule, a status line ("For Accounts · newest first"), and what waits written straight onto the graph paper, in the app's own binder frame with the area's tab still lit. Each notice is what happened and what to do next (§14), static and neutral, with a thin bar in its role colour, a **date** beside its headline in the relative-time rule (§14) and at most one secondary-button action. The page is **newest first by date**: dated notices run latest to earliest, undated ones keep a stable order of their own, and a notice an owner states again unchanged keeps its place. A notice goes when its cause does, and the page is live: if the last one resolves while it is open it says "Nothing waiting."

  The fold carries **six hues**, one per role it can report: Problem (a broken connection), Caution (something going stale), Action (the undo), Resolved, **Reference** (slate: something only worth knowing, such as how much of a plan's allowance is used) and **Progress** (teal: waiting, not wrong, the colour Score's Playing area and Index's Snowball already wear). Reference and Progress joined the kit's `DogEarHue` and the native `DogEar.Hues` together, so the component stays one across the MAUI and native heads. The ear is 40dp, in the page's top-right corner flush to the binder gutter, with the flap's loose tip lifted off the page and the back-turn arrow drawn as a stroked arc and head, not a glyph.

Push stays almost silent (§1): only new comms earn a buzz; everything else waits as a quiet dog-ear/bookmark or arrives on the reMarkable.

---

## 14. Voice, copy & formats

- **American English**, sentence case everywhere (including buttons). No emoji, no ⚠ glyphs.
- **No forced capitals and no letterspacing, anywhere** (owner's ruling, audit W8.5): not a small section label, not a cover's title band, and not where a mockup draws capitals (Index's mockup 7 does; the code follows this rule, not the drawing). `RepoGuards.Tests/DesignLiteralsTests` refuses `ToUpper`, `SetAllCaps(true)` and a non-zero letterspacing in every head, beside a number for a type size, a number for a corner radius (a drawn object such as Folio's cloth book keeps its own shape, named in the guard) and black or white paint.
- **Time is 12-hour** with an analog sensibility ("7:42 pm"); the home shows a drawn analog face.
- **List timestamps are relative** ("just now" → "5m ago" → "2h ago" → "yesterday" → "Tuesday" → "Jun 30").
- **Error template (binding):** *what happened* + *what to do next*.
- **Numbers & units:** counts "12 of 40"; durations "42 min", "1 hr 20 min"; interpuncts (·) join metadata; em-dashes (—) join clause-level status. A count agrees with its noun ("1 track", never "1 tracks" or "track(s)"), a number is grouped the same on every phone ("80,000", never the phone's own culture), a size says KB, MB or GB and a frequency keeps its tenths ("3.6 kHz"): all of it through `Storyworthtelling.Time.Quantities` (audit W11.5).
- **Contractions and the apostrophe (owner's rulings, audit W11):** fixed copy contracts ("couldn’t", "isn’t", "won’t") and takes the typographer’s apostrophe (’), never the straight one. No "please", no "we", no emoji or glyph (★ ✓ ⚠) in a label, and no three dots for an ellipsis (…). A screen never shows an exception's message, a type name or an HTTP status: it says what happened and what to do, through `PlainError.Describe` where the cause is a failure. Prompts, parsers, codecs, log lines and exception messages keep the words they need. `RepoGuards.Tests/FixedWordingTests` reads every string literal a screen, notice or printed page can show and holds all of it (a wire value or id is marked `// not copy: why`).
- **Toggles name the thing, not the verb** ("Listening Genius", not "Enable Listening Genius").
- **Owner's voice.** Functional labels/buttons/status/errors stay **static-neutral** (never sent to a model). **Situational messaging** — welcome, empty-state invitations, book-complete notes, and the one-line summaries an app names — may be **voiced** in the owner's voice, set in the calligraphy hand, but must **degrade silently to the neutral fallback** (or hide the line). **Errors are never voiced**: they stay in the template above, and each app keeps its voiced occasions as a closed list. A voiced line is built only from facts the app hands it, and never from a raw amount or an account's identity. **Every voiced line reads the learned profile** (audit W10.2): a seat with its own call (Plate's caption, Foreword's prayer line) sends the same profile block (`VoiceProfilePrompt`) rather than describing a voice of its own, and with no profile it shows no line; a seat whose baseline is written in code (Post's empty Mailbox, Plate's empty Darkroom) shows the drawn line at once and asks the voice to say it the owner's way (`VoiceRewrite`), keeping the drawn line when it cannot. A seat that only speaks is handed the read half of the store (`IVoiceProfileSource`), so nothing it reads can flow back into the profile. **The Call Sheet** (`Storyworthtelling.CallSheet`, audit W10.3, owner's ruling) lists every voiced line in the suite once — its app and seat id, the purpose and standing instruction Claude is given, the word limit, the model tier, what shows without a voice (Hide, or a plain line) and who reads it — and every app reads its lines from it, so a line is added or reworded there. `SeatPlan` is the one rule for when a line is written again: once per seat, facts and day, kept across a restart (`SeatMemoryFile`), and an empty attempt is tried again after ten minutes. Every app is on it: Index, Folio (its desk lines and empty desk) and Foreword moved last (audit W10.3d). **Facts, not figures (audit W10.5):** a seat is handed facts already reduced to words and counts, and a reply that states a digit, a number word, a name or a claim its facts never gave is logged by seat (`VOICE UNGROUNDED`, `Groundedness`) and still shown; the facts check is a log, not a gate. The named exceptions, where a figure is the fact: Index's Savings line may state a monthly rate; Constitution's Body seats carry their readings (never off the phone, D165); Score's workout and rescan lines carry a tempo and counts; Flyleaf's and Score's greetings carry the part of the day; Foreword's printed lines carry counts and the first event's time; Pulp's carry counts in words. A failed review is never voiced. A MAUI seat with no composer of its own goes through `SeatVoice` (facts as a list, the plan, the memory file). **The profile (audit W10.6):** learned from a sample spread across each manuscript (`VoiceSample`), its examples capped at 24 (the newest kept), sent as the compose call's cached prefix, sealed under the vault passphrase, and learned again from the remaining books when one is discarded (`VoiceRelearn`, at the next ingest). See `Storyworthtelling.Voice`.

---

## 15. Terminology glossary

One noun per concept, everywhere. **The fixed-copy glossary (audit W11, owner-approved):** **Vault passphrase** (never "Secrets vault passphrase"), and the Settings group is **Vault** · **reMarkable** as the name, "the reMarkable" in a sentence (not "the tablet") · **Delete** for data, **Remove from …** for taking something off a list · **Undo** on the dog-ear; **Bring it back** only for a vetoed title · **Refresh** for pulling data, **Scan** for the music library; "sync" stays off the screens · **Connect** / **Disconnect** (a bank, Google Messages) · **admin mode**, lower case in a sentence · **Claude key** (set in Folio) · **{App} diagnostics** / **{App} crash report**, never the repository's codename · American spelling (canceled, catalog, favorite, vacation, check a box).


| Term | Meaning |
|---|---|
| project | A manuscript being reviewed in Folio |
| scene · evidence image · reference sheet · report | (Folio's nouns) |
| admin mode · block/unblock · cutover · deliver · thread · shelf/bookend · feed/episode | (unchanged; the tray is retired, Flyleaf is one bookcase) |
| **binder tab** | The right-edge divider navigation to an app area |
| **dog-ear** | The in-app folded-corner marker: a waiting item / undo |
| **bookmark** | The launcher ribbon marker: an app has a notification |
| **cover** | An app's painted book cover (icon + hero art) |
| **wash** | The highlighter's translucent tier (T1) behind a selection; watercolor appears only on covers (§2) |
| **maker's mark** | The owner's signature emblem |
| **flip picker** | The split-flap single-date control |
| **identity hue** | An app's signature color, sampled from its cover (never a semantic role) |
| **correspondence** | Post's word for a thread: one person, every channel, in time order. *This narrows the suite-wide "thread", which stays the general noun everywhere else — inside Post, say correspondence.* |
| **mailbox** | Post's home area: everything that has arrived and is not yet dealt with |
| **filed** | Post's done area: dealt with, deleted at the source, kept as a ghost |
| **rolodex** | Post's contacts area, keypad included |
| **circulars** | Machine mail — marketing, newsletters, bills, transactional — banded below the human mail |
| **dispatch** | Post's send verb |

---

## 16. Device-adaptive color (Document profile)

The role model resolves per profile at render time. **App** = the lively §3 set (screens). **Document** = the muted set for reMarkable Paper Pro (color e-ink), rM2 (grayscale), and the screen/Drive PDF. The muted set keeps the deliberate, separable **rM2 gray ramp** so roles stay distinguishable after desaturation, and **every role carries a non-color cue** (weight, dash, fill, marker) so no document meaning depends on hue alone. Grounds shift per device. `PaperPalette.Resolve(role, tier, profile)` in `Storyworthtelling.Paper` is the only way above the tokens to get a color.

---

## 17. Accessibility (binding)

- **Contrast:** AA per §3, verified against the worst-case textured/washed pixel; the table is generated and build-failing. **Words are never InkMuted** (owner's ruling, audit W9.1): secondary text, field and tab labels, hints, placeholders, quiet buttons and empty states are **InkSoft** (5.3:1 on Paper; 4.25:1 on the darkest grain pixel, accepted). InkMuted is a stroke colour — a pencil outline, a chevron, a divider — and a struck or disabled line. `RepoGuards.Tests/AccessibilityTests` refuses InkMuted text.
- **Screen readers (W9.1):** every Serif header is a heading (`PaperUi.Headed`; the MAUI kit marks Display, Title and Heading labels through `PaperSemantics`); a status line or problem line is a polite live region, so its new words are read; the dog-ear says what it carries when it folds in; a checkbox, tab and segment say their state; a disabled control is `Enabled = false`, not only faint; a drawn view a person can tap describes itself — Flyleaf's shelf through a node per book, the clock and each bookend (`ShelfAccess`, W9.2).
- **Controls (W9.3):** a dial is a slider to TalkBack and steps by scroll action or D-pad; a paper card is modal; a glyph button is 48dp and read by its words; a drawn shelf or chart is read through buttons or a one-sentence summary; a document carries its title; a line held up to be read lasts the person's reading time, and anything drawn frame by frame asks `PaperMotion.Reduced` first.
- **What the owner approved from the W9 mock-up:** a chosen picture in Plate's Darkroom carries the kit's ticked box as well as its wash, and a Flyleaf spine's title takes whichever of ink or paper-white reads better on its cloth (`BookClothPalette.SpineTakesInk`). The approved 30dp minimum spine was built and then reverted as too big (owner's ruling): spines keep Slim 22, Regular 30, Wide 40, Broad 52, and a finger still gets 48dp through the touch box. **Declined, and left as they are:** a stronger outline for fields and segments, wrapping tab labels at large text, a darker text tier for Foreword's open tab, bookmark shapes per role, and a lighter dimming for disabled controls.
- **Time to act:** an undo's window is six seconds or the person's Android "Time to take action", whichever is longer (`FoldTiming`, adopted by each kit's `DogEar.UndoWindow`), and whatever commits when it closes reads the same window. The dog-ear is drawn at 40dp in a 48dp touch box.
- **Font-scale resilience:** every screen and **every new component** (binder tabs, tables, accordions, picker, flip calendar) must survive Android font scaling at **1.3×** with no clipping; texture fades if it would muddy at scale.
- **Touch targets:** 48dp minimum, strictly (refined controls use a padded hit-area).
- **Texture never muddies text or fine marks** beyond the contrast cap; glyphs stay legible at 16dp.
- **Single owner:** colorblind redundancy is not required on screen; documents keep their non-color cues regardless. **LTR only** (English) — documented assumption; the binder tabs, page-slide, and back-swipe are not mirrored.
- Technical strings are selectable (system long-press); sanctioned ones offer explicit copy.

---

## 18. Future-project defaults

- **New MAUI app / native head:** adopt the shared `Storyworthtelling.Paper` tokens + the material engine, the pinned-header + binder-tab frame, and the pinned bottom action bar.
- **Angular (when it exists):** an SCSS role-token map mirroring these names — deferred until Angular actually lands.
- Every new project references the shared tokens (thin re-export, §19) and ships a leak-guard test from day one.

---

## 19. Token-file registry (leak-guard allowlist) & generation

The palette is generated from **one OKLCH source spec** (roles × tiers × profiles) that emits the C#/XAML tokens, the WCAG contrast table, and the rM2 gray ramp. `Storyworthtelling.Paper` is **the design library**: the UI runtime sources color from it, not from per-app literals.

Only these may contain color hex or type-size literals:

| Project | Token files |
|---|---|
| Shared: Paper | The OKLCH **source spec** (`Storyworthtelling.Paper/PaletteSpec.cs` + `Oklch.cs`) and the generated `PaperColorTokens.cs` it emits (roles × tiers × App/Document profiles + gray ramp) |
| Shared: app identity | `Storyworthtelling.Paper/AppIdentityTokens.cs` — each app's **identity** hue for what a printed page signs with it (a document rule, the app's name in the owner's hand, a tab's cloth). Not the role palette: a role says what something *means*, an identity says *whose* it is, and nothing here may stand in for a role. Held to `Tools/IconStudio/Tokens.cs` — the source, where the hue was chosen — by parity test, because a console application is not something a library can reference |
| Shared: materials | `Storyworthtelling.Paper/MaterialTokens.cs` — the **materials** a drawn piece of furniture is made of: the desk's wood and grain, the shelf's ledge and bronze, the note card and post-it a label lies on, and the manila folder an outline is kept in; the **index card's head rule, body rule and 22 dp pitch** (moved here from Index's own file so Index and Constitution draw one card); and Constitution's **scrapbook materials** (crinkle ground's crease and tick inks, perforation, tape, magazine stock and halftone, notepad leaf, receipt, and the doctor's-chart grid — the Reference mark at 10%), whose departure from §2's one-cream paper is recorded separately (C-3.1.3). Neither a role nor an identity — a role says what something *means*, an identity says *whose* it is, and a plank of wood is neither. It is shared rather than per-app because §19 leaves an adopted MAUI head no token file of its own, and because the second app to draw furniture should find a wood rather than invent one. Two of its combinations are **deliberately** under §17 — muted ink on wood at 1.40:1, cream on bronze at 2.80:1 — which is why every label lies on paper and no bookend is lettered; `MaterialContrastTests` records both so a screen that forgets fails the build |
| Shared: drawing media | `Storyworthtelling.Materials/MaterialStrength.cs` (the paper grain's tokens and every material's approved strength, §2) and `TabGlyphs.cs` (the one glyph set, §10). Numbers and path data rather than colours: a material takes its colour from the role or identity it draws in. `PaperColorTokens.Grain` forwards to it, so the grain is defined once |
| Shared: printed type | `Storyworthtelling.Paper/PaperTypeScale.cs` — the **printed** ladder, in points, derived from the screen ladder by one registered ratio (D30). Not a second scale: a guard multiplies the native sp ladder, read from its own source, and asserts these are the answers |
| Shared: printed type, Dose rung | A registered **Dose** rung of **54 pt** (PC5) in `PaperTypeScale` for the one large figure a dose card prints. It lands with C-2.1.1 (Release C) and is now in code. It is the one **printed-only** rung: a number rather than a screen size times the ratio, because the phone never draws a dose that large. The screen-ladder parity guard names it as its sole exception (`PaperTypeScaleTests.TheDoseIsTheOnlyPrintedOnlyRung`), so a second printed-only rung is a decision, not a diff. No composer names 54; Constitution's document painters take the rung |
| Shared: MAUI kit | `Storyworthtelling.Maui/Resources/Styles/Paper.xaml` — the role table and component styles for the MAUI heads, the counterpart of `Codex.Ui.Android`'s `PaperUi`/`PaperTheme`. Checked against `PaperColorTokens` **by reflection**, not against a second typed copy |
| Per-app | `*/Design/DesignTokens.cs` — **thin re-exports** of the shared tokens (still leak-guard-scanned); the MAUI heads (Foreword, Folio, Index) have adopted the kit above, carry no `DesignTokens.xaml` and no palette, and are scanned for hexes everywhere |
| Tools | `Tools/IconStudio/Tokens.cs` (kept in parity by test) |
| Fonts | `/Fonts` — Source Serif 4 (incl. **Black**), Source Sans 3, Cascadia Code, **Italianno** (all OFL). All eight are embedded in `Storyworthtelling.Paper` for the Skia renderers, held by a guard: a face the printing library cannot load is not an error — Skia substitutes one and says nothing, and the page is already printed by the time anyone looks |
| Branding | `/Branding/owner.png` (owner-supplied) |

**Tests (build-failing):** the **contrast** table (all role×tier×profile ≥ AA vs the worst textured/washed pixel); **screen↔document role parity** (every role resolves in both profiles); **generated↔committed parity** (a fresh generator run equals the committed tokens); the **material-legibility** cap; and C#↔XAML parity. A change to this bible is a change to the source spec and the tests, in the same commit.

**Printed type is the screen ladder times one ratio (D30), never its own scale.** The sheets used to choose a size at each call site — 8, 9, 10, 11, 12, 16, 20 and 22 points scattered through the composers, none derived from anything. That is a second, unregistered ladder with the same disease as a second copy of the palette: nothing compares it to the system it belongs to. The ratio is **0.75** — print type runs smaller than screen type for the same apparent size, and three quarters is both the conventional figure and the one that lands the body role on the 12pt the sheets had already reached by eye, so the derived ladder agrees with the best of the literals rather than overruling all of them. Re-fitting is expected to move pages: it moved one, the calendar timeline, whose event strips were fixed at heights chosen for an 8pt face and would have clipped every title silently at 9.75. Strip heights are now measured from the font.

**A private copy of the palette per app was how the MAUI side drifted, and the drift was invisible.** Each MAUI head kept its own `DesignTokens.xaml` and its own leak-guard test holding a *second* hand-typed copy of the same values to check it against, so both could be wrong in the same way — and were: the accent was still the retired terracotta long after §4 retired it, Display drew in Semibold where §4 gives every screen header Serif **Black**, the Label role took the full ink, and the owner's voice had no style anywhere. Nothing failed, because nothing compared either copy to the generated source. The kit's guards therefore check the palette against `PaperColorTokens` by reflection and the type ladder against the native tokens' own source file; a typed expected value is the failure mode, not the test.

**The per-app identity ladders are the exception, and are covered differently.** They are hand-committed rather than emitted by `PaletteSpec`, so generated↔committed parity does not reach them — which is how §3's account of Score's hue drifted from the hex it describes without anything failing. The compensating control is the **hue-separation guard** (§3): every committed identity tier is read back through `Oklch.FromHex` and measured against `PaletteSpec.RoleWheel`, so a ladder that crowds a role, or a role that moves onto a ladder, fails the build. Bringing the ladders under the generator proper is open work.

---

## 20. Governance

Every real screen, icon, chart, and cover is **mocked up, shown, adjusted, and approved** before it is built (the §03 gate). Approving this bible locks the **vocabulary** — materials, color, controls, patterns — not the individual screens. Each existing app adopts the kit during **its own rebrand phase**, with its cover art and identity hue, so apps never half-change; **Flyleaf (P5)** is the pilot that proves the kit before the rest. The onboarding-guide artifacts are refreshed at each phase boundary.
