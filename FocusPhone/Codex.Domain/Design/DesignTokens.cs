using Storyworthtelling.Folds;
namespace Codex.Domain.Design;

/// <summary>
/// The Paper &amp; Ink design tokens (P4 role model), mirroring DESIGN.md at the
/// repository root. This is the only place in Codex (besides the Ui.Android
/// resource files kept in parity by tests) where color and type-size literals may
/// appear. The neutral + role values re-export Storyworthtelling.Paper's generated
/// PaperColorTokens; PaperReExportParityTests asserts they stay in lockstep, so
/// Paper remains the single source of truth without the pure Domain taking a
/// runtime reference on its Skia-carrying assembly. Terracotta is retired — the app
/// accent is now the Action role (pine).
/// </summary>
public static class DesignTokens
{
    // ---- Neutrals & the two inks ----
    public const string Paper = "#FAF8F2";
    public const string PaperBright = "#FFFFFF";
    public const string PaperDeep = "#F1EBDD";
    public const string PaperShade = "#E9E1CF";
    public const string Hairline = "#E3DCC9";
    public const string Ink = "#33322B";
    public const string InkSoft = "#6B6759";
    public const string InkMuted = "#8A8578";
    public const string InkBlue = "#2C3E5E"; // "the pen": signatures, editorial marks, the owner's voice

    // The app accent is the Action role (pine); terracotta is retired. Accent is the
    // mark tier (buttons, marker underlines, active/selected); AccentDeep is the deep
    // tier (pressed fill / accent text at any size). PaperBright text on Accent clears AA.
    public const string Accent = ActionMark;
    public const string AccentDeep = ActionDeep;

    // ---- P4 role model (App profile) — re-exported from PaperColorTokens ----
    // Each role carries fill (T2) · mark (T3) · text (T4) · deep (T5).
    public const string ActionFill = "#A5C8AD"; public const string ActionMark = "#38734A"; public const string ActionText = "#295E3A"; public const string ActionDeep = "#174025";
    public const string PositiveFill = "#B1C69A"; public const string PositiveMark = "#517025"; public const string PositiveText = "#405B18"; public const string PositiveDeep = "#293E08";
    public const string ResolvedFill = "#C0BDB9"; public const string ResolvedMark = "#68645E"; public const string ResolvedText = "#54514B"; public const string ResolvedDeep = "#393632";
    public const string ReferenceFill = "#AEC0D5"; public const string ReferenceMark = "#4C6787"; public const string ReferenceText = "#3B536F"; public const string ReferenceDeep = "#26384E";
    public const string CautionFill = "#D0BB91"; public const string CautionMark = "#805F00"; public const string CautionText = "#694C00"; public const string CautionDeep = "#493200";
    public const string ProblemFill = "#E8ACAD"; public const string ProblemMark = "#9E434B"; public const string ProblemText = "#82333B"; public const string ProblemDeep = "#5C1F26";
    public const string ProgressFill = "#9BC7CD"; public const string ProgressMark = "#18717C"; public const string ProgressText = "#085C65"; public const string ProgressDeep = "#003F46";

    /// <summary>
    /// Per-app signature hues (DESIGN.md §3 identity set), kept separate from the
    /// semantic roles so a tab or accent never reads as "caution". Each app's hue is
    /// sampled from its painted cover during its own phase, which is why these are
    /// nested by app rather than pooled: a second app getting an identity is exactly
    /// what makes a bare "Identity.Mark" ambiguous.
    /// </summary>
    public static class Identity
    {
        /// <summary>
        /// Flyleaf — warm study amber. PROVISIONAL: three tiers rather than the role
        /// model's five, pending a resample from the painted cover.
        /// </summary>
        public static class Flyleaf
        {
            public const string Warm = "#C9803A";
            public const string Mark = "#B4552F";
            public const string Deep = "#8A4A22";
        }

