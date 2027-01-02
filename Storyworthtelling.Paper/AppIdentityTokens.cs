using SkiaSharp;

namespace Storyworthtelling.Paper;

/// <summary>
/// Each app's identity hue, for the things a <b>printed page</b> signs with it: the rule under a
/// document's header, the app's name in the owner's hand, a section tab's cloth.
///
/// <para>A registered token file (DESIGN.md §16). It exists because the identity hues were declared
/// in <c>Tools/IconStudio/Tokens.cs</c> — which is registered, and is the right place for them,
/// because that console is what paints every icon — and a console application is not something an
/// Infrastructure assembly can reference. Rather than copy three hexes into a composer, where the
/// leak guard would rightly stop them, they are declared here and a parity test holds the two files
/// to the same values.</para>
///
/// <para>These are <b>not</b> the role palette. A role says what something means; an identity says
/// whose it is. Nothing here may stand in for Action, Caution or any other role — Foreword's
/// sunrise sits 30° clear of the nearest chromatic role precisely so the two are never confused.</para>
/// </summary>
public static class AppIdentityTokens
{
    // Foreword: sunrise, OKLCH hue 47°, locked at gate 3. The fill tier is the cloth an inactive
    // binder tab is cut from (§9) — the one tier a SCREEN needs, which is why it arrived later than
    // the three the printed page uses.
    public const string ForewordFillHex = "#E8B99A";
    public const string ForewordGroundHex = "#DFA277";
    public const string ForewordSunriseHex = "#CA662D";
    public const string ForewordDeepHex = "#6E3512";


    // Folio: olive, OKLCH hue 107°, locked at gate 3. Committed at the CENTRE of the 105–109 window
    // rather than at the art's own 105.4°, which clears the caution ochre by only 20.4°: a re-crop or
    // a regenerated source would drift a measured value under §3's 20° binding and break the build
    // with nothing visibly different. By gate 3 the wheel had four gaps left, two too narrow to use —
    // this is the only window Folio fits.
    public const string FolioFillHex = "#C1C197";
    public const string FolioGroundHex = "#919059";
    public const string FolioMarkHex = "#6B681E";
    public const string FolioTextHex = "#575410";
    public const string FolioDeepHex = "#3B3902";

    // The binding, and deliberately NOT the identity: §12 does not require a cloth to match the
    // identity hue, and this red sits about 3° from the problem rose — fine for a binding, and
    // disqualifying for an identity token. IdentityLadderTests reads the ladder, never this.
    public const string FolioClothHex = "#B32738";

    // Pulp: amber, OKLCH hue 70°, mark chroma 0.095, on the suite's shared lightness ladder (D275,
    // superseding D202's marigold 63°, which sat 16.3° from Foreword's sunrise). ≥22.4° from Foreword,
    // ≥28.7° from Flyleaf's mark, and 14.3° from the caution ochre — a recorded departure, inert because
    // Pulp draws no Caution on its own pages. Amber text tiers have to be browns to carry text on paper,
    // so the bright amber lives on the cloth: a light binding with the rule, flourishes and title in
    // ink (6.72:1).
    public const string PulpFillHex = "#CCB8A2";
    public const string PulpGroundHex = "#BCA080";
    public const string PulpMarkHex = "#835618";
    public const string PulpTextHex = "#684414";
    public const string PulpDeepHex = "#493113";
    public const string PulpClothHex = "#F7AC4D";

    // Constitution: cerulean, OKLCH hue 230°, sampled from the binding cloth (Post's route). A light
    // binding (the ground tier) with the rule, flourishes and title in ink. The Document profile gets
    // the muted cerulean alone: a header rule that nothing on the page depends on seeing.
    public const string ConstitutionFillHex = "#A4C1D0";
    public const string ConstitutionGroundHex = "#82ACC1";
    public const string ConstitutionMarkHex = "#1B6A89";
    public const string ConstitutionTextHex = "#15546E";
    public const string ConstitutionDeepHex = "#143B4C";
    public const string ConstitutionClothHex = "#82ACC1";
    public const string ConstitutionDocumentHex = "#476F83";

    // Binding, the home app: wine, OKLCH hue 351.5°, on a gold cloth.
    public const string BindingFillHex = "#D6B2C1";
    public const string BindingGroundHex = "#BF8EA3";
    public const string BindingMarkHex = "#844161";
    public const string BindingTextHex = "#6B314D";
    public const string BindingDeepHex = "#461F31";
    public const string BindingClothHex = "#D2A647";