        /// <summary>
        /// Score — teal-slate, sampled from the ribbon cover and laddered into the
        /// role model's five tiers.
        ///
        /// The hue was nudged off the as-painted one by ROTATING the painting rather
        /// than re-prompting it, so the paper texture and pigment blooms are exactly as
        /// painted and only the hue moved. That shift is load-bearing: as painted it sat
        /// too close to the in-progress status teal for a set whose whole job is to not
        /// read as a status.
        ///
        /// What SHIPPED, measured back out of Mark through Oklch.FromHex, is 178 degrees
        /// — 29 clear of the in-progress teal at 207. Earlier revisions of this comment
        /// said the move was 174 to 165 for 21 degrees of separation; DESIGN.md §3
        /// records that none of those three figures matches the committed ladder or the
        /// role wheel. The outcome was always sound; the narrative was not.
        /// </summary>
        public static class Score
        {
            public const string Fill = "#AFC0BC";
            public const string Ground = "#93ABA5";
            public const string Mark = "#436A61";
            public const string Text = "#35544D";
            public const string Deep = "#263B36";
        }

        /// <summary>
        /// Post — deep indigo, sampled from the cover's BINDING rather than its
        /// painting, and laddered into the role model's five tiers.
        ///
        /// Sampling the binding is a departure from the usual route, taken because the
        /// subject is intrinsically warm: the mailbox painting samples near 65 degrees,
        /// which is 14 from the resolved gray and 24 from Flyleaf's amber — an identity
        /// that would both read as a status and look like the launcher on the shelf.
        /// §12 already allows a binding to contrast the art it wraps, so the cloth is
        /// what was sampled. At 285 degrees the nearest role is the slate-blue
        /// reference, a comfortable 32 away.
        ///
        /// Lightnesses match Score's ladder exactly; chroma is roughly doubled, which
        /// is what lets an indigo hold its own against a teal-slate on the same shelf.
        /// </summary>
        public static class Post
        {
            public const string Fill = "#B9B9D4";
            public const string Ground = "#A1A1C7";
            public const string Mark = "#5C5894";
            public const string Text = "#494676";
            public const string Deep = "#333252";
        }

        /// <summary>
        /// Plate — magenta, and the only identity in the suite that the app's own art
        /// picked unprompted.
        ///
        /// Twelve cover studies were generated from their subjects with no colour named
        /// in any prompt. Eleven landed between 47 and 102 degrees, the warm band the
        /// caution ochre and Flyleaf's amber already occupy, because photography is
        /// sepia however you render it. The twelfth was the same lens-and-tree subject
        /// as the chosen cover, regenerated under identical wording, and it measured
        /// 326.5 — free wheel space — because its coating flare came out magenta where
        /// the chosen cover's dust is warm. So this is sampled from Plate's own art and
        /// needs no departure from §3's route; Post's remains the only one.
        ///
        /// Lightnesses match Score's and Post's ladder exactly; peak chroma is 0.085,
        /// between Score's muted 0.047 and Post's vivid 0.095.
        ///
        /// The BINDING is the light Ground tier with the framing inverted to ink, not
        /// Post's deep cloth with cream: §12 warns that a binding harmonising with its
        /// art makes the book hardest to pick out of the row, and Plate's cover art is a
        /// near-black lens. That is Score's construction, chosen for Score's reason.
        /// </summary>
        public static class Plate
        {
            public const string Fill = "#C8B5C8";
            public const string Ground = "#B69BB6";
            public const string Mark = "#7A4F7B";
            public const string Text = "#613F62";
            public const string Deep = "#442D44";
        }

        /// <summary>
        /// Index — the bookplate green (OKLCH 129 degrees), of which Flyleaf's shelf needs only
        /// the BINDING: the identity hue deepened rather than a separately chosen colour. The
        /// full ladder lives with Index (and in IconStudio's Tokens.cs, which this cloth is
        /// held identical to by a source-level parity guard).
        ///
        /// Index's hue is the Positive role's by recorded departure (DESIGN.md §3), so none of
        /// its tiers belongs in the identity-versus-role separation theory, and none is added
        /// here beyond the cloth.
        /// </summary>
        public static class Index
        {
            public const string Cloth = "#4E5F3A";
        }

        /// <summary>
        /// Foreword — sunrise, OKLCH 47 degrees (P9). Flyleaf's shelf needs its BINDING: the light
        /// ground tier, so the plate's marks invert to ink (Score's and Plate's construction).
        /// Held identical to Storyworthtelling.Paper's AppIdentityTokens by a source-level parity
        /// guard. Foreword had no chosen binding until P12 (D277): it fell through to the hash onto
        /// the Problem role's deep tier, a maroon-brown the owner noticed on the shelf.
        /// </summary>
        public static class Foreword
        {
            public const string Fill = "#E8B99A";
            public const string Ground = "#DFA277";
            public const string Mark = "#CA662D";
        }

        /// <summary>
        /// Folio — only the BINDING is needed here: the deep red cloth registered with its olive
        /// ladder in IconStudio's Tokens.cs (FolioClothHex), deliberately not the olive itself.
        /// Bound on the shelf from P12 (D277); before that Folio hashed onto a slate.
        /// </summary>
        public static class Folio
        {
            public const string Cloth = "#B32738";
        }

        /// <summary>
        /// Pulp — amber, OKLCH 70 degrees (D275, superseding D202's marigold 63), chosen rather
        /// than sampled, on the suite's shared lightness ladder with a mark chroma of 0.095.
        ///
        /// The marigold was found 16.3 degrees from Foreword's sunrise (47) by the app-to-app
        /// guard, and no yellow-orange clears both Foreword (needs at least 67) and the caution
        /// ochre (needs at most 65). Amber clears Foreword by at least 22.4 and Flyleaf's mark by
        /// at least 28.7, and sits 14.3 from Caution: a RECORDED departure from §3's floor, like
        /// Index's against Positive, made inert by the rule that Pulp draws no Caution on its own
        /// pages. An amber cannot carry text on paper at its own brightness, so the text-bearing
        /// tiers are browns of that hue and the bright amber lives on the CLOTH alone — a light
        /// binding with the rule, flourishes and title in ink (6.72:1), which is Score's and
        /// Plate's construction.
        ///
        /// The full ladder is here rather than only the cloth (as Index's is) because Pulp is a
        /// cover-out sibling on Flyleaf's shelf and its screens take the ladder too; IconStudio's
        /// Tokens.cs holds the same six values, checked by DesignTokensTests.
        /// </summary>
        public static class Pulp
        {
            public const string Fill = "#CCB8A2";
            public const string Ground = "#BCA080";
            public const string Mark = "#835618";
            public const string Text = "#684414";
            public const string Deep = "#493113";
            public const string Cloth = "#F7AC4D";
        }

        /// <summary>
        /// Constitution — cerulean, OKLCH 230 degrees, taken from the binding cloth (Post's
        /// route) because the poster cover's own sky has no usable hue. 230 is the centre of one
        /// of the two windows left on the wheel that clear every role and every sibling by 20
        /// degrees, so no departure is recorded. The binding is the LIGHT ground tier with the
        /// rule, flourishes and title in ink (Score's and Pulp's construction), so Cloth is the
        /// Ground. Held identical to Tools/IconStudio/Tokens.cs and
        /// Storyworthtelling.Paper/AppIdentityTokens.cs by TokenParityTests.
        /// </summary>
        public static class Constitution
        {
            public const string Fill = "#A4C1D0";
            public const string Ground = "#82ACC1";
            public const string Mark = "#1B6A89";
            public const string Text = "#15546E";
            public const string Deep = "#143B4C";
            public const string Cloth = "#82ACC1";
        }

        /// <summary>
        /// Binding, the home app: wine, OKLCH 351.5 degrees, the last window on the wheel that clears every role and every
        /// sibling by 20 degrees, so no departure is recorded. The cloth is gold (owner's choice), a light binding with the
        /// rule, flourishes and title in ink; it contrasts the painting it wraps rather than matching the identity. Held
        /// identical to Tools/IconStudio/Tokens.cs and Storyworthtelling.Paper/AppIdentityTokens.cs by TokenParityTests.
        /// </summary>
        public static class Binding
        {
            public const string Fill = "#D6B2C1";
            public const string Ground = "#BF8EA3";
            public const string Mark = "#844161";
            public const string Text = "#6B314D";
            public const string Deep = "#461F31";
            public const string Cloth = "#D2A647";
        }
    }