    // Index: identity green, OKLCH hue 129° (DESIGN.md §3's one departure: it sits on the Positive role's hue, so no Index
    // page draws Positive). The same five tiers as Tools/IconStudio's IndexFillHex.. ladder; the shared tablet frame
    // signs Index's pages with the mark and cuts its tab from the ground.
    public const string IndexFillHex = "#B6C3A9";
    public const string IndexGroundHex = "#839372";
    public const string IndexMarkHex = "#596C45";
    public const string IndexTextHex = "#475735";
    public const string IndexDeepHex = "#2F3C21";

    // Score: teal-slate. The three tiers a printed page is signed with, the same as Tools/IconStudio's.
    public const string ScoreGroundHex = "#93ABA5";
    public const string ScoreMarkHex = "#436A61";
    public const string ScoreDeepHex = "#263B36";

    // Plate: magenta. Likewise.
    public const string PlateGroundHex = "#B69BB6";
    public const string PlateMarkHex = "#7A4F7B";
    public const string PlateDeepHex = "#442D44";

    public static SKColor PlateGround { get; } = SKColor.Parse(PlateGroundHex);
    public static SKColor PlateMark { get; } = SKColor.Parse(PlateMarkHex);
    public static SKColor PlateDeep { get; } = SKColor.Parse(PlateDeepHex);

    public static SKColor ScoreGround { get; } = SKColor.Parse(ScoreGroundHex);
    public static SKColor ScoreMark { get; } = SKColor.Parse(ScoreMarkHex);
    public static SKColor ScoreDeep { get; } = SKColor.Parse(ScoreDeepHex);

    public static SKColor IndexFill { get; } = SKColor.Parse(IndexFillHex);
    public static SKColor IndexGround { get; } = SKColor.Parse(IndexGroundHex);
    public static SKColor IndexMark { get; } = SKColor.Parse(IndexMarkHex);
    public static SKColor IndexText { get; } = SKColor.Parse(IndexTextHex);
    public static SKColor IndexDeep { get; } = SKColor.Parse(IndexDeepHex);

    public static SKColor ForewordFill { get; } = SKColor.Parse(ForewordFillHex);
    public static SKColor ForewordGround { get; } = SKColor.Parse(ForewordGroundHex);
    public static SKColor ForewordSunrise { get; } = SKColor.Parse(ForewordSunriseHex);
    public static SKColor ForewordDeep { get; } = SKColor.Parse(ForewordDeepHex);

    public static SKColor FolioFill { get; } = SKColor.Parse(FolioFillHex);
    public static SKColor FolioGround { get; } = SKColor.Parse(FolioGroundHex);
    public static SKColor FolioMark { get; } = SKColor.Parse(FolioMarkHex);
    public static SKColor FolioText { get; } = SKColor.Parse(FolioTextHex);
    public static SKColor FolioDeep { get; } = SKColor.Parse(FolioDeepHex);
    public static SKColor FolioCloth { get; } = SKColor.Parse(FolioClothHex);

    public static SKColor PulpFill { get; } = SKColor.Parse(PulpFillHex);
    public static SKColor PulpGround { get; } = SKColor.Parse(PulpGroundHex);
    public static SKColor PulpMark { get; } = SKColor.Parse(PulpMarkHex);
    public static SKColor PulpText { get; } = SKColor.Parse(PulpTextHex);
    public static SKColor PulpDeep { get; } = SKColor.Parse(PulpDeepHex);
    public static SKColor PulpCloth { get; } = SKColor.Parse(PulpClothHex);

    public static SKColor ConstitutionFill { get; } = SKColor.Parse(ConstitutionFillHex);
    public static SKColor ConstitutionGround { get; } = SKColor.Parse(ConstitutionGroundHex);
    public static SKColor ConstitutionMark { get; } = SKColor.Parse(ConstitutionMarkHex);
    public static SKColor ConstitutionText { get; } = SKColor.Parse(ConstitutionTextHex);
    public static SKColor ConstitutionDeep { get; } = SKColor.Parse(ConstitutionDeepHex);
    public static SKColor ConstitutionCloth { get; } = SKColor.Parse(ConstitutionClothHex);
    public static SKColor ConstitutionDocument { get; } = SKColor.Parse(ConstitutionDocumentHex);

    public static SKColor BindingFill { get; } = SKColor.Parse(BindingFillHex);
    public static SKColor BindingGround { get; } = SKColor.Parse(BindingGroundHex);
    public static SKColor BindingMark { get; } = SKColor.Parse(BindingMarkHex);
    public static SKColor BindingText { get; } = SKColor.Parse(BindingTextHex);
    public static SKColor BindingDeep { get; } = SKColor.Parse(BindingDeepHex);
    public static SKColor BindingCloth { get; } = SKColor.Parse(BindingClothHex);
}