    // ---- Binder-tab cloths for apps that choose theirs by colour (DESIGN.md §9, D84) ----
    /// <summary>
    /// Per-area binder-tab cloths for an app whose owner chose them by colour rather than from
    /// the semantic roles. Each inactive tab is cut from a deep cloth with paper lettering (D45);
    /// the cloths may share a hue with each other or with a role (D84), because a tab is a divider,
    /// not a state. Today is the app's identity (its Deep tier) and Settings is the neutral grey.
    /// </summary>
    public static class AreaCloths
    {
        /// <summary>Constitution's five tabs (book p.11, strip B; D40, D45).</summary>
        public static class Constitution
        {
            public const string Today = "#143B4C";
            public const string Workouts = "#9E434B";
            public const string Meals = "#383E44";
            public const string Body = "#38734A";
            public const string Settings = "#C0BDB9";
        }
    }

    /// <summary>
    /// Realistic-shelf material tones for the Flyleaf home + tray only — the scoped
    /// DESIGN.md §1/§5 exception. These are imagery (a Skia-rendered bookcase), not tokened
    /// UI text; they live here so no raw literal leaks the guard. PROVISIONAL pending the
    /// on-device render.
    /// </summary>
    public static class Shelf
    {
        public const string Walnut = "#6B4A2E";
        public const string WalnutDeep = "#3A2312";
        public const string WalnutLight = "#9A6437";
        public const string Firelight = "#EFB877";
        public const string Bronze = "#7C6A3E";
        public const string BronzeDeep = "#4A3E22";

        /// <summary>The painted mantel clock's hands: blued steel, drawn live over its blank dial.</summary>
        public const string ClockHand = "#1C2636";
    }

    /// <summary>
    /// Post's stationery on the desk (the owner's approved Mailbox, Phase 2 design): each piece's paper and its edge.
    /// The note card and the band's tape are the shared material tones (<c>Storyworthtelling.Paper.MaterialTokens</c>);
    /// manila and kraft are new. The desk under them is the owner's drawn wood, with a flat fallback here.
    /// </summary>
    /// <summary>
    /// Score's notebook (the owner's approved mock-up, Dec 2026): every page is score paper, and a cover is a clipping
    /// taped on a little askew. The staves are the hairline ink at a light touch; the tape is a strip of pale gummed paper.
    /// </summary>
    public static class Notebook
    {
        /// <summary>The staves' ink: the hairline drawn a little darker, at a light touch.</summary>
        public const string StaveInk = "#4A473E";
        public const byte StaveAlpha = 56;

        public const string Tape = "#F0E6C4";
        public const byte TapeAlpha = 200;
        public const string TapeEdge = "#8A8578";
        public const byte TapeEdgeAlpha = 51;

        /// <summary>Where the first stave's top line sits below the top of the page.</summary>
        public const int StaveTopDp = 30;

        /// <summary>The gap between two lines of one stave.</summary>
        public const int StaveLineGapDp = 8;

        /// <summary>From one stave's top line to the next stave's.</summary>
        public const int StavePeriodDp = 88;

        /// <summary>A clipping is never laid square, nor turned so far it reads as dropped.</summary>
        public const float ClippingTiltMinDegrees = 0.8f;
        public const float ClippingTiltMaxDegrees = 2.5f;

        public const int TapeWidthDp = 48;
        public const int TapeHeightDp = 15;

        /// <summary>Playing's cover, as big as the page allows beside the binder strip.</summary>
        public const int CoverDp = 264;

        /// <summary>An up-next clipping.</summary>
        public const int UpNextDp = 74;
    }

    /// <summary>
    /// Binding's post-its, one color for each type of thing (the owner's approved screens 2 to 4): lights and plugs yellow, sound
    /// and screens blue, appliances and the bed apricot, heating pink, alarms green, the door lilac, anything else plain.
    /// </summary>
    public static class ThingNotes
    {
        public const string Light = "#FFF0A3";
        public const string Sound = "#C4E1F4";
        public const string Appliance = "#FBD7B2";
        public const string Heating = "#F8CBD1";
        public const string Safety = "#CDE9C3";
        public const string Door = "#E1D5F1";
        public const string Plain = "#FFFEF8";

        public const int NoteRadiusDp = 2;
        public const int NoteDrawingDp = 48;
        public const int NoteLiftDp = 3;

        /// <summary>A note is stuck on by hand, so it is never quite square; neighbors lean opposite ways.</summary>
        public const float TiltDegrees = 0.35f;
    }

    public static class Stationery
    {
        public const string Card = "#FFFEF8";
        public const string CardEdge = "#D9D0BC";
        public const string Manila = "#F0E0BC";
        public const string ManilaEdge = "#CDB27A";
        public const string Kraft = "#DFC59D";
        public const string KraftEdge = "#BFA071";
        /// <summary>The twine round a bundle (owner's approved mock-up, Dec 2026): a brown string, its lighter ply over it.</summary>
        public const string Twine = "#8C6A3F";
        public const string TwinePly = "#C9A877";
        public const string Desk = "#CE9457";

        /// <summary>The owner's own postcard in a correspondence: the card tinted a breath of Post's indigo.</summary>
        public const string Sent = "#EEEDF6";

        /// <summary>A piece's corner: paper is nearly square.</summary>
        public const int RadiusDp = 2;

        /// <summary>How far an older piece behind the top one is turned, in degrees, alternating either way.</summary>
        public const float CornerTurnDegrees = 2f;

        /// <summary>The postmark's ink: Post's mark at a little under half strength, so it stamps without shouting.</summary>
        public const byte PostmarkAlpha = 115;

        public const int PostmarkWidthDp = 40;
        public const int PostmarkHeightDp = 28;
        public const int AvatarDp = 40;
        public const int KindMarkDp = 16;

        /// <summary>A bundle's return address, kept small so a name fits (owner's ruling on the twine mock-up).</summary>
        public const int ReturnAvatarDp = 20;
        public const int ReturnMarkDp = 12;
        public const int ReturnPostmarkWidthDp = 32;
        public const int ReturnPostmarkHeightDp = 22;

        /// <summary>The twine: the gap it runs through under the return address, and the string's width.</summary>
        public const int TwineGapDp = 24;
        public const float TwineLineDp = 2.2f;

        /// <summary>How far a piece stops short of the far side of the desk, so the two sides of a correspondence read apart.</summary>
        public const int PieceInsetDp = 48;

        /// <summary>The width of a letter's labels (To, Cc, Subject), so what they hold lines up beside them (board 11).</summary>
        public const int LetterLabelDp = 72;

        /// <summary>How far Filed's stamp is turned on its piece, in degrees: struck by hand, a little askew.</summary>
        public const float FiledStampTurnDegrees = -4f;

        /// <summary>A picture postcard's picture half: its height.</summary>
        public const int PictureHeightDp = 120;
    }

    /// <summary>
    /// Type scale in Android scaled pixels (sp), per DESIGN.md §4's reworked scale —
    /// bigger, with more contrast at the top. Display is Serif <b>Black</b> and is the
    /// largest thing on a screen; Countdown and CoverTitle sit outside the reading
    /// ladder as single-purpose sizes.
    /// </summary>
    public static class TypeSp
    {
        public const float CoverTitle = 72f;
        public const float Display = 44f;
        public const float Countdown = 40f;
        public const float Title = 28f;
        public const float Voice = 34f; // Italianno runs small; owner asked for it larger (W10)
        public const float Heading = 18f;
        public const float Body = 16f;
        public const float Secondary = 14f;
        public const float Label = 13f;
        public const float Mono = 14f;
    }

    /// <summary>Spacing scale in dp; every padding and margin is one of these.</summary>
    public static class Space
    {
        public const int X1 = 4;
        public const int X2 = 8;
        public const int X3 = 12;
        public const int X4 = 16;
        public const int X6 = 24;
        public const int X8 = 32;
        public const int X12 = 48;
        public const int X16 = 64;
        public const int X24 = 96;
    }

    public static class Shape
    {
        public const int RadiusInput = 12;
        public const int RadiusButton = 12;

        /// <summary>A button's padding, DESIGN.md §7's 18×11 (owner's ruling, audit W8; the kits drew 16×12).</summary>
        public const int ButtonPaddingX = 18;
        public const int ButtonPaddingY = 11;

        /// <summary>The pinned bar's padding (§7), one pair for every app (audit W8.3: four paddings were drawn).</summary>
        public const int BarPaddingX = Space.X6;
        public const int BarPaddingY = Space.X3;

        /// <summary>§9's binder-tab glyph: 26dp above a horizontal label.</summary>
        public const int TabGlyphDp = 26;
        public const int RadiusCard = 12;
        public const int HairlineDp = 1;
        public const int WarningRuleDp = 3;
        public const int ListRowMinHeightDp = 56;

        /// <summary>
        /// The checkbox's drawn size (DESIGN.md §7). Small on purpose — §7 says
        /// refined controls keep a small visual and borrow a ≥48dp hit-area, which
        /// here is the 56dp list row it sits in.
        /// </summary>
        public const int CheckboxDp = 20;
        public const int TouchTargetDp = 48;
        public const int ScreenEdgeDp = Space.X6;
    }

    /// <summary>
    /// The translucency the palette carries instead of committing to a hex
    /// (DESIGN.md §3): the wash tier is a role's Mark hue drawn at this alpha, and
    /// it is what §8's Selected state paints behind full-strength ink.
    ///
    /// Byte-typed on purpose. Every consumer builds a colour from it, and Android's
    /// Color has both a (byte,byte,byte,byte) and an (int,int,int,int) constructor
    /// — an int here makes the call ambiguous at every site.
    /// </summary>
    public static class Alpha
    {
        public const byte Wash = 77;   // ~30%

        /// <summary>
        /// §8 Disabled: desaturate and dim to ~45%, never silently removed. A
        /// fraction rather than a byte because this one is set on a whole view
        /// (View.Alpha) rather than mixed into a colour.
        /// </summary>
        public const float DisabledOpacity = 0.45f;
    }

    /// <summary>Calm functional motion: two durations, decelerate curves, no haptics.</summary>
    public static class Motion
    {
        public const int QuickMs = 150;
        public const int StandardMs = 200;

        /// <summary>The ink-spread on hero moments and overlays only: a paper card's haze, the cover handing over (DESIGN.md §6–§7).</summary>
        public const int InkMs = 320;

        /// <summary>How long Flyleaf's cover waits for its voiced hello before handing over without one.</summary>
        public const int CoverHelloWaitMs = 2500;

        /// <summary>The beat the cover holds a hello so it can be read.</summary>
        public const int CoverReadBeatMs = 1400;

        /// <summary>The cover's beat when there is no hello to read.</summary>
        public const int CoverBeatMs = 700;

        public const int UndoWindowMs = Storyworthtelling.Folds.FoldTiming.UndoWindowMs;
        public const int CutoverCountdownSeconds = 10;
    }

    /// <summary>Paper grain: deterministic seeded ink noise (DESIGN.md §6).</summary>
    public static class Grain
    {
        public const int TileSize = 256;
        public const int Alpha = 32;         // of 255 — ~12.5% ink
        public const int Density = 6;        // ~1 in Density pixels carries grain
        public const uint Seed = 1913;
    }

    /// <summary>
    /// Font asset paths as packaged by Codex.Ui.Android, whose csproj globs
    /// <c>Fonts/*.ttf</c> — so every face here already ships in every APK.
    /// <b>Black</b> anchors the reworked Display size and <b>Script</b> (Italianno) is
    /// the calligraphy hand DESIGN.md §4 reserves for the owner's voice; both were
    /// being packaged and never declared, so neither could be used.
    /// </summary>
    public static class FontAssets
    {
        public const string SerifRegular = "fonts/SourceSerif4-Regular.ttf";
        public const string SerifSemibold = "fonts/SourceSerif4-Semibold.ttf";
        public const string SerifBlack = "fonts/SourceSerif4-Black.ttf";
        public const string SerifItalic = "fonts/SourceSerif4-Italic.ttf";
        public const string SansRegular = "fonts/SourceSans3-Regular.ttf";
        public const string SansSemibold = "fonts/SourceSans3-Semibold.ttf";
        public const string Mono = "fonts/CascadiaCode-Regular.ttf";
        public const string Script = "fonts/Italianno-Regular.ttf";
    }
}
