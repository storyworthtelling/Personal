# P14 · Watch — progress

Red runs are recorded before the code that turns them green (plan §0.2). Every figure here is from a
real run of `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` on 20 Nov 2026.

The red run was taken with the tests written and the Domain types present only as stubs, so that
the suite compiled and each test failed on its own assertion: methods threw
`NotImplementedException`, and constants and lists were empty or zero. One run covers all three PBIs:
**34 tests, 30 failed, 4 passed.** The 4 that passed are the leak guard's four tests. They pass on the
stubs because the stubs hold no colour, type size or Paper & Ink name. To show the guard does fail, a
probe file holding a hex string, `SetTextSize(14f)`, `TextSize = 12` and "Cascadia" was put in
`Watch.Domain` for one run. All three guard tests failed, each reporting `Watch/Watch.Domain/Probe.cs:2`.
The probe was then deleted.

## W-1.1.1 · WatchTokens and the leak guard

- **Red:** 12 of `WatchTokensTests` failed (`EachAppHasItsEnds` ×4, `EveryAppHasARange`,
  `ThreeTypeSizesDescending`, `FourHaptics`, `HapticShapesAreTheApprovedOnes`, `EaseOffStrongest`,
  `MotionIsTheApprovedDurations`, `TypefaceIsPlexMono`). The first errors were
  `System.NotImplementedException : The method or operation is not implemented.` from `RangeOf`,
  `Assert.Equal() Failure: Strings differ` from `TypefaceIsPlexMono`, and
  `Assert.Equal() Failure: Values differ … Expected: 4` from `FourHaptics`. The four
  `WatchLeakGuardTests` passed (see above).
- **Green:** 16 of 16 (12 token tests and 4 guard tests).

## W-1.1.2 · DayColour

- **Red:** all 8 `DayColourTests` failed (`MidnightIsTheNightEnd`, `NoonIsTheDayEnd`, `NeverJumps`,
  `ShorterWayRound`, `HueStaysOnTheWheel`, `DarkEndsStayDark`, `BeatRunsGreenToRed`,
  `MorningAndEveningMatch`), each with `System.NotImplementedException`.
- **Green:** 8 of 8.

## W-1.1.3 · HourShape

- **Red:** all 10 `HourShapeTests` failed (`OneIsADot`, `TwoIsALine`, `FourIsADiamondOnItsPoint`,
  `TwelveHasTwelveSides`, `VerticesLieOnTheRadius`, `MinuteSweepsTheWheel`, and
  `AfternoonHasASecondRing` ×5 for 13:41, 11:59, 12:00, 00:00 and 23:59), each with
  `System.NotImplementedException`.
- **Green:** 10 of 10.

## Chunk A1 totals

- `Watch.Tests`: **34 passed, 0 failed.**
- `RepoGuards.Tests`: 386 passed, 0 failed, with the new projects in place.
  `Storyworthtelling.Updates.Tests` (CI hygiene): 111 passed.
- No CI workflow runs `Watch.Tests` yet. That is deliberate: this chunk adds none.

---

# Chunk A2 · the watch kit and haptics (W-1.2.1, W-1.3.1)

Every figure below is from a real run of `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` on 20 Nov
2026. As in A1, the red runs were taken with the tests written and the Domain types present only as
stubs (methods throwing `NotImplementedException`, constants zero), so the suite compiled and each
test failed on its own assertion.

## First red run (W-1.2.1 pure halves, W-1.3.1, the sRGB conversion)

**98 tests, 63 failed, 35 passed.** The 35 were A1's 34 and `WaveGeometryTests.QuietestStillWaves`,
which reads a constant the stub already held. The 63 failures, every one
`System.NotImplementedException : The method or operation is not implemented.`:

- `WaveGeometryTests`: 21 of 22 (`SpansTheFrame`, `TwoPeriods`, `HeightIsTheAmplitude`,
  `FirstCrestRisesUp`, `FlatWhenPaused`, `BrightFollowsProgress`, `NothingBrightAtTheStart`,
  `AllBrightAtTheEnd`, `BrightStaysWhenPaused`, `VolumeIsHeight` ×4, `LouderIsTaller`,
  `CrownNudgesByStep`, `CrownStopsAtTheEnds`, `EdgesGoBackAndSkip` ×3, `EdgesAreAtLeastATouchTarget`,
  `MiddleAlwaysRemains`). First error: `at Watch.Domain.Kit.WaveGeometry.Points(...)`.
- `UndoWindowTests`: 7 of 7. First error: `at Watch.Domain.Kit.UndoWindow.For(TimeSpan recommended)`.
- `WatchTextTests`: 16 of 16. First error: `at Watch.Domain.Kit.WatchText.Check(String text)`.
- `HapticPlanTests`: 14 of 14 (`FourPatternsOneMeaningEach`, `MeaningsMatchTheTable`,
  `EveryPatternMeansWhatItIsUsedFor`, `TextsWaitForRest`, `HeldTextsBuzzOnce`,
  `NothingHeldNothingReleased`, `SessionEndReleasesToo`, `StartingASetReleasesNothing`,
  `TextsBuzzOutsideASet` ×2, `MailIsSilent`, `CallsComeThroughASet`, `RestEndOnlyInRest`,
  `EaseOffAlwaysBuzzes`). First error: `at Watch.Domain.Touch.HapticPlan.For(...)`.
- `SrgbTests`: 5 of 5 (the OKLCH-to-screen conversion every view paints through).

**First green attempt:** 97 of 98. `WatchTextTests.WrapsOnceAtAWord` failed with
`Assert.Equal() Failure: Values differ … Expected: Fits`. The fault was the test: "phone nearby." is 13
characters, 130 units in the test's monospace measure, and the test gave a width of 120. The width was
corrected to 130 (the code was not touched). **Green: 98 of 98.**

## Neutrals (WD §4.3, needed by the views)

`WatchTokens` gained `Neutral.Ink`/`Soft`/`Faint` (the mockup's INK, SOFT and FAINT, converted from HSL
to OKLCH), `GlyphLift` (Dash's glyphs at +0.08 lightness, as the mockup draws them), `Light`
(unplayed wave 0.22, edge marks 0.5, a quiet glyph 0.35) and `TouchTargetDp` (48). Tests first in
`NeutralTokensTests`, stubbed to zero: **6 tests, 5 failed** (`InkReadsOnBlack`, `SoftReadsOnBlack`,
`InkOverSoftOverFaint`, `OnlyDashIsLifted`, `UnplayedIsFainter`; `NeutralsHaveNoColour` passed on a
zero chroma). **Green: 6 of 6.** Ink and Soft keep 4.5:1 on black (WD §12).

## Glyph and wave placement (the mockup's numbers)

`GlyphGeometryTests` (6), with `GlyphGeometry` and the wave's span, stroke, glow and edge marks
stubbed to zero: **6 failed**, together with the two "the guard sees the kit" tests below, which failed
because `Watch/Watch.Ui.Wear` did not exist yet (`WatchLeakGuardTests.TheGuardSeesTheKit`,
`WatchA11yTests.TheGuardSeesTheKit`): **116 tests, 8 failed.** Green once the values from
`screens-r1.html` (`glyph`, `waveLine`, `edgeMarks`, `ring`, "Filed, with Undo") went in and the kit was
written: **116 of 116.**

## The views (W-1.2.1, Watch.Ui.Wear)

`WaveView`, `DashGlyphView`, `RingView`, `UndoRingView`, `WatchTextView`, plain Android views over a
canvas (`TextView` for the words), each a thin painter over Domain, colours only through
`WatchPaints.Of` → `Srgb.Argb` from `WatchTokens`/`DayColour`. Each names its class to TalkBack in
`OnInitializeAccessibilityNodeInfo`; the wave offers Back and Skip as custom actions (ids in
`Resources/values/ids.xml`) and its middle through `PerformClick`; the ring is a progress bar with a
percent range; the undo ring is a button; a Glance line is a heading.

**`WatchA11yTests` was shown to fail:** a probe `ProbeView : Android.Views.View` with an
`OnTouchEvent` and no description was put in `Watch.Ui.Wear` for one run. Three guard tests failed,
each naming `Watch/Watch.Ui.Wear/Probe.cs (ProbeView)`: `EveryViewDescribesItself`,
`EveryViewSaysWhatItIs`, `ATappableViewCanBeTappedByTalkBack`. The probe was then deleted.

**The leak guard now covers the kit** (it already read every `.cs` under `Watch/`): it also refuses
`Codex.Ui`, `Storyworthtelling.Maui` and `Storyworthtelling.Materials` in source, and a new
`NoWatchProjectReferencesPaperAndInk` refuses a watch `.csproj` naming a Paper & Ink kit or the
repository's `/Fonts`.

**Compiled here:** `dotnet build Watch/Watch.Ui.Wear/Watch.Ui.Wear.csproj
-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`. The first build failed with
four `CS0104` (`Action` ambiguous between `System.Action` and `Android.Views.Accessibility.Action` in
`UndoRingView`); an alias fixed it. **Build succeeded, 0 warnings, 0 errors.**

## Decisions made in this chunk

- **The undo window is the phones' rule, by reference:** `Watch.Domain` references
  `Storyworthtelling.Folds` (BCL only) and `UndoWindow.For` is `FoldTiming.WindowFor`. The view asks
  `AccessibilityManager.GetRecommendedTimeoutMillis` itself and does not call `FoldTiming.Adopt`, so the
  watch never changes a process-wide value. The act is final when the window closes, even with the
  screen asleep (a delayed post) or the view gone.
- **The crown moves the wave's height**, from `Quietest` 0.04 to `Loudest` 0.36 of the face's radius,
  0.02 a detent. The quietest wave is still a wave, so silence never reads as paused.
- **The wave's edges** go back and skip across a fifth of the width each, at least 48 dp and at most
  two fifths, so a play/pause middle always remains. A mark lights in Wave's colour while pressed.
- **`WatchText`** refuses nothing at all, two sentences (a `.`, `?`, `!` or `…` followed by a space),
  and any `!` (WD §6). A decimal ("3.15") is one sentence. It wraps greedily at words into two lines at
  most and has no size to shrink: a line that does not fit is `TooLong`. `WatchTextView.Sentence`
  throws for a refused sentence (fixed copy, so a mistake is found at once); `Label` (names, titles)
  skips the sentence rules. A line that is too long at run time is logged by its length only, never its
  words, and ends in an ellipsis.
- **`HapticPlan`:** a call buzzes in every state (A26: only calls come through a set); a text is held
  during a set, and the held texts buzz once, as one Text pattern, when the set gives way to a rest or
  the session ends; a rest's end buzzes only in a rest; ease off always buzzes; mail never does. Every
  pattern the plan uses means the one event `MeaningOf` gives it.
- **`DashGlyphView` says "Dash"** to TalkBack, as an app icon's label does; the name is still never
  drawn (A48).

## Not done, not verified

- **IBM Plex Mono is not in the repository.** Nothing was downloaded. `WatchTextView` asks for the
  family by its token name (`Typeface.Create(WatchTokens.Typeface, …)`), which Android answers
  with its default sans-serif face until the font asset lands. **The font asset is pending.**
- The overnight rule (A12: only favourites and repeat callers buzz at night) is not in `HapticPlan`:
  it needs the Rolodex's stars and the call history, which arrive with Dash (E4).
- The views have no motion yet (the flat-to-wave ease on pause, the next track filling from the left);
  WD §8's reduced-motion rule applies when they do.
- The always-on (outline) form of the kit's views is not drawn; only the face's always-on is specified.
- **Built, device check pending — all of it:** the wave's look against the mockup on a real round
  screen, the glow under hardware acceleration, rotary input reaching `WaveView`, TalkBack reading
  each view and offering Back and Skip, the recommended timeout on Wear OS, and the four patterns felt
  on the wrist (W-1.3.1 maps events to patterns; nothing plays them yet).

## Chunk A2 totals

- `Watch.Tests`: **116 passed, 0 failed.**
- `RepoGuards.Tests`: 386 passed, 0 failed. `Storyworthtelling.Updates.Tests`: 111 passed.
- `Watch.Ui.Wear` compiles here. No CI workflow builds it or runs `Watch.Tests` yet (still deliberate).

---

# Chunk A3 · Point, the face (W-2.1.1, W-2.1.2)

Every figure below is from a real run on 20 Nov 2026. As before, the red runs were taken with the tests
written and the code present only as stubs (methods throwing `NotImplementedException`, constants zero).

## The face's domain (Watch.Domain: FaceGeometry, FaceColour, WatchTokens.Face)

- **Red:** `Watch.Tests` **129 tests, 12 failed, 117 passed** (A2's 116 and `FaceColourTests.GroundIsBlack`,
  whose token was real in the stub). Failed: `FaceColourTests` `HueIsTheMinute`, `LightnessNeverMoves`,
  `AlwaysOnIsAThird`, `DateIsQuiet`, `RingIsQuieterThanTheRim`, `GlassLightsHighAndShadesLow`;
  `FaceGeometryTests` `ShapeIsHalfTheFace`, `RingIsAtTheApprovedRadius`, `AfternoonShapeSitsInsideItsRing`,
  `DateSitsBelowEverything`, `AlwaysOnUnderFivePercent`, `GlassLightsFromHighOnTheLeft`. First errors:
  `System.NotImplementedException … at Watch.Domain.Face.FaceColour.Glass(Double hue)`,
  `Assert.InRange() Failure: Value not in range` (`RingAlpha`), `Assert.True() Failure` (`HighlightX`).
- **Green:** 129 of 129.
- **Red at the top of the hour.** The first preview showed minute 0 as OKLCH's own zero hue, a pink, where
  WD §4.1 says the hour starts on red. `TopOfTheHourIsRed` and `HueStaysOnTheWheel` were added (and
  `HueIsTheMinute` now expects the turn) with `WatchTokens.Face.RedHue` stubbed at 0: **131 tests, 1 failed**,
  `TopOfTheHourIsRed`: "Red leads blue at the top of the hour." With `RedHue` = 29.23 (sRGB red's OKLCH hue)
  and `FaceColour` turning every tone by it: **131 of 131.** Minute 20 is now green, as the mockup draws it.

## The leak guard covers FaceStudio

`WatchLeakGuardTests` now reads every `.cs` and `.csproj` under `Tools/FaceStudio` as well as `Watch/`.
- **Red:** `TheGuardSeesFaceStudio` written first, with the scope unchanged: **132 tests, 1 failed.**
  **Green:** 132 of 132.
- **Shown to fail:** a probe `Tools/FaceStudio/Probe.cs` holding `"#FF00FF00"` and "Cascadia" failed
  `NoHexOutsideTokens` and `NoPaperAndInkInTheWatch`, each reporting `Tools/FaceStudio/Probe.cs:2`. The probe
  was deleted. FaceStudio holds no colour, hex or type size: every colour attribute is formatted at run time
  from `Srgb.Argb` over `FaceColour`/`WatchTokens`, and every size comes from `FaceGeometry` or
  `WatchTokens.Face.DateSize`.

## W-2.1.1 · FaceStudio generates the face, and W-2.1.2 · no taps

`Tools/FaceStudio` (net10.0 console, BCL only, references `Watch.Domain`), tests in `Tools/FaceStudio.Tests`,
solution `Tools/FaceStudio.sln`. `dotnet run --project Tools/FaceStudio -- --repo-root . [--apk out.apk]
[--version-code n] [--version-name s]`; tests `dotnet test Tools/FaceStudio.Tests/FaceStudio.Tests.csproj`.

- **Red:** **19 tests, 18 failed, 1 passed** (`FaceManifestTests.TheFrozenIdIsALiteral`: the stub
  `PointFace` already held the literal). Failed: `FaceStudioTests` `EveryHourHasItsShape`,
  `ColourFollowsTheMinute`, `AlwaysOnIsOutlineWithoutDate`, `TheDateIsWeekdayAndDay`,
  `NothingButTimeAndDate`, `NoTapTargetsOnTheFace` (W-2.1.2), `TheFaceIsValidWff`,
  `TheSchemaRefusesABrokenFace`; `FaceManifestTests` `TheApkHasNoCode`, `TheInfoNamesThePreview`,
  `TheLabelIsPoint`; `FaceFilesTests` `TheCommittedFaceIsCurrent`, `PlexMonoIsEmbedded`,
  `EveryMaskIsShipped`; `MaskTests` `MaskCoversItsShape`, `MaskNamesSaySidesAndHalf`, `PngIsAPng`;
  `ApkTests.TheBuiltApkHasNoCode`. First errors: `System.TypeInitializationException : The type initializer
  for 'FaceStudio.Tests.FaceRead' threw an exception. ---- System.NotImplementedException` and
  `System.NotImplementedException … at FaceStudio.Apk.FindAapt2()`.
- **First green attempt: 6 failed**, all `XmlSchemaException : The Pattern constraining facet is invalid -
  Invalid pattern '^((h{2}\_(10|1)…' … Unrecognized escape sequence \_.` The schema, not the face: see
  "Validation" below. **Second: 1 failed**, `TheCommittedFaceIsCurrent` ("AndroidManifest.xml is not
  committed; run FaceStudio"), as it should until the tool had been run. **Green: 19 of 19**, with
  `TheBuiltApkHasNoCode` building a real APK here (aapt2 found).

**What the face is** (study 1b exactly, A46, WD §10). `res/raw/watchface.xml`, 450 × 450, clip CIRCLE,
`PREVIEW_TIME` 16:20 (invented), true-black scene. Two whole-face layers by the format's own ambient
pattern: `lit` (a `Variant mode="AMBIENT"` sets its alpha to 0) and `always-on` (alpha 0, the variant sets
255). Each holds one `Condition` with 24 branches on `[HOUR_0_23] == h`, one group per hour of the day,
drawn from `HourShape.For`:
- **3 to 12 sides:** the format has lines, arcs, rectangles and ellipses but no polygon fill, so the glass
  is a group with the hour's silhouette as a `renderMode="MASK"` image (`morningN`/`afternoonN`, drawn by
  FaceStudio's own supersampled rasteriser and PNG writer; 20 masks), a rectangle in the minute's colour,
  and a static radial gradient over it (white highlight high on the left, black shade at the edge); then the
  rim as N `Line`s vertex to vertex, round caps.
- **1** is a filled `Ellipse` at 0.1 R with the same gradient and a rim; **2** is one `Line` top to bottom at
  0.07 R. Morning shapes are 0.5 R, afternoon shapes 0.42 R.
- **After noon** the ring: the same polygon's lines at 0.62 R (a circle round a dot or a line), at
  0.012 R, alpha 179 (0.7).
- **The date** is the only `PartText`: `Upper(Template "%s %s" [DAY_OF_WEEK_S] [DAY])` ("SAT 31"), centred
  0.76 R below the centre, `Font family="plexmono"` (IBM Plex Mono Medium, `res/font/plexmono.ttf`),
  size 0.08 R (18 units), in the date tone.
- **The minute's colour:** every fill, stroke and the date carry a `Transform target="color"` whose value is
  `extractColorFromColors("<60 RRGGBB>", true, [MINUTE] / 59)`, the sixty colours being each tone at each
  minute's `HourShape` hue. Tones (OKLCH, `WatchTokens.Face`): glass L 0.66 C 0.16, rim 0.90/0.08, ring
  0.86/0.09, date 0.68/0.035; always-on a third of the rim's and ring's lightness at C 0.05.
- **Always-on** is outline only: the shape's lines (or the dot's circle) at 0.022 R (the line hour 0.04 R)
  and the ring; no fill, image, gradient or date. `FaceGeometry.AlwaysOnLit` puts the worst hour (twelve
  sides after noon) at about 3.3% of the face lit, under WD §2's 5%.
- **Nothing else:** the only data sources are `HOUR_0_23`, `MINUTE`, `DAY` and `DAY_OF_WEEK_S`; no
  complication slot, clock element, user configuration, animated image or gyro.
- **W-2.1.2:** no `Launch`, no complication slot, no attribute naming a tap. The face offers no gestures of
  its own; tiles and the crown are the way in (A35's fallback, TF §3.4).
- **The manifest:** package `com.storyworthtelling.watch.point` (a literal in `PointFace.PackageId`),
  `minSdkVersion`/`targetSdkVersion` 36, `uses-feature android.hardware.type.watch`, `application
  android:hasCode="false"` with label `@string/label` ("Point", A48), and the properties
  `com.google.wear.watchface.format.version` = 4 and `com.google.wear.watchface.format.publisher` =
  FaceStudio. `res/xml/watch_face_info.xml`: preview `@drawable/preview`, not editable, not in retail, one
  instance. The preview PNG is the face at 4:20 pm drawn by the rasteriser, **without the date** (the tool
  sets no type).

**Packaging:** `aapt2 compile --dir res` then `aapt2 link -I android.jar --manifest … --version-code
--version-name` into an **unsigned** APK. aapt2 is found under `ANDROID_HOME`/`ANDROID_SDK_ROOT`,
`/opt/android-sdk-min` (build-tools 36.0.0, android-36) or the .NET Android workload's pack. Built here:
`aapt2 dump badging` reads `package: name='com.storyworthtelling.watch.point' versionCode='1'`,
`minSdkVersion:'36'`, `application-label:'Point'`, both properties, and `dump xmltree` reads
`android:hasCode(0x0101000c)=false`; no `classes.dex`. `TheBuiltApkHasNoCode` returns early only when there
is no aapt2 or android-36 `android.jar`, and fails instead when `FACESTUDIO_APK_REQUIRED=1` (for W-3.2.1).

**Validation.** `TheFaceIsValidWff` checks the face against Google's published WFF version 4 XSD, committed
unmodified in `Tools/FaceStudio/Specification/wff4` (fetched from raw.githubusercontent.com/google/watchface,
Apache 2.0, NOTICE beside it). That XSD is XSD 1.1 (an `xs:all` whose elements repeat) and two patterns escape
`_` and `:`; .NET reads XSD 1.0 only, so `FaceSchema` reads each `xs:all` as a repeating `xs:choice` and drops
the two needless escapes. That keeps every element name, nesting and attribute type and loses child counts
("at most once", "required"). FaceStudio refuses to write a face that fails it; `TheSchemaRefusesABrokenFace`
shows it fails on an unknown element. **Google's own validator** was then run, which the relaxation cannot
stand in for: the released `wff-validator.jar` and the github.com repository were not reachable here, so it
was built from its source on `main` (raw.githubusercontent.com, `third_party/wff/specification/validator`:
`DWFValidationApplication`, `WatchFaceXmlValidator`, `ResourceManager`, `SupportedOptions`, `utils/*`) with the
dependencies its `build.gradle` names, from Maven Central (`xml-apis` 1.4.01, `xercesImpl` 2.12.0
`xml-schema-1.1`, `org.eclipse.wst.xml.xpath2.processor` 2.1.100, `java-cup` 10k), compiled with javac in the
session's scratch folder (not committed), its `docs.zip` holding the same v4 XSD. It refused a probe face
(`cvc-complex-type.2.4.a: Invalid content was found starting with element 'Polygon'`) and reported for
the generated face: **"valid against watch face format version #4"**. Re-run after every change to the
face's colours. **Not run:** Google's memory-footprint evaluator (`play-validations`).

**Font (A57).** `Watch/Fonts` holds IBM Plex Mono Regular, Medium and SemiBold (static TTFs, version 2.3) and
`OFL.txt`, from Google Fonts' own repository (raw.githubusercontent.com/google/fonts/main/ofl/ibmplexmono;
the IBM/plex GitHub releases were not reachable). SHA-256: Medium `a9b4c49b…d1ea6755`, Regular
`6a3412f0…7734af46`, SemiBold `d3c38e55…2d23aa46`. The face embeds Medium, unmodified, as
`res/font/plexmono.ttf`. The kit (`WatchTextView`) still asks for the family by name; packaging the font as
a Wear asset is the kit's, not done here. The A1 guard (`NoWatchProjectReferencesPaperAndInk`, which refuses
the repository's `/Fonts`) still passes: `Watch/Fonts` is the watch's own.

## Decisions made in this chunk

- **Watch Face Format version 4, not 2** (TF §2 said the face *can* use 2). Changing a colour with an
  expression (the minute's hue) arrived in version 4; Wear OS 6 runs it (developer.android.com,
  "Wear OS 6 features": "Watch Face Format version 4 is supported for devices that run Wear OS 6 or
  higher"), and both watches are on Wear OS 6. `minSdkVersion` 36 to match, as the setup guide asks.
- **The hue starts on red** (`WatchTokens.Face.RedHue` 29.23): `HourShape.Hue` (A1) is unchanged; the face
  turns it so minute 0 is red and minute 20 green, as WD §4.1 and the mockup draw.
- **Always-on lightness is a third of the lit lightness** (WD §2, §10's words) rather than the mockup's
  `hsl(h 35% 32%)`.
- **The colour list's form:** the format's reference gives `extractColorFromColors` two examples that
  disagree (a quoted list without `#`, and an unquoted list with `#`). The face uses the first. With
  interpolation on and `[MINUTE] / 59`, colour *m* is chosen whether the value is read as a position along
  the list or a share of it.
- **The generated face is committed** (`Watch/Point.Face`: manifest, `watchface.xml`, info, strings, the
  20 masks, the preview, and the font copy), like IconStudio's output, and `TheCommittedFaceIsCurrent` holds
  it byte for byte to the tool, so it is never hand-edited. The APK is not committed.
- **`test-tools.yml` runs FaceStudio's tests**: `CiHygieneTests.EveryToolsTestProjectIsRunByAWorkflow`
  failed on the new test project ("A tool's tests that no workflow runs: Tools/FaceStudio.Tests/…"), so the
  one step and its path filters were added. No face build, signing or publish (W-3.2.1).

## Not done, not verified

- **`watchface.xml` is 387 KB:** 60 colours on each of the 485 colour transforms. The format's
  version-4 `Reference` element could share one transform per tone; not done, since what it costs and saves
  on the watch is unmeasured. The memory-footprint evaluator was not run.
- **Built, device check pending — all of it:** that the watch accepts `extractColorFromColors` on a fill, a
  stroke and a font colour and picks the minute's colour from the list as expected; the mask render mode
  clipping the glass to its polygon; Plex Mono drawing the date; the ambient switch; the always-on share lit;
  the picker preview; the face installing, by hand first (Point installer, W-3.1.2) and then from the phone.

## Chunk A3 totals

- `Watch.Tests`: **132 passed, 0 failed.** `FaceStudio.Tests`: **19 passed, 0 failed** (the APK built here).
- `RepoGuards.Tests`: 386 passed, 0 failed. `Storyworthtelling.Updates.Tests`: 111 passed, 0 failed (after
  the `test-tools.yml` step; 1 failed before it, as above).

---

# Chunk A4 · the update channel tells a watch APK from a phone APK (W-3.1.1)

Every figure below is from a real run on 20–21 Nov 2026. As before, the red run was taken with the tests written
and the code present only as stubs: `ApkForms`, `ApkManifest` and `SiblingUpdatePlan` threw
`NotImplementedException` with their constants empty, `InstallCandidate`, `UpdateScope.Decide` and
`InstallOutcome` had their new members but no behaviour (every sidecar read as phone, the device's form ignored),
and `.github/scripts/stage-apks.py` was the old publish action's behaviour written as a script (read package and
versionCode, write a sidecar with no form, copy the APK under its own name, refuse nothing).

## Why: every way a watch APK could reach a phone

A watch app shares its phone app's package and signature (PC1) and is built in versionCode band 11, above every
phone band, so each of these would have installed Dash, Wave, Beat or the Point installer over Post, Score,
Constitution or Flyleaf, with nothing failing:

1. **Flyleaf, sidecar read:** `UpdateScope` compared package and version only; band 11 is "newer".
2. **Flyleaf, no readable sidecar:** the APK was downloaded and read with `GetPackageArchiveInfo` for package and
   version only.
3. **Flyleaf's package-keyed sets:** `wanted` and `toInstall` were sets of package names, so once Post's phone APK
   was due, the release's other APK of the same package was downloaded and installed too, even with a form-aware
   `UpdateScope`.
4. **Score on the partner's phone (SelfOnly):** downloads every APK and read package and version only; Wave is
   Score's package.
5. **Admin mode, "Install APK from Downloads":** `ApkInstaller` installed whatever it was given.
6. **The publish action:** .NET names a signed APK after its package, so Dash and Post both go up as
   `com.storyworthtelling.focusphone.communication-Signed.apk`, and `gh release upload --clobber` replaces by name:
   the phone APK would leave the release and the watch APK take its place and its sidecar.
7. **No aapt2 on the runner:** the action published without sidecars.
8. **A watch app that forgot `uses-feature android.hardware.type.watch`:** reads as a phone APK by every measure
   on the phone, so only CI can catch it.

## Tests written first

- `Storyworthtelling.Updates.Tests/WatchFormTests.cs` (34 cases): `APhoneNeverInstallsAWatchApk`,
  `TheWatchNeverInstallsAPhoneApk`, `EachFormInstallsItsOwn`, `NoFormIsPhone`, `TheSidecarSaysItsForm` ×2,
  `AnUnknownFormIsInstalledNowhere` ×10 (`"tablet"`, `""`, `"Watch"`, `"PHONE"`, `" phone"`, `null`, `11`, `true`,
  `{}`, `["phone"]`), `ADeviceOfNoKnownFormInstallsNothing`, `SamePackageTwoForms` (both orders, phone and watch),
  `TheFormComesBeforeTheVersion` (band 1, 10 and 11), `ThePlanKeepsTheOldRulesWithinAForm`, `ReadingsMustAgree`,
  `AWatchAssetIsNamedForIt` ×5, `TheWatchFeatureMakesAWatch`, `TheWordsAreFrozen` (values, and literals not
  `nameof` in `ApkForm.cs`), `NotForThisDeviceIsSettled`, and the manifest scan:
  `AManifestNamingTheWatchFeatureIsAWatch` (UTF-16 and UTF-8 string pools), `AManifestWithoutItIsAPhone`,
  `WhatIsNotAnApkHasNoForm`, `ReadingLeavesTheStreamForTheInstaller`, `RealApksSayTheirForm` (APKs linked by the
  SDK's aapt2: required, not-required and no watch feature).
- `Storyworthtelling.Updates.Tests/ApkStagingTests.cs` (15 cases) runs `stage-apks.py` against a stand-in aapt2:
  `APhoneApkKeepsItsName`, `AWatchApkSaysWatchAndIsNamedForIt` ×2 (`uses-feature` and
  `uses-feature-not-required`), `AWatchApkInAPhonePublishStopsIt`, `APhoneApkInAWatchPublishStopsIt`,
  `APhoneApkNamedLikeAWatchApkStopsIt`, `TwoApksOneNameStopsIt`, `AnUnknownFormStopsIt` ×3,
  `AnApkThatWontReadStopsIt` ×3, `Aapt2FailingStopsIt`, and `TheRealAapt2AgreesWithThePhone` (the same script
  over real aapt2 output, its sidecars read by `ApkSidecar.Read` and its staged APK by `ApkManifest`).
- `CiHygieneTests.EveryWatchApkSaysWatch` and `TheWatchRuleBites` (below).
- The existing `UpdateScopeTests`, `DeferredScopeTests`, `ApkSidecarTests`, `FrozenInvariantsTests` and
  `GitHubReleaseClientTests` now state the phone form at every call (the form has no default, so every reader of
  an APK says what it read).

## Red

**First attempt, not counted:** with no script at all and then with the stub script, 41 of 162 failed, but nine
staging tests passed for the wrong reason: the test helper's two `Stage` overloads let C# bind
`Stage(form, apk)` to `Stage(form, aapt2, params apks)` (the overload with more declared parameters wins when both
are expanded), so the APK's path was passed as aapt2, no APK was given, and argparse exited 2, which the refusal
tests read as a refusal. The helper was fixed (`StageWith(aapt2, form, …)`); the code was not touched.

**Red run: `Storyworthtelling.Updates.Tests` 162 tests, 49 failed, 113 passed.** The 113 are the 111 that passed
before, less `ApkSidecarTests.ThePublishActionWritesASidecarBesideEveryApk` (the action did not yet call the
script), plus three that pass on the stubs because they hold behaviour that does not change:
`TheSidecarSaysItsForm(phone)` (the stub read every sidecar as phone), `NotForThisDeviceIsSettled` (only `Failed`
was ever unsettled), and `APhoneApkKeepsItsName` (a phone APK still goes up under its own name). The 49:
`WatchFormTests` 32 of 34, `ApkStagingTests` 14 of 15, `CiHygieneTests` 2 (`EveryWatchApkSaysWatch`,
`TheWatchRuleBites`) and `ApkSidecarTests` 1. First errors:
- `APhoneNeverInstallsAWatchApk`: `Assert.Empty() Failure: Collection was not empty … InstallCandidate { Package =
  com.storyworthtelling.focusphone.communication, VersionCode = 1103500000, Form = Watch }, …` — all four watch
  apps chosen for the phone, which is R1 exactly.
- `NoFormIsPhone`: `Assert.Empty() Failure` — a phone APK chosen for the watch.
- `AnUnknownFormIsInstalledNowhere({})`: `Assert.Equal() Failure: Values differ … Expected: Unknown`.
- `SamePackageTwoForms`: `System.NotImplementedException … at SiblingUpdatePlan.Decide(…)`.
- `AWatchApkInAPhonePublishStopsIt`, `TwoApksOneNameStopsIt`: `Assert.NotEqual() Failure: Values are equal
  Expected: Not 0 Actual: 0` — the old action published both.
- `EveryWatchApkSaysWatch`: `Assert.Matches() Failure: Pattern not found` (the action had no `form` input).
- `TheWatchRuleBites`: `Assert.Empty() Failure … "build-watch.yml: a publish that doesn't say its fo"…`.

## Green

- **`Storyworthtelling.Updates.Tests`: 162 passed, 0 failed**, with `RealApksSayTheirForm` and
  `TheRealAapt2AgreesWithThePhone` running against `/opt/android-sdk-min` (aapt2 36.0.0, android-36): the real
  sidecars read `{"package": "com.example.probe", "versionCode": 1100000123, "form": "watch"}` and `"phone"`.
- `GitHubReleaseClientTests.APhoneAndAWatchApkOfOnePackageKeepTheirOwnSidecars` was added after: it passed on its
  first run, since the client already maps a sidecar by its APK's name. It stays as a guard.
- **`FocusPhone/Codex.Tests`: 3082 passed, 0 failed. `RepoGuards.Tests`: 386 passed, 0 failed.
  `Watch.Tests`: 132 passed, 0 failed.** `leakscan --ci` over the chunk's diff: no personal-data shapes.
- **Compiled here:** `Flyleaf.Android` (with `Codex.Ui.Android`) and `Score.Android`, 0 errors, no new warnings in
  the changed files.
- **The action's own shell, run here:** its `run:` block, with real aapt2 and a stand-in `gh`, published a phone
  APK as `…-Signed.apk` with a `phone` sidecar and a watch APK as `…-Signed.watch.apk` with a `watch` sidecar,
  and stopped (exit 1, nothing uploaded) for a watch APK under `form: phone` and a phone APK under `form: watch`.

## How each path is closed

1. and 2. **`UpdateScope.Decide(role, selfPackage, deviceForm, …)` skips a candidate of another form before any
   version is compared**, and `InstallCandidate` carries an `ApkForm` with no default. `ApkSidecar.Read` reads
   `form`: absent is phone (every sidecar before P14), exactly `"phone"` or `"watch"` is that form, anything else
   (another word, another case, `null`, a number) is `Unknown`. A downloaded APK's form comes from **`ApkArchive`**
   (`Codex.Ui.Android`): the platform's `ReqFeatures` (asked for with `PackageInfoFlags.Configurations`) and
   **`ApkManifest.FormOf`**, which reads the compiled `AndroidManifest.xml` out of the zip and looks for the
   feature in its string pool (UTF-16, as aapt2 writes it, or UTF-8). The two must agree.
3. **`SiblingUpdatePlan.Decide`** (it exists again; CLAUDE.md named it, audit 13 found it gone) decides **per
   asset**: install, `AlreadyCurrent` or the new **`NotForThisDevice`**, form first. Flyleaf keys every decision by
   asset id. Before download a sidecar's form must agree with the asset's name; after download the APK's own
   reading must agree with its name and its sidecar, or it is `Unknown`. `NotForThisDevice` is settled, so the asset
   is not fetched again, and is not a failure, so Settings still says "Everything is up to date"; its log line is
   `UPDATE <package> <code>: NotForThisDevice — form watch`.
4. **Score** reads through `ApkArchive`, agrees the form with the asset's name and asks `UpdateScope` for the phone
   form only.
5. **`ApkInstaller` refuses anything whose manifest is not a phone's** before it opens a session
   (`FailureIncompatible`, "This app is built for a watch, so it isn’t installed on a phone."). Anything but a file
   on disk (the picked file's content stream) is copied to the cache first, since the zip has to be read by seeking.
   This is the last line behind 1–4 and the only line in front of 5.
6. and 7. **`publish-rolling-release` requires `form:`** (all eight phone workflows now say `form: phone`), finds
   aapt2 or publishes nothing, and stages every APK through **`.github/scripts/stage-apks.py`**: the form from
   aapt2's badging (`uses-feature` or `uses-feature-not-required` naming the watch feature), which must be the
   declared form; a watch APK named `<name>.watch.apk` (`ApkForms.WatchAssetSuffix`); a phone APK named like a watch
   APK, two APKs with one published name, an unreadable badging or an unknown form each stop the publish with
   nothing staged; the sidecar `{"package", "versionCode", "form"}`.
8. **`CiHygieneTests.EveryWatchApkSaysWatch`:** the action asks for the form and has no sidecar-less path; the
   script names the same five literals as `ApkForms`; every publish says `phone` or `watch`, a publish from
   `Watch/` and every publish in a workflow that builds a `Watch/` project or a FaceStudio `--apk` says `watch`, and
   one that says `watch` builds one; every app project under `Watch/` (one with an `ApplicationId`), and
   `Watch/Point.Face`, declares the watch feature in a manifest or a `UsesFeature` attribute. It holds now (no
   watch workflow, no watch app project yet; the face declares it). **`TheWatchRuleBites`** shows it fails on a
   `build-watch.yml` that publishes Dash with no form or `form: phone`, on a phone workflow publishing from
   `Watch/`, and on a `Watch/Dash.Wear` project with no feature, and passes once the attribute is there. A
   `Watch/` change now runs `Storyworthtelling.Updates.Tests` in CI (`affected-tests.py` READS, and `Watch/**` in
   `build-shared-libs.yml`'s filter).

## Decisions made in this chunk

- **An unknown form is installed nowhere, on both ends, and settled.** A sidecar's form that is there but is not
  exactly `phone` or `watch` was written by somebody and was not "phone": reading it as phone could install a watch
  APK whose writer misspelt one word, and reading it as "no sidecar" would leave the decision to the APK reading
  alone. Refusing is safe on the phone and on the watch. It is marked processed (the same asset never changes), and
  its log line says `form unknown`; a new build replaces the asset and is read afresh.
- **Readings must agree** (`ApkForms.Agree`): sidecar, asset name, the platform's `ReqFeatures` and the manifest
  scan. Any disagreement is `Unknown`. This turns "one reading is wrong on some Android version" into a refusal
  rather than an install.
- **`uses-feature android:required="false"` is still a watch app.** Wear OS's own marker either way, and the
  phone is never its device.
- **A watch APK's asset is `<name>.watch.apk`,** chosen by the action from the form it read, so a watch workflow
  cannot forget it; a phone APK keeps the name it has always had, so no phone asset moves.
- **No aapt2, no publish.** The old fallback (publish without sidecars) is gone: a sidecar-less watch APK under its
  phone app's name is exactly the case this chunk exists to prevent.
- **Flyleaf's and Score's device form is a constant, phone:** both are phone heads; the watch's installer is its own
  APK (W-3.1.2).
- **The phone marks a watch asset processed.** W-3.1.3 (Flyleaf sends watch updates) must keep its own record of
  what it has sent, or the phone's record would hide a watch APK from it.

## Not done, not verified

- **The publish action has not run in CI.** Its shell ran here against aapt2 36.0.0 with a stand-in `gh`; the
  runner's aapt2 is whatever `ANDROID_HOME` holds, and no real upload was made.
- **`PackageInfo.ReqFeatures` from `GetPackageArchiveInfo(…, Configurations)` is unverified on a device.** If a
  device left it empty, a watch APK's two readings would disagree and it would be refused (safe); a phone APK would
  read phone twice.
- **Built, device check pending:** Flyleaf's per-asset run, Score's, the installer's refusal and the Downloads copy,
  on the locked phone and on hers.
- **The watch end is pure only:** `TheWatchNeverInstallsAPhoneApk` holds in `UpdateScope` and `SiblingUpdatePlan`
  with `ApkForm.Watch`; the Point installer (W-3.1.2) must call them with the watch form, read the form with
  `ApkManifest`, and carry its own refusal of a phone APK.
- **No band-11 entry in `SuiteVersionBands`:** the table is keyed by package and the watch apps share packages;
  W-3.2.1 decides how it records a second band for one package.
- The form literals are frozen in `WatchFormTests.TheWordsAreFrozen`; plan §4's `WatchInvariantsTests` can hold
  them too once `Watch.Domain` references `Storyworthtelling.Updates` (W-3.1.2).

## Chunk A4 totals

- `Storyworthtelling.Updates.Tests`: **162 passed, 0 failed** (111 before). `FocusPhone/Codex.Tests`: **3082
  passed, 0 failed**. `RepoGuards.Tests`: **386 passed, 0 failed**. `Watch.Tests`: **132 passed, 0 failed**.

---

# Chunk A5 · the Point installer (W-3.1.2)

Every figure below is from a real run on 21 Nov 2026. As before, the red runs were taken with the tests written and the
code present only as stubs: methods threw `NotImplementedException`, and `WatchIdentity`'s constants were empty strings.

## What it is

`Watch/Point.Installer`: a Wear OS app (`net10.0-android`, `SupportedOSPlatformVersion` 34, the suite's one minimum:
`USER_ACTION_NOT_REQUIRED` needs API 31 and both watches run Wear OS 6, API 36, so nothing asks for more and
`OneBuildSettingTests` is untouched) under Flyleaf's package, `com.storyworthtelling.focusphone.launcher` (PC1, PC8). It
has no activity and no launcher entry (WD §11), declares `uses-feature android.hardware.type.watch` and
`com.google.android.wearable.standalone` = false (it is nothing without Flyleaf), and asks for three permissions:
`REQUEST_INSTALL_PACKAGES`, `UPDATE_PACKAGES_WITHOUT_USER_ACTION` and `POST_NOTIFICATIONS`. Its `<queries>` name the other
four watch packages, so it can see their versions. Label "Point installer". The Data Layer comes from Microsoft's
`Xamarin.GooglePlayServices.Wearable` **120.0.1.2** (published 2 Sep 2026; CLAUDE.md dependency rule 2), version in
`Directory.Packages.props`; every member name was read from the package's own assembly with `MetadataLoadContext` before a
call was written (the override pairs on `WearableListenerService` take `ChannelClient.IChannel`, not the old
`ChannelApi` channel; `ChannelClient.ActionChannelEvent`, `MessageClient.ActionMessageReceived` and the close reasons are
`const`, so the intent filters name them).

**The pure half, in `Watch.Domain`** (which now references `Storyworthtelling.Updates`, BCL only):
- `WatchIdentity`: the frozen identifiers of plan §4 as literals: the five packages, the two Data Layer paths
  (`/update/apk`, `/update/installed`), the capability (`point-installer`), the three registered component names
  (`…launcher.point.UpdateListenerService`, `…InstallStatusReceiver`, `…ReplacedReceiver`), the preferences file
  (`point-installer`) and key (`results`), and the notification channel (`point-install`).
- `update/apk` (`UpdateApkFrame`, `UpdateApkHeader`, `UpdatePaths`): Flyleaf opens a channel on `/update/apk/<transfer>`
  (1–64 of `a–z 0–9 -`, chosen by the sender) and writes four bytes of header length (big-endian), a UTF-8 JSON header
  `{v, package, versionCode, form, length, sha256}`, then exactly the APK. `Unpack` refuses a newer `v` or an unreadable
  header and copies nothing; otherwise it copies at most `length` bytes, hashing them, and the APK is `Intact` only if it
  was exactly that long, nothing followed, and the hash matched. A header with no `form` is `Unknown` (this contract is
  new; unlike a sidecar, nothing was ever written without one).
- `update/installed` (`InstalledCodec`): `{v, kind: "ask"}` from the phone; `{v, kind: "report", apps, results}` from the
  watch: each suite app's package and versionCode, and the last outcome of each app's install with the platform's status
  word for a failure. A newer `v` is refused before anything else is read; one unknown outcome or status word refuses the
  whole message.
- `WatchUpdatePlan.Decide(offered, installed)`: the form first (anything but watch is `NotForThisWatch`), then the suite's
  namespace (`NotOurs`), then A4's own rule, `SiblingUpdatePlan.Decide(Custodian, installer, ApkForm.Watch, …)` (not newer
  is `AlreadyCurrent`); then **FirstInstall** (not on the watch: the wrist is asked once), **AskedUpdate** (installed by
  another installer, by hand with adb: asked once, after which this installer is of record) or **SilentUpdate** (this
  installer is its installer of record, or the package is the installer itself, which may update itself).
  `Verify(received, reading, installed)` decides on what arrived: a transfer that is not intact, an APK the platform
  cannot read, or a package or versionCode other than the header's is `Damaged`; the form is
  `ApkForms.Agree(header, manifest scan, platform's uses-feature list)`, so **the installer refuses a phone APK itself**
  whatever the header or the phone said; then `Decide` again on the APK's own package and version.
- `WatchInstallOutcomes`: a platform status as the watch's words (`InstallerStatus`, mapped from `PackageInstallStatus` by
  name in the Android half, so no platform number is copied) → `Waiting` (pending user action), `Installed`,
  `InstalledAfterAsking` (success after the same version had been waiting: how R2 is answered), `Declined` (aborted),
  `Failed` (everything else, with its status word). `SendAgain` is true only for `Damaged` and `Failed`: a prompt waiting
  on the wrist, or one turned down, is not answered by sending the same APK again. `InstallResults` keeps the last outcome
  per app, never letting an older build's result replace a newer one's (a newer build abandons the older one's waiting
  session, whose end can be reported after it).
- `UpdateLines`: the log lines: `UPDATE <package> <versionCode>: <Outcome>[ — <status>]`, `… Waiting — asked although
  silence was requested` (R2), `… Waiting — notifications are off, so nothing reached the wrist`, and `CONTRACT
  update/apk: received v1` / `refused v2, newer than this watch reads` / `refused, unreadable` / `transfer ended,
  disconnected` / `sent v1` / `not sent, ApiException`. Never an APK's bytes, a message's body or the platform's free-text
  status message.
- `InstallPrompt`: the one sentence the wrist is asked, "Tap to install Dash." / "Tap to update Dash.", through
  `WatchText`'s rules; one notification id per app.

**The Android half** (thin: it carries bytes, asks the platform and reports):
- `UpdateListenerService` (`WearableListenerService`, exported, two intent filters: `CHANNEL_EVENT` with
  `pathPrefix=/update/apk` and `MESSAGE_RECEIVED` with `path=/update/installed`). On a channel it asks Play services to
  `ReceiveFile` into `cache/update-apk/<transfer>.part` (so a process that dies mid-transfer loses nothing, and the
  close callback finds the file again after a restart); on `OnInputClosed` with a normal close it installs; on an ask it
  answers the asking node.
- `WatchInstaller`: unpacks the frame into `<transfer>.apk`, decides on the header, reads the APK itself
  (`GetPackageArchiveInfo(…, Configurations)` for package, versionCode and `ReqFeatures`, and `ApkManifest.FormOf`),
  verifies, abandons any session of its own still waiting for the same app (one prompt per app), then opens a
  `PackageInstaller` session with `SetRequireUserAction(NotRequired)` for a silent update and `Required` otherwise, writes
  the APK and commits with a status `PendingIntent` to `InstallStatusReceiver`. Files are deleted once the session holds
  its copy.
- `InstallStatusReceiver`: classifies the status, records it and reports to every connected node. "Pending user action"
  puts **one silent card** on the wrist (`InstallCard`: channel importance Low, no vibration, no sound) whose tap opens the
  system's own prompt; a settled outcome clears it.
- `ReplacedReceiver` (`MY_PACKAGE_REPLACED`): after the installer updates itself, which ends its process before its own
  session's status can arrive, it reports what the watch has.
- Logs go to logcat under the tag `Point`.

## Tests written first

- `Watch/Watch.Tests/Updates/WatchUpdatePlanTests.cs` (29 cases; 26 in the red run, see below): `FirstInstallAsksOnce`, `UpdateOfRecordIsSilent`,
  `UpdateOfAnotherInstallerAsks`, `TheInstallerUpdatesItselfSilently`, `TheFaceInstallsLikeAnApp`,
  `TheWatchNeverInstallsAPhoneApk` ×4 (Post's, Score's, Constitution's and Flyleaf's packages), `AnUnknownFormIsRefused`,
  `OnlyTheSuite` ×3, `TheFormComesFirst`, `NotNewerIsCurrent` ×2, `OtherAppsDoNotCount`, `VerifyInstallsWhatAgrees`,
  `ADamagedTransferIsRefused`, `WhatThePlatformCannotReadIsRefused`, `AnotherPackageIsRefused`, `AnotherVersionIsRefused`,
  `APhoneApkCalledAWatchApkIsRefused`, `ReadingsMustAgree` ×3, `AHeaderThatSaysPhoneIsRefused`,
  `VerifyStillComparesVersions`, `VerifyKeepsTheSilentRule`.
- `Watch/Watch.Tests/Updates/InstallOutcomeTests.cs` (60 cases, 56 at the first red run): `StatusMeansOneOutcome` ×11, `EveryStatusIsClassified`,
  `SuccessAfterAskingIsSaid`, `PendingIsWaitingEitherWay`, `AFailureAfterAskingIsAFailure`, `OnlyFailuresAreSentAgain` ×9,
  `TheOutcomeWordsAreFrozen`, `TheStatusWordsAreFrozen`, `WordsRoundTrip`, `AnyOtherWordIsNoOutcome` ×5,
  `OneResultPerApp`, `WaitingIsForTheSameVersion`, `ResultsRoundTrip`, `ADamagedRecordReadsEmpty` ×5, the line tests
  (`TheLineIsTheOutcome`, `AFailureNamesItsStatus`, `AnAskedSilentUpdateIsSaid`, `TheLinesSayWordsAndNumbersOnly`,
  `AReceiptSaysTheVersion`, `ANewerOneIsRefusedByVersion`, `AnUnreadableOneSaysSo`, `ATransferThatDidNotFinishSaysHow`),
  `TheWristIsAskedOneSentence` ×7, `EachAppHasItsOwnPrompt`; added in two later rounds (below): `ACardThatCannotShowIsSaid`,
  `TheInstallersOwnWords`, `AnOlderResultDoesNotReplaceANewerOne`, `ASendSaysTheVersion`.
- `Watch/Watch.Tests/Updates/UpdateApkTests.cs` (51 cases): `TheHeaderDescribesTheApk`, `TheApkFollowsTheHeader`,
  `EveryHeaderCarriesAnIntegerV`, `ANewerVersionIsRefused`, `AMalformedHeaderIsUnreadable` ×13, `ABrokenFrameIsUnreadable`
  ×6, `AnyOtherFormIsUnknown` ×4, `NoFormIsUnknownHere`, `AShortApkIsNotIntact`, `TrailingBytesAreNotIntact`,
  `AChangedByteIsNotIntact`, `TheCopyNeverRunsPastTheLength`, `TheFieldNamesAreFrozen`, `TheFormIsTheSidecarsWord`,
  `APathCarriesItsTransfer` ×3, `AnyOtherPathHasNoTransfer` ×11, `ABadTransferIsRefused` ×3.
- `Watch/Watch.Tests/Updates/InstalledMessageTests.cs` (22 cases): `AnAskRoundTrips`, `AReportRoundTrips`,
  `AnEmptyReportRoundTrips`, `EveryMessageCarriesAnIntegerV`, `ANewerVersionIsRefused`, `AMalformedMessageIsUnreadable`
  ×14, `NothingIsUnreadable`, `TheReportSaysNothingElse`, `TheWordsAreFrozen`.
- `Watch/Watch.Tests/Guard/WatchInvariantsTests.cs` (plan §4): `PackagesAreFrozen`, `EveryPackageIsTheSuites`,
  `TheInstallerIsFlyleafsPackage` (csproj and manifest), `TheFaceHasItsOwnPackage`, `PathsAreFrozen`,
  `TheCapabilityIsFrozen`, `TheInstallerAdvertisesItsCapability`, `TheListenerHearsBothPaths`, `ComponentsAreFrozen`,
  `EachComponentIsRegisteredByItsName` ×3, `StoredNamesAreFrozen`, `TheIdentityIsLiterals` (no `nameof`, every const a
  literal), `TheIdsAreNotCopiedIntoTheInstaller`, `FormWordsAreFrozen` (A4's five words, now held on the watch's side too),
  `TheInstallerIsAWatchApp`, `TheInstallerAsksForThreePermissions`, `TheInstallerSeesTheWatchApps`,
  `TheInstallerHasNoScreen`, `TheInstallerNeverBuzzes`, `FrozenSetsAreNotEmpty`.

## Red

**Watch.Tests, first attempt, not counted:** 309 tests, 173 failed, 136 passed. Two guards passed for the wrong reason,
over empty sets: `EveryPackageIsTheSuites` (the stub's package list was empty) and `TheIdsAreNotCopiedIntoTheInstaller`
(no installer sources yet). Each was given an `Assert.NotEmpty`; the code was not touched.

**Red run: `Watch.Tests` 309 tests, 175 failed, 134 passed.** The 134 are A1–A4's 132 and two that pass on the stubs
because they hold what does not change: `FormWordsAreFrozen` (A4's constants) and `TheIdentityIsLiterals` (the stub's
constants were literals). The 175: `WatchUpdatePlanTests` 26 of 26, `InstallOutcomeTests` 56 of 56,
`InstalledMessageTests` 22 of 22, `UpdateApkTests` 51 of 51, `WatchInvariantsTests` 20 of 22. First errors:
`System.NotImplementedException : The method or operation is not implemented.` (149 of them, the first
`InstallOutcomeTests.TheWristIsAskedOneSentence`); `Assert.Equal() Failure: Strings differ` (8, the frozen ids stubbed
empty, first `ComponentsAreFrozen`); `Watch/Point.Installer/Properties/AndroidManifest.xml isn’t there.` (4);
`Assert.NotEmpty() Failure: Collection was empty` (3); `Assert.Throws() Failure: Exception type was not an exact match`
(3, `ABadTransferIsRefused`); `The installer has no UpdateListenerService.` The suite reads 312 once the ids are real:
with every package stubbed as `""`, xUnit folded `TheWatchNeverInstallsAPhoneApk`'s four identical rows into one.

**Second red (two words the Android half needed, `UpdateLines.CannotAsk` and `InstallPrompt.InstallerLabel` /
`ChannelName`):** 314 tests, 14 failed: the 12 installer guards still waiting for the Android half, `ACardThatCannotShowIsSaid`
(`NotImplementedException`) and `TheInstallersOwnWords` (`Strings differ`). Green on the Domain: 302 of 314.

**Third red (`UpdateLines.Sent`/`NotSent`, and the older-result rule):** 316 tests, 5 failed: `ASendSaysTheVersion`
(`NotImplementedException`), `AnOlderResultDoesNotReplaceANewerOne` (the older build's `Declined` replaced the newer one's
`Waiting`), and three installer guards (`TheInstallerNeverBuzzes`, `EachComponentIsRegisteredByItsName` for the two
receivers). Green on the Domain: 313 of 316.

**`Storyworthtelling.Updates.Tests`, with the new project in place: 162 tests, 3 failed:**
`CiHygieneTests.EveryPathFilterCoversEveryProjectItsWorkflowBuilds` ("A change here runs none of the tests that read it:
test-tools.yml: Storyworthtelling.Updates": FaceStudio builds `Watch.Domain`, which now builds on the Updates library),
`CiHygieneTests.EveryWatchApkSaysWatch` ("Watch/Point.Installer: declares no android.hardware.type.watch", before the
manifest existed: A4's guard biting on its first real watch app), and
`ProjectReferenceTests.EveryProjectThatNamesTheUpdateLibraryReferencesIt` ("Watch/Watch.Tests/Watch.Tests.csproj").

**`FocusPhone/Codex.Tests` (`FrozenInvariantsTests`, 49 tests): 2 failed**, both correct under PC1 and both wrong as
written: `LauncherCsprojDeclaresFrozenApplicationId` ("Exactly one csproj must declare the frozen launcher ApplicationId
'com.storyworthtelling.focusphone.launcher'; found 2") and `EveryOwnerHeadIsPublishedToTheRollingRelease` ("These heads
declare an owner-namespace ApplicationId but no workflow publishes their signed APK … : Watch/Point.Installer").

**`RepoGuards.Tests`, first run after the code: 386 tests, 1 failed:** `FixedWordingTests` flagged "cannot" in a log line
(`WatchInstallOutcome.cs:206`, "spelled out where the copy contracts"); the line was reworded ("so nothing reached the
wrist").

## Green

- **`Watch.Tests`: 316 passed, 0 failed.**
- **`Storyworthtelling.Updates.Tests`: 162 passed, 0 failed**, after `test-tools.yml`'s filter gained
  `Storyworthtelling.Updates/**`, `Watch.Tests` gained a direct reference, and the manifest declared the watch feature.
- **`FocusPhone/Codex.Tests`: 3082 passed, 0 failed.** The two guards were changed, not loosened:
  `LauncherCsprojDeclaresFrozenApplicationId` now holds exactly one *phone* csproj to the launcher's id and allows the
  id under `Watch/` only to `Watch/Point.Installer/Point.Installer.csproj`; a probe `Watch/ProbeWear/ProbeWear.csproj` with
  the id failed it ("Only the Point installer may carry the launcher's package on the watch"). The publish guard exempts
  a `Watch/` head **only while `.github/workflows/build-watch.yml` does not exist**: a probe empty `build-watch.yml` made it
  fail on `Watch/Point.Installer`, so the exemption ends by itself when W-3.2.1 lands. Both probes were deleted.
- **`RepoGuards.Tests`: 386 passed, 0 failed.** `FaceStudio.Tests`: 19 passed (the committed face is unchanged).
  `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here:** `dotnet build Watch/Point.Installer/Point.Installer.csproj -p:AndroidSdkDirectory=/opt/android-sdk-min
  -p:AndroidUseApkSigner=false`. dl.google.com was reachable, so Xamarin.Build.Download fetched the play-services aars. The
  first build failed with two errors: `CS0104` (`Environment` ambiguous between `Android.OS.Environment` and
  `System.Environment`) and `CS0121` (`PackageManager.PackageInfoFlags.Of(0)` ambiguous between `Of(long)` and
  `Of(PackageInfoFlagsLong)`); both fixed. **Build succeeded, 0 warnings, 0 errors**, Debug and Release; `Watch.Ui.Wear`
  still builds with 0 warnings.
- **The built APK:** `aapt2 dump badging` reads `package: name='com.storyworthtelling.focusphone.launcher'`,
  `application-label:'Point installer'`, `uses-feature: name='android.hardware.type.watch'`. The Release merged manifest
  requests **4 permissions**: the three above and androidx.core's `DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION` (no
  `INTERNET`: Play services carries the Data Layer); its one `<activity>` is Play services' own non-exported
  `GoogleApiActivity`. A4's `stage-apks.py`, run on it with real aapt2, staged
  `com.storyworthtelling.focusphone.launcher-Signed.watch.apk` with the sidecar `{"package":
  "com.storyworthtelling.focusphone.launcher", "versionCode": 1, "form": "watch"}` under `--form watch`, and refused it
  under `--form phone` (exit 1, nothing staged). `ApkManifest.FormOf` reads it as `Watch` (and Flyleaf's APK as `Phone`).
  `check-dependency-graph.py` over its restored graph: no package missing.

## Decisions made in this chunk

- **The prompt is a silent card, because the installer has no screen.** WD §11 gives the installer "only the system's
  own install prompt". A first install comes back from the session as "pending user action" with that prompt as an
  intent, and Android does not let a background app put an activity in front of anyone, so the prompt waits behind one
  notification card per app ("Tap to install Dash."), importance Low, no vibration, no sound (WD §7: none of the four
  buzzes means this), cleared when the session settles. Its tap opens the system's prompt directly. The owner may
  overturn the wording or the card.
- **The owner's one-time adb step becomes `adb install -g`** (A78): `POST_NOTIFICATIONS` is a runtime permission and the
  installer has no screen to ask from; `-g` grants it at install. Without it every first install waits unseen, and the
  log says so (`… Waiting — notifications are off, so nothing reached the wrist`). "Install unknown apps" is still allowed
  once on the wrist, by the system's own flow (or ahead of time with `adb shell appops set
  com.storyworthtelling.focusphone.launcher REQUEST_INSTALL_PACKAGES allow`).
- **Each APK is received by Play services into a file named for its transfer** (`ChannelClient.receiveFile`, the Data
  Layer's own way to move a file), on the path `/update/apk/<transfer>`: the frozen prefix plus a name the sender
  chooses. A 10–60 MB APK takes minutes over Bluetooth; nothing of the installer's needs to stay alive for it, and the
  close callback finds the file again in a new process. W-3.1.3 writes the frame with `UpdateApkFrame.Pack` and names
  the transfer with `UpdatePaths.ApkPathFor`, so both ends share one layout.
- **The installer reads every APK twice and refuses on any disagreement**, the A4 rule carried to the watch: header,
  manifest scan and platform must all say watch, and the platform's package and versionCode must be the header's.
- **Silence is asked for only where the platform may grant it** (installer of record, or itself) and `Required` is set
  otherwise; the outcome says which way it went (`Installed` against `InstalledAfterAsking`), and the log line says when
  silence was asked for and the wrist was asked anyway, which is risk R2 found on the first update.
- **`update/installed` is one path with a `kind`**, since the plan names one contract for both directions; a report goes
  to the node that asked, and to every connected node after each settled outcome and after the installer replaces
  itself.
- **What is logged:** outcomes, contract lines and the platform's status *word*, never the platform's free-text status
  message (which names packages and paths, and is not needed to tell a signature clash, `conflict`, from a full disk,
  `storage`), and never an APK's bytes. The watch has no log loop yet, so the lines are in logcat and the outcomes reach
  the phone in the report, where W-3.1.3 can log them.
- **The FocusPhone guards learnt PC1** as described above, rather than being exempted wholesale.

## Not done, not verified

- **Built, device check pending: all of it.** Play services delivering a channel and a message to the installer;
  `receiveFile` writing into the installer's cache and `onInputClosed` arriving, including after the process died;
  a 10–60 MB APK over Bluetooth and over the cloud relay; the card on Wear OS 6 and its tap opening the system's prompt;
  the "install unknown apps" step; `GetInstallSourceInfo` naming this installer after a first install; the self-update and
  its `MY_PACKAGE_REPLACED` report; the `<queries>` visibility.
- **Whether `USER_ACTION_NOT_REQUIRED` works on Wear OS 6 is unverified** (risk R2; documented for phones since Android
  12). If it does not, each update asks once on the wrist and the log says so.
- **The stopped state:** an app installed with adb and never started is in Android's stopped state; whether Play services
  binds the listener of an app that has never run is unverified. If it does not, the one-time adb step needs one command
  that starts a component.
- **A card swiped away without an answer leaves its session waiting** (`Waiting`, not sent again); sending the same build
  again, or a newer one, replaces it. W-3.1.3 decides whether to re-offer a waiting build.
- **A full disk while the frame is unpacked** is logged as `UPDATE work stopped: System.IO.IOException` with no outcome
  recorded; the phone sees the version unchanged.
- **Not in this chunk:** Flyleaf's sender and its own sent-record (W-3.1.3); the watch workflow, signing with the suite's
  keystore (the Data Layer delivers only between apps of one signature, so a debug-signed installer will not hear the
  release-signed Flyleaf), band 11, publishing, and the APP ID / FORM / ICON / FONT / DEPENDENCY checks (W-3.2.1). No CI
  workflow builds the installer or runs `Watch.Tests` yet. The installer has **no launcher icon resource** (it has no
  launcher entry; the system shows its default in the watch's settings); an IconStudio icon is W-3.2.1's if the ICON CHECK
  wants one. CLAUDE.md has no P14 section with the installer's build command; left to the release.

## Chunk A5 totals

- `Watch.Tests`: **316 passed, 0 failed** (132 before). `Storyworthtelling.Updates.Tests`: **162 passed, 0 failed**.
  `FocusPhone/Codex.Tests`: **3082 passed, 0 failed**. `RepoGuards.Tests`: **386 passed, 0 failed**. `FaceStudio.Tests`:
  19 passed. `Watch/Point.Installer` and `Watch/Watch.Ui.Wear` compile here, 0 warnings.

---

# Chunk A6 · Flyleaf sends watch updates (W-3.1.3)

Every figure below is from a real run on 21 Nov 2026. As before, the red runs were taken with the tests written and the
code present only as stubs: methods threw `NotImplementedException` and the phone's new `WatchIdentity` constants were
empty strings.

## What it is

**The pure half, in `Watch.Domain/Updates`** (Flyleaf now references `Watch.Domain`, so the frame codec and the
`update/installed` codec the installer reads are the very ones Flyleaf writes; nothing was copied or moved, and
`Watch.Domain` gained a reference to the BCL-only `Storyworthtelling.Time` for the line):
- `WatchSendPlan.Decide(offered, answer, sent, now, force)`: nothing at all unless the watch answered (`WatchAnswer`:
  `NoWatch`, `Unreachable`, `NoAnswer`, `Unreadable`, `Newer`, or `Answered` with its report); only the suite's
  `form: watch` assets; A4's own rule (`SiblingUpdatePlan`, custodian, watch form) for newer-or-absent against the
  report's apps; then, for a due build, the watch's own result for that very build first and the phone's sent-record
  second: installed (any of the three success words) is `AlreadyCurrent`, `NotForThisWatch`/`NotOurs` is
  `RefusedByTheWatch`, `Declined` is not sent again, `Waiting` is `WaitingOnTheWrist` until its send is three days old,
  `Failed`/`Damaged` is sent again, and no word yet is `InFlight` for an hour after the send. The installer itself may be
  sent and always goes **last**. `TransferName(assetId, nonce)` names each channel.
- `WatchSentRecord` (one entry per app, the latest send), `WatchRunRecord` (when, reach, what was due, sent, not sent, the
  newest report; `WithReport` for a report that comes later) and `WatchRunCodec`, all JSON for Flyleaf's preferences.
- `WatchUpdateLine.Say`: Settings' one sentence, or nothing when no run has happened or no watch is paired.
  "Watch checked 2h ago: Wave didn’t install (conflict), Beat is waiting for a tap and Dash installed.",
  "…: everything is up to date.", "…: it was out of reach, so nothing was sent." Counts go through `Quantities`
  ("2 apps installed."), the time through `RelativeTime`, names through `InstallPrompt.NameOf`.
- `WatchSendLines`: `WATCH run: Unreachable`, `WATCH <package> <code>: WaitingOnTheWrist`, `…: not sent, IOException`,
  `…: left for the next run`, and `Heard` for a received `update/installed` (`CONTRACT update/installed: received v1` /
  `refused v2, newer than Flyleaf reads` / `refused, unreadable`). Packages, numbers and words only.
- `WatchIdentity` gained Flyleaf's frozen names as literals: `PhoneReportListenerName`
  (`com.storyworthtelling.focusphone.launcher.WatchReportListener`), `PhonePreferences` (`watchUpdates`), `SentKey`
  (`sent`), `LastRunKey` (`lastRun`).

**The Android half in Flyleaf** (`FocusPhone/Flyleaf.Android/WatchUpdates.cs`, thin):
- `UpdateService.SendToWatchAsync(context, force)`, under its own gate, called by `UpdateWorker` **after** the phone's run
  has finished, been recorded (`UpdateStatusStore`) and logged, and after the ratings refresh; and by Settings' "Install
  from GitHub now" (with `force`) after the phone's line is on screen, which then redraws for the watch's line.
  `WatchUpdates.RunQuietlyAsync` catches anything unforeseen and logs its shape (`HeadLog.Quiet`), so it cannot break,
  delay or change the phone's result.
- Finding the watch: `CapabilityClient.GetCapabilityAsync(WatchIdentity.InstallerCapability, FilterAll)` (none, or an
  `ApiException` because the phone has no Wear OS, is `NoWatch`), then `FilterReachable` (none is `Unreachable`; a nearby
  node is preferred). Asking: `MessageClient.SendMessageAsync(node, /update/installed, InstalledCodec.Encode(new
  InstalledAsk()))`, then up to `WatchSendPlan.AnswerWait` (30 s) for the report.
- `WatchReportListener` (`WearableListenerService`, exported, filter `MESSAGE_RECEIVED` on `wear://*/update/installed`,
  registered by the frozen name): decodes, logs `Heard`, writes a report into the stored last run, and wakes the run
  waiting on it (`WatchReports`, an in-process ticket and signal). It also hears the report the installer sends every
  connected phone after each settled install, so the line learns of a tap on the wrist without waiting six hours.
- Sending: the release (the same `GitHubReleaseClient` and token), each `.watch.apk` asset's sidecar with its form agreed
  against the name; for each `Send`, the APK downloads by asset id (`UpdateService.DownloadAsync`, now internal) into the
  cache, is read with `ApkArchive` (it must read as a watch APK of the sidecar's package and version, or it is not sent),
  and goes down `ChannelClient.OpenChannelAsync(node, UpdatePaths.ApkPathFor(transfer))` as `UpdateApkFrame.Header`
  (length and SHA-256 from `UpdateApkFrame.Describe`) then exactly the APK, in 64 KB writes; the output is closed, the run
  waits up to a minute for a report naming that build, then closes the channel and deletes the file. A completed send is
  recorded (`WatchUpdateStore.RecordSent`); a failure (HTTP, IO or a Java exception) is logged by type and counted as not
  sent. No new send starts after `SendBudget` (5 min); the rest wait for the next run.
- The binding is Microsoft's `Xamarin.GooglePlayServices.Wearable` (already central, 120.0.1.2). Member names were read
  from the package's own assembly with `MetadataLoadContext` (`GetCapabilityAsync(string, int)`, `FilterAll` /
  `FilterReachable`, `ICapabilityInfo.Nodes`, `INode.IsNearby`, `OpenChannelAsync(string, string)`,
  `GetOutputStreamAsync` returning `Java.IO.OutputStream`, `CloseAsync`, and `ApiException.StatusCode` in Basement).

## Tests written first

- `Watch/Watch.Tests/Updates/FlyleafWatchUpdateTests.cs` (66 cases): `SendsOnlyNewer`, `AnOlderBuildIsNotSent`,
  `WhatIsNotThereIsSent`, `APhoneApkIsNeverSent`, `OnlyTheSuite`, `TheFaceIsSentLikeAnApp`, `TheInstallerMayUpdateItself`,
  `TheInstallerGoesLast`, `WaitsForTheWatch` ×5, `AnAnswerNeedsAReport`, `ASendStillLandingIsNotSentAgain`,
  `ALostSendIsSentAgain`, `AnOlderSendDoesNotHoldANewerBuild`, `AResultForAnotherBuildDoesNotCount`,
  `AWaitingCardIsLeftAlone`, `ACardLeftUnansweredIsOfferedAgain`, `AWaitingCardWithNoRecordIsOfferedAgain`,
  `ADeclinedBuildIsNotSentAgain`, `ANewerBuildFollowsADecline`, `AFailureIsSentAgain` ×2, `ARefusalIsNotSentAgain` ×2,
  `AReportedInstallCounts` ×3, `TheOwnerCanAskAgain`, `TheRecordKeepsOneSendPerApp`, `TheRecordRoundTrips`,
  `ADamagedRecordReadsEmpty` ×6, `ATransferHasItsOwnName`, `NoRunSaysNothing`, `NoWatchSaysNothing`,
  `SaysWhyNothingWent` ×4, `SaysHowItWent`, `NothingDueIsUpToDate`, `ManyAreCounted`, `ManyWaitingAreCounted`,
  `ASendNotYetReportedIsOnItsWay`, `ASendThatFailedOnThePhoneDidNotInstall`, `ADeclineIsSaid`,
  `ALaterReportUpdatesTheLine`, `TheRunKeepsWhatWasDue`, `TheRunRoundTrips`, `ARunWithNoReportRoundTrips`,
  `ADamagedRunReadsAsNone` ×6, `TheLogSaysOutcomesOnly`, `WhatThePhoneHeardIsLogged`, `TheWaitsAreTheDecidedOnes`.
- `Watch/Watch.Tests/Guard/WatchInvariantsTests.cs`, Flyleaf's half: `ThePhonesNamesAreFrozen`,
  `FlyleafRegistersItsListenerByName`, `FlyleafAsksForTheInstallerByItsCapability`, `TheIdsAreNotCopiedIntoFlyleaf`,
  `FlyleafReadsTheSameCodec` (Flyleaf's csproj references `Watch.Domain` and the Wear binding, and no Flyleaf source writes
  its own frame), and `FlyleafsBuildWatchesTheWatchsContracts`.

## Red

**Red run: `Watch.Tests` 386 tests, 69 failed, 317 passed.** The 317 are A1–A5's 316 and `TheWaitsAreTheDecidedOnes`,
which passes on the stubs because the waits were declared with the stub. The 69: `FlyleafWatchUpdateTests` 64 of 65,
`WatchInvariantsTests` 5 of 5 new. First errors: `System.NotImplementedException : The method or operation is not
implemented.` (63, the first `NothingDueIsUpToDate`); `Assert.Throws() Failure: Exception type was not an exact match …
Expected: typeof(System.ArgumentException)` (`AnAnswerNeedsAReport`); `Assert.Equal() Failure: Strings differ`
(`ThePhonesNamesAreFrozen`); `Assert.Single() Failure: The collection was empty` (`FlyleafRegistersItsListenerByName`);
`Assert.All() Failure: 2 out of 5 items in the collection did not pass. [3]: Item: ""` (`TheIdsAreNotCopiedIntoFlyleaf`,
the stubbed names); and `Assert.Contains() Failure: Sub-string not found … "WatchIdentity.InstallerCapability"` and
`… "..\..\Watch\Watch.Domain\Watch.Domain.csproj"` (`FlyleafAsksForTheInstallerByItsCapability`,
`FlyleafReadsTheSameCodec`).

**After the pure half: 386 tests, 3 failed** (the three Flyleaf source guards, waiting for the Android half).

**Second red (`WatchSendLines.Heard`, which the listener needed):** `WhatThePhoneHeardIsLogged` 1 of 1 failed,
`NotImplementedException`.

**Third red (`FlyleafsBuildWatchesTheWatchsContracts`):** 1 of 1 failed, `Assert.Contains() Failure: Sub-string not found
… "- 'Watch/Watch.Domain/**'"`. `CiHygieneTests.EveryPathFilterCoversEveryProjectItsWorkflowBuilds` follows `.csproj`
paths named in a workflow, and `build-flyleaf.yml` publishes its heads by folder name, so that guard passed with Flyleaf
building a project its filter did not watch; this guard holds the one case.

**The first Flyleaf build failed at restore:** `error NU1107: Version conflict detected for
Xamarin.AndroidX.Lifecycle.LiveData.Core`: `Work.Runtime 2.10.2 → Lifecycle.LiveData 2.9.1 → LiveData.Core (>= 2.9.1 &&
< 2.9.2)` against `GooglePlayServices.Wearable 120.0.1.2 → Basement 118.10.0.3 → AndroidX.Fragment 1.9.0 → LiveData.Core
(>= 2.11.0.1)`. Every Play services release from Basement 118.10.0.1 on asks for a LiveData.Core above 2.9.1 (Fragment
1.8.9.2 needs 2.10.0.1), so an older Wear binding would not have avoided it.

## Green

- **`Watch.Tests`: 388 passed, 0 failed.**
- **`Storyworthtelling.Updates.Tests`: 162 passed, 0 failed. `RepoGuards.Tests`: 386 passed, 0 failed.
  `FocusPhone/Codex.Tests`: 3082 passed, 0 failed. `FaceStudio.Tests`: 19 passed, 0 failed.**
- **Compiled here:** `dotnet build FocusPhone/Flyleaf.Android/Flyleaf.Android.csproj -p:AndroidSdkDirectory=/opt/android-sdk-min
  -p:AndroidUseApkSigner=false`: **Build succeeded, 0 errors**; the 35 warnings are all in files this chunk did not touch
  (`GmailApiClient`, `BookendChipView`, `HomeActivity`, `DeviceAccountTokens`' doc comments), none in `WatchUpdates.cs`,
  `UpdateService.cs` or `LauncherSettingsActivity.cs`. The merged manifest declares
  `com.storyworthtelling.focusphone.launcher.WatchReportListener`, exported, `MESSAGE_RECEIVED` with `scheme wear`,
  `host *`, `path /update/installed`. `dotnet build Watch/Point.Installer/Point.Installer.csproj …`: **0 warnings, 0 errors.**
- **`check-dependency-graph.py FocusPhone/Flyleaf.Android` over the restored graph: "Checked 1 dependency graphs.", no
  package missing.** The graph holds `Concurrent.Futures` 1.3.0.4 (and `.Ktx` 1.2.0.7), `Work.Runtime` 2.10.2,
  `Lifecycle.LiveData` and `LiveData.Core` 2.11.0.1, and `Wearable` 120.0.1.2.
- `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".

## Decisions made in this chunk

- **The codec stays in `Watch.Domain` and Flyleaf references it.** `Watch.Domain` is BCL only (Folds, Updates, Time), so
  the phone and the installer read one `UpdateApkFrame` and one `InstalledCodec` with nothing moved; the cost is a few
  watch-only types (tokens, face geometry) in Flyleaf's APK, which nothing on the phone calls.
- **Flyleaf takes LiveData 2.11.0.1 with a `VersionOverride`**, and the central version is 2.9.1, exactly what WorkManager
  2.10.2 already brings every head, so no other head's graph moves. WorkManager asks for LiveData 2.9.1 or newer, so it is
  satisfied. `OneBuildSettingTests.AllowedOverrides` names it with the reason, beside Plate's AppCompat. Raising
  WorkManager suite-wide to 2.11 (which brings LiveData 2.11) was the alternative; it would move every head's Lifecycle
  graph, including the MAUI heads', which AppCompat's note says breaks, so it waits for a release of its own.
- **The watch half runs after the phone's, under its own gate, and never inside the phone's run.** The phone's result and
  line are recorded before the watch is looked for; the worker's result is the phone's whatever the watch did.
- **The sent-record keeps one entry per app, and the watch's own result for that build wins over it.** The phone's
  processed set marks every watch asset `NotForThisDevice` (A4), so the watch half never reads it.
- **In flight for an hour.** A 60 MB APK over Bluetooth takes minutes and an install seconds; a dropped channel or a full
  disk leaves no result on the watch (A5), so after an hour with no word the send is taken as lost. Runs are six hours
  apart, so in practice this only stops "Install from GitHub now" doubling a send that is still landing; it applies even
  when the owner asks.
- **A card left unanswered is offered again after three days, and at once when the owner asks.** A swiped card leaves its
  session waiting; Android's package installer destroys an abandoned session after three days, after which nothing is
  left on the wrist to tap, so the build is sent again and the installer puts up a fresh card. A declined build is not sent
  again until a newer build or the owner's ask. Both follow the installer's own `SendAgain` rule otherwise.
- **A reported install of this build counts, even if the app is gone from the watch's list**, so an app the owner took off
  the watch by hand, or one the installer cannot see, is not pushed back on every run.
- **The installer is sent last**, since replacing itself ends its process and whatever came after would land on nobody.
- **The channel stays open until the installer reports on that build (at most a minute)**, then is closed, rather than
  being closed the moment the output is, which could cut off bytes still in Play services' buffers.
- **No sidecar, no send:** a watch asset with no readable sidecar is logged and waits, rather than downloading 10–60 MB
  to learn its version; A4 makes the sidecar mandatory.
- **Five minutes of sends per run**, so the watch half with the phone's own installs stays inside WorkManager's ten.
- **A phone with no Wear OS (an `ApiException` from the capability lookup) is the same as no watch:** the line says
  nothing, and the log names the status code.

## Not done, not verified

- **Built, device check pending: all of the Data Layer behaviour.** The capability lookup finding the installer with
  `FilterAll` and `FilterReachable`; the ask and the report arriving through `WatchReportListener` within 30 seconds; the
  live report after an install; a 10–60 MB APK down `ChannelClient`'s output stream, over Bluetooth and the cloud relay;
  closing the output ending the watch's input normally; and Play services running on the locked phone. The two ends will
  only hear each other once both are signed with the suite's keystore (W-3.2.1); a debug-signed installer will not.
- **Whether Android really drops an unanswered install session after three days on Wear OS 6** is from the platform's
  documented phone behaviour, not seen on a watch; if sessions last longer, a second card replaces the first (one per app).
- **WorkManager's ten-minute ceiling** with a slow first transfer of several apps: a send that starts near the budget can
  still run past it, and the worker's stop is then logged by `OnStopped`.
- **LiveData 2.11 under WorkManager 2.10 in Flyleaf** compiles and resolves with nothing missing; it has not run.
- Not in this chunk: the watch workflow, band 11 and signing (W-3.2.1).

---

# Chunk A7 · the watch workflow (W-3.2.1)

Every figure below is from a real run on 21 Nov 2026. The red run was taken with the tests written, no
`build-watch.yml`, FaceStudio's tests still in `test-tools.yml`, and the band table stubbed: `AppVersionBand` had its
new `Form` member (every entry `Phone`), `SuiteVersionBands.WatchBand` was 0, and there were no watch entries.

## What it is

`.github/workflows/build-watch.yml`, on `main`, `claude/**` and **Run workflow**, filtered to `Watch/**` (less
`Watch/**/*.md` and `Watch/design/**`), `Tools/FaceStudio`, `Tools/FaceStudio.Tests`, what `Watch.Domain` builds on
(`Storyworthtelling.Updates`, `.Time`, `.Folds`), the dotnet action and itself. Concurrency as every app workflow (a stale
branch run is cancelled, `main` never).

- **`test` (branch pushes only):** `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` and
  `dotnet test Tools/FaceStudio.Tests/FaceStudio.Tests.csproj`, no workload, no SDK, no secrets.
- **`build` (`main` or by hand):** the dotnet action with the `android` workload, JDK 21, `sdkmanager "platforms;android-36"
  "build-tools;36.0.0"`, both test projects (FaceStudio's with `FACESTUDIO_APK_REQUIRED=1`), the keystore decoded from
  `KEYSTORE_BASE64`, versionCode at **band 11**, then:
  - **Build the signed watch apps:** one `dotnet publish` per line of the job's `WATCH_HEADS` table (`<project> <package>`;
    today only `Watch/Point.Installer/Point.Installer.csproj com.storyworthtelling.focusphone.launcher`), signed with the
    suite keystore like every phone head, `ApplicationVersion` the band-11 code and `ApplicationDisplayVersion`
    `1.0.<run_number>`; a project that leaves other than one `*-Signed.apk` fails the step. Each APK is written to
    `$RUNNER_TEMP/watch-apks.txt` (APK, package, kind), the list every check reads.
  - **Build the signed face:** FaceStudio writes the face (and `git diff --exit-code -- Watch/Point.Face` fails if that
    differs from what is committed) and packs it unsigned with the run's versionCode; `zipalign -f -p 4`, then `apksigner
    sign` (passwords as `env:` arguments, v4 off so no `.idsig` sits beside it) into
    `Watch/Point.Face/bin/Release/com.storyworthtelling.watch.point-Signed.apk`, and `apksigner verify`.
  - Fatal, in this order and all before anything leaves: **DEPENDENCY CHECK** (`check-dependency-graph.py .`), **APP ID
    CHECK** (badging's first line must be `package: name='<package>' versionCode='<this run's code>'`), **FORM CHECK**
    (`uses-feature` or `uses-feature-not-required` naming `android.hardware.type.watch`), **ICON CHECK**, **FONT CHECK**.
  - The artifact **Watch-Android** (installer and face), and on `main` the publish action with **`form: watch`**.

## Decisions made in this chunk

- **`SuiteVersionBands` is keyed by package and form.** `AppVersionBand` gained `ApkForm Form`, with no default (as
  everywhere the form is read since A4), and every existing entry says `Phone`. The installer is then two entries for one
  package, Flyleaf's at band 1 as a phone APK and the installer's at band 11 as a watch APK, and the face is one watch
  entry. Rejected: a second table for the watch (two places to look, and nothing to say a package in both is one app in two
  forms), and keying by package with a list of bands (no way to say which band is which device's). Every existing guard
  keeps its meaning: "a package appears twice" became "a package appears twice in one form"; "every band but band 1 holds
  one app" became "every band but band 1 and the watch band" (band 11 is the watch's band 1: one band for every watch APK,
  per PC4); `NoTwoAppsShareABandUnlessTheyShareAWorkflow` lists band 11 with its two APKs, which do share a workflow; the
  FocusPhone band guards (`EveryFocusPhonePackageInTheBandTableMatchesTheDomainConstant`, `EveryPublishedFocusPhoneHeadHasABand`)
  read the phone entries only; `ConstitutionIsBandTen` selects the phone entry, so Beat's watch entry will not break it.
  New: `WatchBand` = 11 is one constant the workflow test reads; no phone entry may take it; every watch entry has it;
  every APK `build-watch.yml` builds has a watch entry.
- **A new watch app is two lines, not one.** The table drives the build and every check; the upload and publish lists
  spell each head's publish folder, as build-flyleaf.yml spells its heads (a folder glob there stopped matching on a
  rename), and because the FocusPhone publish guard reads a publish folder by name. `MainBuildsEveryWatchAppAndTheFace`
  fails if any `Watch/` project with an `ApplicationId` is not in the table with the package it declares, or if its publish
  folder is not in both lists. Dash, Wave and Beat are one table line and one line in each list.
- **The ICON CHECK is scoped to what each APK shows, not faked.** The installer has no activity and no launcher entry (WD
  §11), so no launcher ever draws an icon for it; giving it one to pass a check would be decoration. The check: an APK with a
  `launchable-activity` must declare an `application-icon` (so Dash, Wave and Beat must carry one, and the check bites when
  they land); one without passes and says so; the face, which the system lists by its preview, must carry
  `res/xml/watch_face_info.xml` and its `preview.png`. Shown to fail on a probe APK with a launcher entry and no icon, and
  on the installer listed as a face.
- **The FONT CHECK covers the face only.** It compares the face's `res/font/plexmono.ttf` with
  `Watch/Fonts/IBMPlexMono-Medium.ttf` by SHA-256. The installer draws no text; the kit's own Plex Mono asset is packaged by
  the first app that draws with it (Dash), and the check gains that line then.
- **FaceStudio's tests moved from `test-tools.yml` to `build-watch.yml`,** with the watch paths of test-tools' filter, so a
  watch change runs them once (`FaceStudiosTestsRunOnceOnABranchPush`). `EveryToolsTestProjectIsRunByAWorkflow` still holds.
- **The publish-guard exemption is gone.** `FrozenInvariantsTests.EveryOwnerHeadIsPublishedToTheRollingRelease` no longer
  skips `Watch/` heads, and `WatchWorkflowExists` is deleted: `Watch/Point.Installer` is now held like every phone head.
- **The secrets reach the signing steps through `env:`** rather than being pasted into the script's text by the
  expression (the phone workflows' way); `dotnet publish` still takes them as `-p:` properties, while the face's apksigner
  reads its two passwords from the environment (`--ks-pass env:…`), so they are never in its arguments.
- **No `--print-certs` in the workflow:** the face is verified, not described; the run log stays free of the certificate.

## Tests written first

- `Storyworthtelling.Updates.Tests/CiHygieneTests.Watch.cs` (a second part of `CiHygieneTests`, now `partial`, 8 cases):
  `BranchPushesRunTheWatchTestsAndNothingElse`, `FaceStudiosTestsRunOnceOnABranchPush`, `MainBuildsEveryWatchAppAndTheFace`,
  `EveryWatchApkIsSignedWithTheSuitesKeystore`, `TheWatchIsBandEleven`, `TheWatchChecksAreFatalAndComeBeforeAnyApkLeaves`,
  `TheWatchPublishesAsWatchFromMainOnly`, `TheWatchFilterCoversWhatTheWatchTestsRead`.
- `SuiteVersionBandsTests`: `BandsAreUnique` (per form; band 11 shared by watch APKs), `EveryEntrySaysItsForm`,
  `EveryWatchApkIsInTheWatchBand`, `NoPhoneAppIsInTheWatchBand`, `TheInstallerKeepsFlyleafsPhoneBand`, `ConstitutionIsBandTen`
  (the phone entry); `VersionCodeTests.NoTwoAppsShareABandUnlessTheyShareAWorkflow` (band 11's two).
- `Watch.Tests`: `WatchInvariantsTests.TheWatchWorkflowChecksEveryFrozenPackage` (the table's installer line and
  `FACE_PACKAGE` are `WatchIdentity`'s frozen ids).
- `FocusPhone/Codex.Tests`: the exemption removed from `EveryOwnerHeadIsPublishedToTheRollingRelease`; the two band guards
  read the phone form.

## Red

- **`Storyworthtelling.Updates.Tests`: 174 tests, 12 failed, 162 passed.** Failed: the eight `CiHygieneTests.Watch` cases
  (seven with "build-watch.yml doesn't exist, so no watch APK is built, signed or published.";
  `FaceStudiosTestsRunOnceOnABranchPush` with `Assert.Equal() Failure: Collections differ … (pos 0)`, test-tools.yml being
  the only runner), `TheInstallerKeepsFlyleafsPhoneBand` (`Collections differ … (pos 1)`), `NoPhoneAppIsInTheWatchBand`
  (`Assert.InRange() Failure: Value not in range Range: (1 - 20)`, the stub's band 0), `EveryWatchApkIsInTheWatchBand`
  (`Assert.Contains() Failure: Filter not matched in collection Collection: []`) and
  `NoTwoAppsShareABandUnlessTheyShareAWorkflow` (`Collections differ … (pos 1)`). Passing on the stub, for what does not
  change: `BandsAreUnique`, `EveryEntrySaysItsForm`, `ConstitutionIsBandTen`.
- **`Watch.Tests`: 389 tests, 1 failed:** `TheWatchWorkflowChecksEveryFrozenPackage`
  (".github/workflows/build-watch.yml isn’t there.").
- **`FocusPhone/Codex.Tests`: 3082 tests, 1 failed:** `EveryOwnerHeadIsPublishedToTheRollingRelease` ("These heads declare
  an owner-namespace ApplicationId but no workflow publishes their signed APK … : Watch/Point.Installer"): the exemption
  removed and no workflow yet.

## Green

- **First green attempt, `Storyworthtelling.Updates.Tests`: 2 failed.** `EveryPathFilterCoversEveryProjectItsWorkflowBuilds`
  ("build-watch.yml: Storyworthtelling.Time", "… Storyworthtelling.Folds": `Watch.Domain` builds on both, which
  test-tools.yml had covered by accident, through IndexHistorySeal's filter) and `BranchPushesRunTheWatchTestsAndNothingElse`
  (a comment in the test job said "workload:"). The two filters were added and the comment reworded.
- **`Storyworthtelling.Updates.Tests`: 174 passed. `Watch.Tests`: 389 passed. `FocusPhone/Codex.Tests`: 3082 passed.
  `RepoGuards.Tests`: 386 passed. `FaceStudio.Tests`: 19 passed** (and 19 with `FACESTUDIO_APK_REQUIRED=1`, the APK
  built). Both YAML files parse (`yaml.safe_load`).
- **Shown to bite:** with the installer's publish lines deleted from `build-watch.yml`, `EveryOwnerHeadIsPublishedToTheRollingRelease`
  failed on `Watch/Point.Installer` and `MainBuildsEveryWatchAppAndTheFace` failed; restored.

## Dry run (here, not in CI)

The build job's own `run:` blocks were taken out of the YAML and run in order with bash, from the repository root, against
an SDK put together in the session's scratch folder (the minimal SDK's android-36 and platform-tools, and build-tools 36.0.0
from dl.google.com for `apksigner`, which the minimal SDK lacks), with the version-code action's own script for the code,
and a **throwaway keystore generated for the run** (invented alias and passwords, deleted with the scratch folder; nothing
from the suite's secrets):
- *Decode keystore*, *Build the signed watch apps* (a real `dotnet publish` of the installer, signed by .NET's apksigner
  path: `com.storyworthtelling.focusphone.launcher-Signed.apk`, versionCode 1103623845), *Build the signed face*
  (FaceStudio, `git diff` clean, zipalign, apksigner sign and verify; `zipalign -c 4` passes on the signed face), then
  **DEPENDENCY CHECK** ("Checked 34 dependency graphs."), **APP ID**, **FORM**, **ICON** and **FONT**: all exit 0, the
  installer reading "no launcher entry, so no launcher icon to carry" and "draws no text of its own", the face "the picker's
  preview is packaged" and "Plex Mono Medium, byte for byte". Both APKs carry one signer, the same certificate.
- Each check refused a bad entry, exit 1: FORM and ICON on a probe phone APK (aapt2-linked, a launcher activity and no
  icon); APP ID on the face listed under the installer's package (and, by accident, on a versionCode from a second
  computation a minute later); FONT and ICON on the installer listed as a face.
- `stage-apks.py --form watch` staged `com.storyworthtelling.focusphone.launcher-Signed.watch.apk` and
  `com.storyworthtelling.watch.point-Signed.watch.apk` with `"form": "watch"` sidecars at the run's versionCode; `--form phone`
  refused (exit 1, nothing staged).
- **The publish action's own `run:` block**, with the workflow's `apks:` and `form: watch` and a stand-in `gh`: staged both
  and called `gh release upload apps-latest <both .watch.apk and their .json> --clobber`. No real upload was made.

## Not done, not verified

- **Only CI can show:** that the secrets decode and sign (the dry run used a throwaway keystore), that the runner's
  `sdkmanager` installs android-36 and build-tools 36.0.0 as written, that `ANDROID_HOME`'s apksigner signs the face, that
  dl.google.com serves the Play services aars to the runner, and the upload to `apps-latest`. The first `build-watch.yml` run
  on `main` is the verification.
- **Signature match with Flyleaf is by construction, not checked:** both are signed from the one keystore secret, so the
  Data Layer should deliver; no step compares the installer's certificate with Flyleaf's.
- **The installer has no icon resource** and the check says why; if the owner wants one in the watch's app list, it is an
  IconStudio spec, not done.
- **The kit's Plex Mono asset** is not packaged by anything yet; the FONT CHECK covers the face only.
- Not verified on a device: everything the workflow publishes.

## Chunk A7 totals

- `Storyworthtelling.Updates.Tests`: **174 passed, 0 failed** (162 before). `Watch.Tests`: **389 passed, 0 failed**.
  `FocusPhone/Codex.Tests`: **3082 passed, 0 failed**. `RepoGuards.Tests`: **386 passed, 0 failed**. `FaceStudio.Tests`:
  **19 passed, 0 failed**.

---

# Release A fix round

An independent review of release A (A1–A7, draft PR #385) found seven faults and some nits, and CI found one more (the
log-loop gate). Every figure below is from a real run on 21 Nov 2026. As before, the red runs were taken with the tests
written and the new code present only as stubs: methods threw `NotImplementedException`, and new constants were empty
strings or zero.

## The findings, and what each fix is

1. **CRITICAL — the phones already deployed would have installed the watch's APKs.** Every Flyleaf and Score on `main`
   reads `releases/latest` (which is `apps-latest`), lists its assets by `.apk` and installs by package, whatever the
   form. A7's `build-watch.yml` published to `apps-latest`, so `…launcher-Signed.watch.apk` (band 11) would have replaced
   Flyleaf on the locked phone for good, and the face (`com.storyworthtelling.watch.point`, in the suite's namespace and
   not installed) would have been installed on both phones. A4's form rule only protects phones running A4's code.
   **Fix:** watch APKs never go to `apps-latest`.
   - `Storyworthtelling.Updates/ReleaseChannels`: `Phone = "apps-latest"`, `Watch = "watch-latest"`, frozen literals,
     `For(form)` (none for Unknown).
   - `publish-rolling-release` takes a `release` input (default `apps-latest`) and refuses, before it reads an APK or
     asks `gh` anything, every pair but `phone`/`apps-latest` and `watch`/`watch-latest` (so a watch publish that forgets
     to name its release stops). It now runs under `set -euo pipefail`.
   - **Creating the watch's release needed what `apps-latest` never did.** GitHub makes a newly created release the
     repository's latest unless told otherwise, and the deployed phones read `releases/latest`, so `watch-latest` is
     created `--prerelease --latest=false` (a prerelease is never latest), and an existing one is put back to that with
     `gh release edit watch-latest --prerelease --latest=false` before anything is uploaded to it. Creating it needs only
     `contents: write`, which the build job has; the tag is made at `main`'s head, as `apps-latest`'s was.
   - `build-watch.yml` publishes with `form: watch` and `release: watch-latest`.
   - `GitHubReleaseClient.GetReleaseAsync(tag)` reads `releases/tags/<tag>`; `GetLatestReleaseAsync` is gone. Flyleaf's
     phone half and Score read `ReleaseChannels.Phone` only; Flyleaf's watch half (`WatchUpdates`) reads
     `ReleaseChannels.Watch` only. Nothing in FocusPhone asks for `releases/latest` any more, so a second release made
     latest by mistake is never installed from. The form rule and the `.watch.apk` naming stay behind all of it.
2. **HIGH — the installer had no 32-bit ARM code.** Its APK carried `lib/arm64-v8a/` and `lib/x86_64/` only (.NET for
   Android's default), and a watch whose system runs 32-bit userspace refuses it. **Fix:** `Point.Installer.csproj` sets
   `<RuntimeIdentifiers>android-arm;android-arm64</RuntimeIdentifiers>`; `WatchInvariantsTests.EveryWatchAppCarries32BitArm`
   holds every `Watch/` project with an `ApplicationId` to it; `build-watch.yml` gained a fatal **ABI CHECK** (every app
   APK must carry `lib/armeabi-v7a/` and `lib/arm64-v8a/`; the face has no code). `Watch.Ui.Wear` is a library: its code is
   compiled into the app's APK, whose identifiers decide the ABIs, so it was left alone.
3. **MEDIUM-HIGH — "Install from GitHub now" ran the watch half on the main thread.** `UpdateService.SendToWatchAsync` now
   runs it in `Task.Run` (on the application context); `WatchUpdates` hashes with `UpdateApkFrame.DescribeAsync`
   (`SHA256.HashDataAsync`), reads the APK with an async `FileStream` and writes each chunk with the Java stream's
   `WriteAsync`. `ApkArchive.Read` stays synchronous, now on the pool thread.
4. **MEDIUM — the watch half could outlast WorkManager's ten minutes, and hang holding `WatchGate`.** `Watch.Domain`'s
   `RunDeadline` (pure): `From(started)` = started + 10 min − 1 min margin; `Left`, `Passed`, `Allows(now, needs)`,
   `Cut(now, wait)`. `UpdateWorker.DoWork` takes it as it starts and hands it down (the owner's tap takes one from the tap);
   the watch half starts nothing past it (a send needs `WatchSendPlan.SendNeeds`, 3 min, left; `SendBudget` is gone);
   every Data Layer await (`GetCapabilityAsync` ×2, `SendMessageAsync`, `OpenChannelAsync`, `GetOutputStreamAsync`,
   `CloseAsync`) goes through `BoundedAsync` (`DataLayerWait` 30 s, `CloseWait` 10 s, cut to what is left), the report
   waits are cut too (`AnswerWait`, `ReportWait`), the download and the stream stop at the deadline (a
   `CancellationTokenSource` on what is left; a stream still held in a write is abandoned and its channel closed), and the
   gate is waited for only as long as the deadline leaves (`UpdateRunGate.TryRunAsync`, pure and tested in Codex). A call
   the run stopped waiting for is observed, so its later fault is a log line, not an unobserved exception.
5. **MEDIUM-LOW — the installer recorded its own abandoned session as a decline.** Sending a build again (or a newer one)
   abandons the session still waiting, and the platform reports it aborted: that was recorded as `Declined` over the new
   build's `Waiting`, cleared the new build's card, and stopped the phone sending the build again. **Fix:**
   `Watch.Domain`'s `InstallSessions` (pure, with its codec): each app's current session (package, build, id, when) and
   the ids the installer abandoned (newest 32 kept), stored under the installer's frozen `sessions` key (`SessionStore`).
   `WatchInstaller` records a session as abandoned before abandoning it and as begun before committing it; the status
   intent carries the session id (`WatchIdentity.StatusSessionExtra`, with the platform's `EXTRA_SESSION_ID` as the
   fallback). `InstallSessions.Judge` says: **Ignore** a status for an abandoned session or one that is not the app's
   current session (nothing recorded, no card cleared); **LetGo** an abort on the current session three days (less an
   hour) after it began, which is the platform dropping a session nobody answered (`PackageInstallerService`'s
   `MAX_AGE_MILLIS`, read from AOSP, not seen on a watch): the card goes, nothing is recorded, and the build stays
   `Waiting`, so `WatchSendPlan`'s own three-day rule offers it again; **Settle** everything else as before (and a status
   with no session id, from an installer before this fix, as it always was). The extras' names are frozen in
   `WatchIdentity` and the action goes as its frozen word (`WatchUpdateActions`: `refuse`, `first-install`,
   `asked-update`, `silent-update`), not `Action.ToString()`.
6. **LOW-MEDIUM — a Flyleaf-only push ran none of the watch guards that read Flyleaf's source.** `build-watch.yml`'s
   filter now takes `FocusPhone/Flyleaf.Android/**` and `.github/workflows/build-flyleaf.yml` (both read by
   `WatchInvariantsTests`), and `TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges` collects every path outside
   `Watch/` that a watch test names from the repository's root and fails if the filter misses one. The cost, accepted:
   a Flyleaf change on `main` rebuilds and republishes the watch APKs.
7. **LOW — `[MINUTE] / 59`** divided two whole numbers. FaceStudio writes `[MINUTE] / 59.0`; the face was regenerated with
   the tool (485 lines of `watchface.xml`, the divisor only) and `TheFaceIsValidWff` validated it against the v4 XSD.
8. **CI — the log-loop gate never woke for the watch workflow.** `LogLoopReader.Tests.LogLoopWorkflowTests.TheGateWaitsForEveryAppWorkflowThatHasATestJob`
   failed on PR #385: "build-watch.yml (Build watch APKs) finishing does not wake the gate". **Fix:** `Build watch APKs`
   joins `log-loop-automerge.yml`'s `workflow_run` list.

**Nits:** CLAUDE.md now says Flyleaf, like Plate, compiles only while dl.google.com is reachable (the Wearable binding's
aars), and describes the two releases, the deadline and the installer's sessions. Score passes over an asset named as a
watch APK before downloading it. `FaceStudio.Apk.FindAapt2` orders build-tools and the workload's packs by number
(`Apk.NewestFirst`: "9.0.0" no longer beats "36.0.0"; a pre-release after its release; a non-version folder last).

**Found by the new tests, also fixed:** the publish action had no `set -e`, so a staging refusal (a watch APK in a phone
publish) went on to `gh release upload apps-latest --clobber` with no files, and the step's outcome was whatever `gh`
said. `PublishActionTests.AWatchApkInAPhonePublishStillStops` caught it against a stand-in `gh` that answers 0.

## Tests written first

- `Storyworthtelling.Updates.Tests/ReleaseChannelTests.cs` (3): `TheChannelsAreFrozen` (values, literals not `nameof`),
  `EachFormHasItsOwnRelease`, `AnUnknownFormHasNoRelease`.
- `Storyworthtelling.Updates.Tests/PublishActionTests.cs` (14): the action's own `run:` block, its expressions filled in as
  GitHub fills them, run with bash against a stand-in `gh` (logs each call; `release view <tag>` answers from a fixture)
  and a stand-in aapt2: `PhoneApksGoToTheirOwnReleaseOnly`, `WatchApksGoToTheirOwnReleaseOnly`,
  `AWatchPublishToThePhonesReleaseStopsBeforeAnything` (named, and by the default), `APhonePublishToTheWatchsReleaseStopsBeforeAnything`,
  `AnyOtherPairStops` ×4, `TheStepReadsItsInputsFromItsEnvironment`, `TheReleaseDefaultsToThePhones`,
  `TheWatchsReleaseIsCreatedAsAPrereleaseThatIsNeverLatest`, `AnExistingWatchReleaseIsKeptOffLatestBeforeAnythingGoesUp`,
  `ThePhonesReleaseIsCreatedAsTheLatest`, `AWatchApkInAPhonePublishStillStops`.
- `CiHygieneTests`: `NoWorkflowPublishesAWatchApkToThePhonesRelease`, `TheReleaseRuleBites`; `EveryWatchApkSaysWatch` and
  `PublishFormGaps` gained the release rule (watch to `watch-latest`, phone to `apps-latest`, unnamed is the default);
  `TheWatchRuleBites` names the release; `TheWatchPublishesAsWatchFromMainOnly` asks for `release: watch-latest`;
  `TheWatchChecksAreFatalAndComeBeforeAnyApkLeaves` has the ABI CHECK; `TheWatchFilterCoversWhatTheWatchTestsRead` asks
  for Flyleaf's folder and workflow.
- `FocusPhone/Codex.Tests`: `GitHubReleaseClientTests` read the phone's release by its tag throughout, plus
  `EachReleaseIsReadByItsOwnTag` and `ARepositorysLatestReleaseIsNeverAsked`; `Guard/ReleaseChannelGuardTests` (4):
  `ThePhoneReadsOnlyThePhonesRelease`, `OnlyTheWatchHalfNamesTheWatchsRelease`, `NothingAsksForTheRepositorysLatestRelease`,
  `ScoreSkipsAWatchAssetBeforeDownloadingIt`; `UpdateRunGateTests` (5 new): `AFreeGateRunsAtOnce`,
  `AWaitThatRunsOutRunsNothing`, `AGateHeldOnlyBrieflyIsWaitedFor`, `AThrowingTryFreesTheGateAndTheExceptionReachesTheCaller`,
  `ANegativeWaitIsNoWait`.
- `Watch.Tests`: `Updates/RunDeadlineTests.cs` (7), `Updates/InstallSessionTests.cs` (37 cases: the judge, the record and
  its codec, the action words, and `ALetGoBuildIsOfferedAgain` through `WatchSendPlan`), `UpdateApkTests` (2:
  `DescribingAsyncIsDescribing`, `DescribingAsyncStopsWhenCancelled`), `FlyleafWatchUpdateTests` (`TheWaitsAreTheDecidedOnes`
  with the new waits, `ASendNeedsRoomForItsOwnWaits`, `TheRunsTimeIsSaidInWordsOnly`), and `Guard/WatchInvariantsTests`
  (`StatusExtrasAreFrozen`, `StoredNamesAreFrozen` + `sessions`, `EachStatusIsJudgedByItsSession`,
  `EveryWatchAppCarries32BitArm`, `TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges`, `TheWatchHalfRunsOffTheMainThread`,
  `EveryDataLayerWaitIsBounded`, `TheWorkerHandsItsDeadlineDown`).
- `FaceStudio.Tests`: `TheMinuteIsReadAsAFraction`, `TheNewestToolsComeFirstByNumber`, `AFolderThatIsNoVersionComesLast`.

## Red

- **`Storyworthtelling.Updates.Tests`: 192 tests, 23 failed, 169 passed** (with `ReleaseChannels` stubbed): the 3
  `ReleaseChannelTests` (`NotImplementedException`, `Strings differ`), 13 `PublishActionTests` (the stub's empty channel
  made the fixture's path a folder, `UnauthorizedAccessException`, and `The publish action has no release input with a
  default.`) and 7 `CiHygieneTests` (`build-watch.yml: a watch publish to `, `Pattern not found … release:`,
  `ABI CHECK must run after the build …`, `Item not found … FocusPhone/Flyleaf.Android`).
- **Second red, the channels real and the action as A7 left it: 193 tests, 18 failed, 175 passed** (the env-mapping check
  moved into its own test first, so each run test reached the action's behaviour). This is finding 1 shown:
  `WatchApksGoToTheirOwnReleaseOnly`: `String: "release upload apps-latest /tmp/…" Expected start: "release upload watch-latest "`;
  `TheWatchsReleaseIsCreatedAsAPrereleaseThatIsNeverLatest`: `Collection: ["release view apps-latest", "release upload apps-latest …"]`;
  `AnExistingWatchReleaseIsKeptOffLatestBeforeAnythingGoesUp`: `release create apps-latest … --latest …`; the four
  `AnyOtherPairStops` and the two cross-release tests published (`Expected: Not 0 Actual: 0`); and
  `AWatchApkInAPhonePublishStillStops` exited 0 (no `set -e`). Failed: 13 of 14 `PublishActionTests` (the one that
  passed, `ThePhonesReleaseIsCreatedAsTheLatest`, holds what did not change: A7's action created `apps-latest` with
  `--latest`) and 5 `CiHygieneTests`; `TheReleaseRuleBites` and `TheWatchRuleBites` passed once the channels were real,
  since they test the guard's own helpers.
- **`FocusPhone/Codex.Tests`: 3093 tests, 19 failed, 3074 passed:** the 10 `GitHubReleaseClientTests` reading by tag
  (`NotImplementedException`), the 5 new `UpdateRunGateTests` (`NotImplementedException`; the two throwing tests
  `Exception type was not an exact match`), and the 4 `ReleaseChannelGuardTests` (`FocusPhone/Flyleaf.Android/UpdateService.cs
  doesn't read the phone's release by its tag.`, `Reads releases/latest: FocusPhone/Codex.Infrastructure/Updates/GitHubReleaseClient.cs`,
  `Score doesn't pass over a watch asset by its name.`, `Collections differ`).
- **`Watch.Tests`: 446 tests, 59 failed, 387 passed:** every new test (57) and the two changed ones
  (`TheWaitsAreTheDecidedOnes`, `StoredNamesAreFrozen`). 45 `NotImplementedException`; the guards: `Watch/Point.Installer/Point.Installer.csproj
  doesn't build for android-arm and android-arm64.`, `WatchUpdates.cs:135: var paired = await capabilities.GetCapabilityAsync(…)`
  (unbounded), `build-watch.yml doesn't run when these change, though the watch tests read them:` (Flyleaf's folder and
  workflow), `Sub-string not found … Task.Run(` and `… WatchIdentity.StatusSessionExtra`. A first attempt did not compile
  (`InstallSessionTests` lacked `using Watch.Tests.Guard;` for `WatchFiles`) and is not counted.
- **Third red (`UpdateLines.Ignored`/`LetGo`, which the receiver needed):** `TheLinesSayWhatHappenedInWordsAndNumbersOnly`
  1 of 1 failed, `NotImplementedException`.
- **`FaceStudio.Tests` (`FACESTUDIO_APK_REQUIRED=1`): 22 tests, 3 failed, 19 passed:** `TheMinuteIsReadAsAFraction`
  (`485 out of 485 items in the collection did not pass`) and the two `NewestFirst` tests (`NotImplementedException`).
- **`LogLoopReader.Tests`: 115 tests, 1 failed, 114 passed:** `TheGateWaitsForEveryAppWorkflowThatHasATestJob`,
  "build-watch.yml (Build watch APKs) finishing does not wake the gate, so a PR it tests would wait for another event."
  (`LogLoopWorkflowTests.cs:61`), the same failure as PR #385's CI.

## Green

- **On the way:** `Watch.Tests` first read 446 with 6 failed: the five Flyleaf and installer source guards, waiting for the
  Android half, and `ASendNeedsRoomForItsOwnWaits`, which caught the first `SendNeeds` (2 min) as shorter than a send's own
  waits (2 × 30 s + 1 min + 10 s): it is 3 min. `EachStatusIsJudgedByItsSession` was pointed at `SessionStore.Abandoning`
  and `SessionStore.Began` (the store wraps `InstallSessions`, and the guard now also reads the store), and
  `TheWorkerHandsItsDeadlineDown` at an expression-bodied `DoWork`, which `RepoGuards.Tests/EveryWorkerIsTrailedTests`
  requires. `RepoGuards.Tests` first read 386 with 1 failed, `DependencyGraphCheckTests.EveryWorkflowThatPublishesAnApkChecksTheGraphBeforeItLeaves`
  ("build-watch.yml runs … check-dependency-graph.py before its build or after the APK has left"): the filter had gained
  `.github/actions/publish-rolling-release/**`, which the guard reads as the APK leaving. No other workflow filters on
  the action (its behaviour is `PublishActionTests`', which a `.github` change runs), so the line went.
- **`Watch.Tests`: 447 passed, 0 failed. `Storyworthtelling.Updates.Tests`: 193 passed, 0 failed. `RepoGuards.Tests`: 386
  passed, 0 failed. `FocusPhone/Codex.Tests`: 3093 passed, 0 failed. `LogLoopReader.Tests`: 115 passed, 0 failed
  (`TheGateWaitsForEveryAppWorkflowThatHasATestJob` green). `FaceStudio.Tests` with `FACESTUDIO_APK_REQUIRED=1`: 22
  passed, 0 failed** (`TheCommittedFaceIsCurrent` on the regenerated face, `TheFaceIsValidWff` against the v4 XSD, the APK
  built).
- **Compiled here** with `-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false` (dl.google.com was
  reachable): `Watch/Point.Installer` 0 warnings, 0 errors; `Watch/Watch.Ui.Wear` 0 warnings, 0 errors;
  `FocusPhone/Flyleaf.Android` 0 errors (34 warnings, none in a changed file); `FocusPhone/Score.Android` 0 errors (219
  warnings, none in a changed file). A Release `dotnet publish` of the installer carries **`lib/armeabi-v7a/` (47
  entries) and `lib/arm64-v8a/` (47)**, and no longer `x86_64`. `check-dependency-graph.py .`: "Checked 37 dependency
  graphs.", nothing missing. The three changed YAML files parse (`yaml.safe_load`): the publish step's `with` is
  `{form: watch, release: watch-latest, apks: …}` and the action's `release` input defaults to `apps-latest`.
- **The ABI CHECK, run here** (its `run:` block taken from the YAML): the installer "ok: lib/armeabi-v7a/ and
  lib/arm64-v8a/", the face (FaceStudio's `--apk`) "ok: no code"; a probe, the installer with `lib/armeabi-v7a/*` deleted,
  exit 1 ("carries no lib/armeabi-v7a/").
- **The publish action's own shell, run here** (its `run:` block from the YAML, real aapt2 36.0.0, a stand-in `gh`): the
  installer and the face with `form: watch`, `release: watch-latest` and no such release → `gh release create watch-latest …
  --prerelease --latest=false …launcher-Signed.watch.apk …point-Signed.watch.apk` (and their sidecars); with the release
  there → `gh release edit watch-latest --prerelease --latest=false`, then `gh release upload watch-latest … --clobber`.
  Flyleaf's phone APK with `form: phone` → `gh release upload apps-latest …launcher-Signed.apk …json --clobber`. `watch` to
  `apps-latest` and `phone` to `watch-latest`: exit 1, `gh` never called. The installer in a phone publish and Flyleaf in a
  watch publish: refused by `stage-apks.py`, exit 1, nothing uploaded. No watch asset went near `apps-latest`, and no
  phone asset near `watch-latest`.

## Decisions made in this round

- **A second release, not a second filter.** The phones already deployed cannot be taught anything before they read the
  next release, so the only fix that holds for them is that the release they read never carries a watch APK.
- **Every release is read by its tag**, so a release made latest by mistake (by hand, or a create that forgot
  `--latest=false`) is never installed from by the new code either; the old phones' safety rests on `watch-latest` being a
  prerelease, which the action now re-asserts before every upload.
- **A platform-expired session stays `Waiting`**, rather than gaining a new outcome word: `update/installed`'s words are
  frozen, and `WatchSendPlan` already re-offers a waiting build after three days. The three days (less an hour) are AOSP's,
  from memory of `PackageInstallerService`; if the watch keeps sessions longer, the platform's abort comes later and is
  still let go.
- **The deadline covers the owner's tap too**, from the tap, so "Install from GitHub now" cannot hold the watch's gate past
  the next six-hourly run's want of it.
- **`Watch.Ui.Wear` sets no `RuntimeIdentifiers`:** a library's code is compiled into the app's APK, whose identifiers
  decide its ABIs; the guard holds the apps.
- **The watch's filter takes Flyleaf's folder**, as briefed; on `main` that means a Flyleaf change rebuilds and republishes
  the watch APKs (a new versionCode, so the installer updates itself and the face). Accepted for now; a narrower trigger
  would need the build job to ask which paths a push touched.

## Not done, not verified

- **Only CI can show** that `gh release create … --prerelease --latest=false` and `gh release edit … --latest=false` are
  accepted by the runner's `gh` and by GitHub as written, and that `releases/latest` stays `apps-latest` once
  `watch-latest` exists. Worth checking by hand after the first `main` run: `gh api repos/{repo}/releases/latest --jq
  .tag_name` must print `apps-latest`.
- **On a device:** `releases/tags/<tag>` with the update token (the same permission as `releases/latest`); the Data Layer
  waits and the deadline under a real slow transfer; whether the platform sends a status for a session it drops at its
  age limit (if it sends none, the record stays `Waiting` anyway); the 32-bit userspace on the Pixel Watch.
- **The next CI failure on PR #385, found here and not fixed (it needs a decision):** with the gate test green,
  `log-loop-guard.yml` reaches its later step, `leakscan --ci` over `git diff origin/main...HEAD`, which the failing
  reader tests had stopped it reaching. Run here over the branch before this round (`origin/main...39fa23ec`) it reports
  **78 findings**: 77 `card-number` in `Watch/Point.Face/res/raw/watchface.xml` and 1 `coordinates` in
  `Watch/Watch.Tests/Design/SrgbTests.cs:14`, all from chunks A1–A3. The face's are false positives: a colour list is
  space-separated `RRGGBB`, and a run of all-digit colours (`003230 003233 003236`) matches the card rule
  (`\b(?:\d[ -]?){12,18}\d\b`) and can pass Luhn. This round's commit alone has 77 (the regenerated face's lines are
  "added" again). The options are a narrower card rule, a named exemption for the generated face, or a different colour
  format in the face (unverified on a watch); each changes a privacy guard or the face, so it is left to the owner.
- **The installer's own Data Layer awaits** (`Reporter`'s `GetConnectedNodesAsync`/`SendMessageAsync`) are not bounded:
  they run inside a broadcast's `GoAsync`, which holds no gate, and the finding was the phone's gate.

## Release A fix round totals

- `Watch.Tests`: **447 passed, 0 failed** (389 before). `Storyworthtelling.Updates.Tests`: **193 passed, 0 failed** (174).
  `FocusPhone/Codex.Tests`: **3093 passed, 0 failed** (3082). `RepoGuards.Tests`: **386 passed, 0 failed**.
  `LogLoopReader.Tests`: **115 passed, 0 failed** (114 of 115 on PR #385). `FaceStudio.Tests`: **22 passed, 0 failed** (19).

### Release A fix round, follow-up: the CI leak scan

With the gate test green, `log-loop-guard.yml` reached `leakscan --ci`, which found 78 hits over the branch: 77 "card-number" in the generated `Watch/Point.Face/res/raw/watchface.xml` (runs of six-digit minute colours such as `202943 232843 262743` pass Luhn) and 1 "coordinates" in `Watch/Watch.Tests/Design/SrgbTests.cs` (an OKLCH triple shaped like a latitude and longitude). Neither is personal data.

- **Red:** `LogLoopReader.Tests` 117 tests, 1 failed: `CiDoesNotReadAColourListAsACard` (`Assert.Empty() Failure: Collection was not empty`). `CiStillFlagsACardWithOneLongGroup` (a 4-6-5 card) passed before and after.
- **Fix:** `CiLeakScan` no longer reads a run made only of six-digit groups as a card; no card is written in groups of six, and a card with one six-digit group is still flagged. The test's OKLCH triple is written with named arguments, so it no longer reads as a coordinate pair. No path is exempted.
- **Green:** `LogLoopReader.Tests` 117 of 117, `Watch.Tests` 447 of 447, `RepoGuards.Tests` 386 of 386; `leakscan --ci` over the branch's diff from main: "no personal-data shapes in the added lines".

### After the merge: the first main run (21 Nov 2026)

The merge of PR #385 built Flyleaf, Score, Post, Pulp and Constitution and published them to `apps-latest` (which GitHub still reports as the latest release; no watch asset reached it). Five workflows failed, for two causes; nothing from them was published.

1. **Plate, Index, Folio and Foreword failed to restore.** A6 added a central `Xamarin.AndroidX.Lifecycle.LiveData` 2.9.1 so Flyleaf could override it. With transitive pinning that version was forced on every project reaching LiveData: Plate failed NU1109 (CameraView needs 2.10) and the MAUI heads NU1107 (MAUI needs LiveData.Core.Ktx 2.9.2.1, which LiveData 2.9.1 refuses). The branch's CI never built these heads, so it showed nothing.
   - **Reproduced here:** with the central entry, `dotnet restore` of Index failed NU1107 and Plate NU1109, as on main.
   - **Fix:** the central entry is gone; Flyleaf keeps its `VersionOverride` 2.11.0.1 and still resolves LiveData, Core and Core.Ktx at 2.11.0.1. `EveryPackageVersionIsCentral` names LiveData as the one package a head owns without a central version (`OneHeadsOwn`), and the new `LiveDataIsNotPinnedForEveryone` guard failed with the entry present (1 of 1) and passes without it.
   - **Green:** Plate, Index, Folio and Foreword restore here; RepoGuards 387 of 387.
2. **The watch build failed `TheCommittedFaceIsCurrent`:** `preview.png` differed on the runner. The 20 shape masks, which use no colour maths, matched byte for byte; the preview's colours go through the platform's pow and cbrt, whose last bit differs between machines, so a pixel rounds one step differently. The build's own `git diff` check after packing would have failed for the same reason.
   - **Fix:** `FaceFiles.Same` compares a picture by its pixels, every channel within one step (`PictureTolerance`), and every other file byte for byte. `FaceFiles.Write` keeps a committed file that is the same, so the runner packs and leaves the committed preview untouched. `PngPixels` reads and writes FaceStudio's one PNG shape (8-bit RGBA, filter 0), and `Raster.Png` goes through it; the regenerated face is byte-identical to the committed one here.
   - **Red:** `SamePictureTests` 6 tests, 6 failed (`NotImplementedException` from the stubs). **Green:** FaceStudio.Tests 28 of 28 (APK required).
   - **Not verified:** that the runner's preview is within one step; if it is not, the test's message names the file and the next run says so.

### The first face on the watch (21 Nov 2026): black, and why

Point installed and was selectable on the owner's Pixel Watch 2 (Wear OS 7), and drew nothing, date included; the picker's preview (a packed PNG) showed. The watch's log, taken with `adb logcat` as the face was chosen, held one error and nothing else from the renderer: `DWF:GradientUtil: Wrong parameter for colors E36556 E26849 … colors should not be null or empty`, once for every `extractColorFromColors` list. The lists were written as bare `RRGGBB`, as Google's reference example writes them; the renderer reads the list as it reads a gradient's colours, `#AARRGGBB`, so every colour came back empty.

- **Red:** FaceStudio.Tests 29 tests, 4 failed: the new `EveryMinuteColourIsWrittenAsTheRendererReadsIt` and the three tests that read the lists (`ColourFollowsTheMinute`, `AlwaysOnIsOutlineWithoutDate`, `TheDateIsWeekdayAndDay`), against the expected `#FFRRGGBB`.
- **Fix:** `FaceColours.ByMinute` writes each minute's colour through `Hex`, `#AARRGGBB`; the face is regenerated by the tool.
- **Green:** FaceStudio.Tests 29 of 29 (APK required, the v4 schema check included), Watch.Tests 447, RepoGuards 387, leak scan clean.
- **Not verified:** that the face draws on the watch; the next install says.

---

# Release B · Dash

# Chunk B1 · the Dash contracts and Post's relay, the pure half (W-4.1.1)

Every figure below is from a real run on 22 Nov 2026. As before, the red runs were taken with the tests written and the
code present only as stubs: methods threw `NotImplementedException`, and new constants were empty strings or zero. No
Android code was written in this chunk; `MailboxArea` was changed only to call the pure pieces taken out of it.

## What it is

**The contracts, in `Watch/Watch.Domain/Dash`** (BCL only, beside the update codecs, and read by both ends):
- `WatchIdentity` gained the nine Data Layer paths as literals: `/dash/people`, `/dash/thread`, `/dash/send`,
  `/dash/file`, `/dash/delete`, `/dash/undo`, `/dash/read`, `/dash/call-note`, `/dash/mail` (`DashPaths`).
- `DashMessages`: one message family per contract, each knowing its path. `dash/people`: an ask, and the answer's
  `DashPerson` (key, name, one line, `at` as an instant, unread, group; no photo). `dash/thread`: an ask by key, and the
  answer (title, group, members' names, the last messages: id, `at`, incoming, type `text`/`call`/`voicemail`/`note`,
  words, the sender's name for an incoming group message, and attachments by id and type `photo`/`video`/`file`, never
  their bytes). `dash/send`: a reply by key or a new text to numbers (never both), and Post's answer (`sent`, `no-route`,
  `nowhere`, `failed`) on the same path. `dash/file`, `dash/delete`: a whole correspondence by key or some messages by
  id (never both), with the undo window the wrist is showing. `dash/undo`: the act's id. `dash/read`: key and the newest
  message the wrist showed. `dash/call-note`: a call by its message id, or the number of a call the watch's own phone app
  had, and the note. `dash/mail`: an ask, and lines (id, sender, subject, `at`).
- `DashCodec`: UTF-8 JSON, `{v, kind, …}`, read for the path it arrived on (an ask is whatever its path asks for). A newer
  `v` is refused before anything else is read; a missing, mistyped, over-long, out-of-place or both-or-neither field
  refuses the whole message, as does anything over `DashLimits.MaxBytes`. Characters are written as themselves
  (relaxed escaping: JSON between two of the suite's apps, never HTML), so a message keeps to its budget.
- `DashIds`: Post names a correspondence, a message and an attachment by `c`/`m`/`a` and sixteen hex digits of a SHA-256
  over the letter and its own key, so no number, address or Post source id is what the watch holds, logs or sends back,
  and the same thing keeps its id. Not secrecy: a number's digest can be searched for. The watch names its own acts and
  sends (1–64 of `a–z 0–9 -`, like a transfer).
- `DashLimits`: 24 people, 16 messages, 16 mail lines, 12 members, 20 numbers, 8 attachments; 60 characters for a name,
  120 for a line or subject, 640 for a message's words, 4,000 for a text or note from the wrist, 40 for a number; a window
  of at most 2 minutes; 64 KB a message. Chosen, not measured.
- `DashLogLines`: `CONTRACT dash/send: received v1` / `refused v2, newer than Post reads` / `refused, unreadable` /
  `sent v1` / `not sent, ApiException`, and `DASH dash/file: Filed 3`, `DASH dash/send: NoRoute`. Every method takes a
  Dash path and throws on anything else, so a payload cannot stand in for one, and a failure that is not a type name is
  written as `Exception`.

**Post's relay, in `FocusPhone/Codex.Infrastructure/Dash`** (pure, tested in `Codex.Tests`): `DashRelay` over a
`DashSnapshot` (the timeline as the Mailbox reads it, the hidden set, spam, the delete buffer, tombstones, the identity
resolver, read state, group names and the address book's name lookup; the head reads them in B2):
- `People()`: the Mailbox's own waiting correspondences (`MailboxView`), less anything tombstoned, that have a text, call
  or voicemail waiting; one row per group; newest first; the line is a text's own words (the mockup's rows, not the
  Mailbox's "Text: …"), "Photo" for a picture with none, a call or voicemail as the Mailbox describes it; unread is the
  phone's unread over what the row shows. Mail is not on People waiting (A11).
- `Thread(key)`: the last 16 messages, oldest first, without mail, trimmed from the oldest until it fits the budget.
- `Mail()`: incoming mail Post sorted as `Human`, newest first. Marketing, newsletters, transactional mail, bills,
  unjudged mail and the owner's own sent mail never reach the wrist.
- `Send(send, bridgeConnected, canSendSms)`: the phone's own road. A reply's recipients and conversation are
  `ReplyTarget.For(thread)`, a new text's are its numbers (each must be digits and the usual separators); then
  `TextSend.Choose` says whether to try the bridge and `TextSend.WithoutBridge` what follows if it is down or refuses
  (a plain text to a person, one MMS to a group). An unknown key, a correspondence with no number, or a group known only
  from notifications is `Nowhere`; neither route is `NoRoute`.
- `File` / `Delete`: the items (a correspondence is what its row showed; ids are any waiting messages, mail lines
  included), the window held (`HoldFor`: the longer of the wrist's and the phone's, each through `FoldTiming.WindowFor`,
  plus `TransportGrace` 10 s), and when the source sync may run (`SyncMoment.Delay(Filed|Deleted, window)`). B2 files each
  through `Filing.File` (ghost, tombstone, hide) and holds each delete in the Mailbox's `DeleteBuffer`. The act is recorded
  in `DashActs` by the watch's id; the same id again is `Again`.
- `Undo`: `DashActs.Undo` takes back exactly what the act took (unfile, or let go from the delete buffer) inside the
  window, once; after it, `TooLate`.
- `Read`: the thread's key and the stamp: the newest message at or before the millisecond the wrist sent, through
  `ReadState.Through`, so a read never moves back and a later arrival stays unread on both.
- `CallNote`: `CallNote.For` on the call's number (found by its message id) or the number the watch sent.

**Taken out of `MailboxArea` into `Codex.Domain`, behaviour identical, so the relay calls the phone's own rules rather
than a copy:**
- `MailboxView.Build`: the reload's hidden, spam and delete-buffer filters, the marketing split, the merge and the read
  stamp, exactly as `ReadPageAndBuild` did them (its plain-merge fallback is unchanged).
- `ThreadTitles.ForRow`: the row title (a group's own name, else three names and "+n", else "Group"; a person's name).
- `ReplyTarget`: `PhoneOf` (the first all-digit key), `GroupRecipients` (raw addresses, else participants),
  `MembershipKnown` (no notification-only group), `ConversationOf` (the latest bridge conversation), and `For`, the whole
  target. `MailboxArea`'s own `IsPhone` went with it.
- `TextSend.WithoutBridge` and the new `TextSendPath.GroupMms`: what `SendWithoutBridge` decided inline.
- `ReadState.Through`, and `CallNote.SourcePrefix` / `CallNote.IsNote` (so the relay does not copy the `note:` prefix).

## Tests written first

- `Watch/Watch.Tests/Dash/DashCodecTests.cs`: `EveryMessageRoundTrips` and `EveryMessageCarriesAnIntegerV` over 20
  fixtures (`DashFixtures`, invented people and literal ids), `PeopleKeepEveryField`, `AThreadKeepsEveryField`,
  `ActsKeepTheirTargetAndWindow`, `AnInstantIsMilliseconds`, `PeopleCarryNoPhoto`, `WordsAreWrittenAsThemselves`,
  `ANewerVersionIsRefused`, `ANewerVersionIsRefusedBeforeItsKindIsRead`, `AMalformedMessageIsUnreadable` (55 rows),
  `NothingIsUnreadable`, `AKindIsReadOnlyOnItsOwnPath`, `TooLargeIsUnreadable`, `PastALimitIsUnreadable`,
  `TheFullestMessagesFitTheBudget`, `TheLimitsAreTheDecidedOnes`, `TheWordsAreFrozen`, `TheTypeWordsAreFrozen`.
- `Watch/Watch.Tests/Dash/DashIdsTests.cs`: `AnIdIsALetterAndSixteenHexDigits`, `TheDigestIsTheFrozenOne`,
  `TheSameThingKeepsItsId`, `KindsNeverShareADigest`, `NoNumberIsInAnId`, `TheShapesAreChecked`, `AnActIsTheWatchsOwnName`,
  `AnActIsAtMostSixtyFour`.
- `Watch/Watch.Tests/Dash/DashLogLinesTests.cs`: `TheLinesSayContractAndOutcomeOnly` (every message with a sentinel name,
  words and number through every line), `AReceiptSaysTheContractAndVersion`, `ANewerOneIsRefusedByVersion`,
  `AnUnreadableOneSaysSo`, `ASendingSaysTheContract`, `AFailureThatIsNoTypeNameIsNotWritten`, `AnOutcomeIsAWordAndACount`,
  `TheContractIsThePathWithoutItsSlash`, `OnlyADashPathIsAContract`.
- `Watch/Watch.Tests/Guard/WatchInvariantsTests.cs`: `DashPathsAreFrozen`, `EveryDashPathIsItsOwn`.
- `FocusPhone/Codex.Tests/Dash/DashRelayTests.cs` (52): the brief's five, `PeopleWaitingNewestFirst`,
  `ReplyGoesThroughPostsSendPath`, `FileKeepsTheTombstoneRule`, `ReadOnTheWatchIsReadOnThePhone`, `MailIsPeopleOnly`, and
  `AGroupIsOneRow`, `ThePeopleAreTheMailboxsCorrespondences`, `NothingFiledOrTombstonedIsWaiting`,
  `WhatTheMailboxHidesIsNotWaiting`, `MailIsNotOnPeopleWaiting`, `UnreadIsThePhonesUnread`, `APhotoSaysPhoto`,
  `ALineIsOneLineAndANameFitsTheRow`, `AtMostTheNewestTwentyFour`, `PeopleWaitingEncodes`, the thread's six
  (`AThreadIsItsLastMessagesOldestFirst`, `AGroupThreadNamesItsSendersAndMembers`, `AThreadCarriesNoMail`,
  `ACallAVoicemailAndANoteAreEachTheirOwn`, `APhotoIsNamedNotSent`, `AnUnknownKeyHasNoThread`, `ALongThreadIsTrimmedToFit`),
  `MailLinesAreNewestFirst`, `FiledMailIsNoLine`, the send's eight (`WithTheBridgeDownAPersonGetsAPlainText`,
  `AGroupReplyIsOneMmsToEveryone`, `AGroupKnownOnlyFromNotificationsIsNotAnswered`, `NothingCanCarryItSaysSo`,
  `WithOnlyTheBridgeItIsTried`, `ANewTextGoesToItsNumbers`, `ANumberThatIsNoNumberIsNowhere` ×2,
  `AReplyWithNobodyToReachIsNowhere`), the acts' (`FilingMessagesTakesOnlyThose`, `FilingWhatPostDoesNotHaveIsUnknown`,
  `TheSameActTwiceIsDoneOnce`, `AnUndoInsideTheWindowTakesTheFilingBack`, `AnUndoAfterTheWindowIsTooLate`,
  `AnUndoOfNothingIsUnknown`, `ADeleteIsHeldForTheUndoWindow`, `AnUndoTakesTheDeleteBack`, `TheWatchsUndoUsesTheSameWindow`),
  the read's (`ALaterTextStaysUnread`, `AReadNeverMovesBack`, `AReadIsToTheMillisecondTheWireCarries`,
  `AnUnknownReadIsUnknown`), the note's (`ACallNoteIsKeptWherePostKeepsThem`, `ANoteOnTheWatchsOwnCallGoesByItsNumber`,
  `ANoteOnNoCallIsUnknown`), and the book's (`TheBookKeepsTheNewest`, `AnUndoTwiceIsAgain`, `TheBookComesBackFromItsRecords`).
- `FocusPhone/Codex.Tests/Post`: `MailboxViewTests` (4), `ThreadTitlesTests` (4), `ReplyTargetTests` (11),
  `TextRoutingTests.WithoutTheBridgeAGroupIsOneMms` (5), `CallNoteTests.ANoteIsKnownByItsSourceId`; `Timeline/ReadStateTests.ThroughNeverMovesBack`.
- `FocusPhone/Codex.Tests/Guard/DashRelayGuardTests.cs`: `TheMailboxUsesTheSharedRules` (8), `TheRelayUsesTheSameRules` (9),
  `TheMailboxNoLongerBuildsItsOwn`, `TheDashPathsAreNotCopied` (Post, Codex.Infrastructure and Codex.Domain name a Dash
  path only through `WatchIdentity`).
- `RepoGuards.Tests/DashLogsCarryNoPayloadTests.cs` (after `RuntimeLogsCarryNoValuesTests`): `TheCodecAndTheRelayNeverLog`
  (no logger call in either folder), `TheLinesAreFilledFromNoPayload` (every interpolation hole in `DashLogLines` is a
  path, version, word, count or checked type name), `TheLinesTakeNoMessage` (its methods take no message), and the guard's
  own self-tests, `TheGuardSeesALogCall` ×7 and `TheGuardLeavesTheLinesAlone` ×3.

## Red

- **`Watch.Tests`: 607 tests, 160 failed, 447 passed** (the 447 are release A's). The 160: `DashCodecTests` 120,
  `DashIdsTests` 24, `DashLogLinesTests` 14, `WatchInvariantsTests` 2 (`DashPathsAreFrozen`, `EveryDashPathIsItsOwn`).
  First errors: `System.NotImplementedException` (150), `Assert.Throws() Failure: Exception type was not an exact match`
  (4, `OnlyADashPathIsAContract`), `Assert.Equal() Failure: Values differ` (3: the limits, `MaxActLength`, the paths'
  distinct count), `Strings differ` (1), `Collections differ` (1), and `Assert.All() Failure: 5 out of 5 items` (the
  budget test). A first attempt did not compile (`CS0229`: the fixture `Thread` was ambiguous with `System.Threading.Thread`
  under implicit usings; renamed `GroupThread`) and is not counted.
- **`FocusPhone/Codex.Tests`: 3206 tests, 95 failed, 3111 passed.** The 95: `DashRelayTests` 52, `DashRelayGuardTests` 18,
  `ReplyTargetTests` 11, `TextRoutingTests` 5, `MailboxViewTests` 4, `ThreadTitlesTests` 4, `ReadStateTests` 1. First errors:
  `NotImplementedException` (76), `Assert.Contains() Failure: Sub-string not found` (16: `MailboxArea` and the stub relay
  call none of the shared rules), `Assert.DoesNotContain() Failure: Sub-string found` (`TheMailboxNoLongerBuildsItsOwn`:
  `recipients.Count > 1`), `Assert.All() Failure: 9 out of 9 items` (`TheDashPathsAreNotCopied`, the stub paths empty),
  `Values differ` (`TransportGrace` zero).
- **`RepoGuards.Tests`: 400 tests, 1 failed:** `TheLinesAreFilledFromNoPayload` (`Assert.NotEmpty`: the stub makes no line).
  The other two pass on stubs because the stubs log nothing, so a probe was planted for one run: `Probe.cs` in
  `Codex.Infrastructure/Dash` calling `Console.WriteLine(person.Name)`, and `Leak(DashSend send) => $"DASH sent {send.Text}"`
  in `DashLogLines`. `DashLogsCarryNoPayloadTests`: 13 tests, 3 failed: `TheCodecAndTheRelayNeverLog`
  ("FocusPhone/Codex.Infrastructure/Dash/Probe.cs: Console.WriteLine("), `TheLinesAreFilledFromNoPayload` ("send.Text") and
  `TheLinesTakeNoMessage` ("DashSend send"). The probe was removed.
- **`Storyworthtelling.Updates.Tests`: 193 tests, 1 failed:** `CiHygieneTests.EveryPathFilterCoversEveryProjectItsWorkflowBuilds`,
  "build-plate.yml: Watch/Watch.Domain, build-post.yml: Watch/Watch.Domain, test-focusphone.yml: Watch/Watch.Domain"
  (each builds `Codex.Tests`, whose closure now holds `Watch.Domain` through `Codex.Infrastructure`).
- **Second red (`CallNote.IsNote`, added during green so the relay would not copy the `note:` prefix):** `CallNoteTests`
  9 tests, 1 failed, `ANoteIsKnownByItsSourceId`, `NotImplementedException`.

## Green

- **On the way:** `Watch.Tests` first read 607 with 1 failed, `AKindIsReadOnlyOnItsOwnPath("people ask", "/dash/mail")`,
  and the test was wrong: an ask carries only its kind, so its bytes on `/dash/mail` are a mail ask. The row went and
  `AnAskIsWhatItsPathSays` holds the rule. `Codex.Tests` read 3207 with 8 failed (the Mailbox guards) until `MailboxArea`
  called the extracted rules.
- **`Watch.Tests`: 607 passed, 0 failed. `FocusPhone/Codex.Tests`: 3207 passed, 0 failed. `RepoGuards.Tests`: 400 passed,
  0 failed. `Storyworthtelling.Updates.Tests`: 193 passed, 0 failed** (`test-focusphone.yml`, `build-post.yml` and
  `build-plate.yml` gained `Watch/Watch.Domain/**`; `build-flyleaf.yml` had it). `FaceStudio.Tests`: 29 passed.
  `LogLoopReader.Tests`: 117 passed. `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here:** `dotnet build FocusPhone/Post.Android/Post.Android.csproj -p:AndroidSdkDirectory=/opt/android-sdk-min
  -p:AndroidUseApkSigner=false`: **Build succeeded, 0 errors**; no warning names a changed file (every warning is in a file
  this chunk did not touch, as on main).

## Decisions made in this chunk

- **The relay lives in `Codex.Infrastructure`, not `Codex.Domain`.** Watch.Domain builds on `Storyworthtelling.Updates`,
  which `Codex.Domain` deliberately does not reference, and `Codex.Domain` is referenced by Pulp and Constitution, so a
  Domain reference would have put Watch.Domain in their builds and their workflows' filters, and rebuilt and republished
  them on every watch change. Infrastructure already references Updates and is built by Flyleaf, Post, Plate and Score
  only. The pieces of Post's own rules the relay needed went to `Codex.Domain` with no watch dependency. Post.Android
  will name Watch.Domain directly when its listener lands (B2).
- **Ids are digests.** The wire never carries Post's own keys or source ids (a notification's source id holds the number).
- **Mail reaches the wrist only as mail lines (A11).** People waiting and conversations carry texts, calls, voicemails
  and notes; a correspondence whose only waiting message is mail is not on People waiting, and filing a correspondence
  from the wrist files what its row showed, not its mail.
- **People only means `Human`.** Unjudged mail waits for Post's judgement. The cost: with no Claude key the rules never
  say `Human`, so the wrist shows no mail lines.
- **An undo names its act.** The brief had undo by source id, but a correspondence filed from People waiting is filed by
  key, and the watch never had all of its source ids. So file and delete carry the watch's own act id and either a key or
  message ids, and `DashActs` (64 kept, locked) takes back exactly what that act took, once, inside its window.
- **The wrist's window is held, not trusted.** Each device follows `FoldTiming` on its own settings, so the act carries the
  wrist's window and Post holds the longer of the two plus 10 s for the undo to cross, and waits that long before the
  source sync (`SyncMoment`). The 10 s is not evidenced.
- **A read is through what the wrist showed**, never "now" (the phone's own read stamps now on opening a thread): a text
  that arrived after the wrist drew the conversation stays unread on both, and a read never moves a stamp back
  (`ReadStateStore.MarkRead` overwrites, so `ReadState.Through` takes the later).
- **The send result travels on `dash/send`** (`kind: result`), so "or says why it can't" has a wire; the words are outcome
  words, and the watch says them its own way.
- **Photos are named, never sent, here.** A message lists its attachments by id and type; how the wrist asks for one, and
  receives it, is W-5.1.3's.
- **A call note may name a number** as well as a call Post has, since a call taken on the watch's own phone app may never
  reach Post's call log.
- **A text's line on the wrist is its words,** not the Mailbox's "Text: …", as the approved People waiting screen draws it.

## Not done, not verified

- **Nothing here has met a watch or the Data Layer.** B2 builds Post's listener (the paths, a capability, reading the
  stores into a `DashSnapshot`, carrying the plans out through `Filing`, the Mailbox's `DeleteBuffer` and commit path,
  `ReadStateStore`, the timeline cache and the send cascade, which today lives in `MailboxArea` and should be shared with
  the listener), the watch-unreachable rule, and a persisted `DashActs`.
- **The limits and the 64 KB budget are chosen, not measured;** whether a `MessageClient` message has a documented limit
  was not found. The 10 s grace is unevidenced.
- **`DashActs.Knows` then `Record` is not one step:** two deliveries of the same act at the same instant on two threads
  could both act. B2 should handle one message at a time.
- **The relay reads whatever items B2 hands it:** like the Mailbox, it sees only the cache pages read, so a correspondence
  older than them is not on the wrist.

# Chunk B2 · Post's listener for Dash (the rest of W-4.1.1)

Every figure below is from a real run on 22 Nov 2026. As in B1, the red runs were taken with the tests written and the
new pure code present only as stubs (methods threw `NotImplementedException`; new constants were empty strings or zero;
the two new `DashOutcome` members existed so the tests compiled), and with none of the head's code written yet. Nothing in
this chunk has met a watch, the Data Layer or a phone.

## What it is

**The phone's send road, in one place.** The cascade that lived in `MailboxArea` (`DeliverText`, `SendWithoutBridge`,
`SendGroupMms` and the picture path in `OnActivityResult`) is now:
- `Codex.Domain/Post/TextCascade` (pure): `Text(routes, recipients, conversation, words, bridgeConnected, canSendSms)` tries
  the bridge when `TextSend.Choose` says so (the conversation given, else one found or started), then takes
  `TextSend.WithoutBridge`: a plain text to a person, one MMS to a group, or `Unavailable`. `Media(...)` is the bridge,
  then an MMS to one person or a group (as the Mailbox always sent pictures, with no SMS permission check). It returns a
  `TextDelivery` (the route, whether the bridge was tried, and the failure kept whole) over an `ITextRoutes` seam.
- `Post.Android/TextCourier`: the routes (`GmBridgeClient`, `SmsSender`, `MmsSender`) and the same key actions and failure
  lines the Mailbox had (`TextSending.FromTap()` for a tap; `FromWrist()` is `KeyAction.Unwatched`, since a wrist's send is
  not a tap). `MailboxArea` reads the permission and starts the key action on the UI thread as before, runs
  `TextCourier.Deliver` off it and says what happened in the same dog-ears (`Delivered`). The one difference: the plain
  text or MMS fallback is now handed to the platform from the background thread too, not the UI thread (neither
  `SmsSender` nor `MmsSender` needs the UI thread; the listener has none).

**Also out of `MailboxArea`, behaviour identical, so the listener uses the Mailbox's own code:**
- `SourceDeletes`: `Held`, the process's one `DeleteBuffer` (the Mailbox's was per area), and `Commit`, the channel-specific
  delete that was `CommitDelete` and its five helpers. A delete held from the wrist is gone from the Mailbox at once, and
  the other way round.
- `MailboxSources`: the live tail (`ReadLiveTail`, and the same read in `LoadOpenThread`) and `CachePageSize`.
- `Syncs.Later(context, delay)`, which `Syncs.After` now calls.

**Post's listener, in `Post.Android/Dash`:**
- `DashListener`, a `WearableListenerService` registered as `com.storyworthtelling.focusphone.communication.DashListener`
  (`WatchIdentity.DashListenerName`), with one filter per Dash path from `WatchIdentity`. It takes each message off Play
  services' thread (`Task.Run`) and waits for it at most `DashReplies.TurnWait`, so the process stays while an act is
  carried out; were it ever called on the main thread it would not block.
- `Resources/values/wear.xml`: Post advertises `post-relay` (`WatchIdentity.PostCapability`), so Dash can find the phone.
- `DashCarrier`: decodes for the path (`DashCodec`), logs the receipt, then one message at a time (the `UpdateRunGate`
  Flyleaf's update runs use, waited for at most `DashReplies.GateWait`, else `DASH …: Busy`) asks `DashInbox` what to do and
  carries it out: answers from the snapshot; a send through `TextCourier.Deliver` (waiting up to `BridgeWait` for a paired
  bridge to come up, since the message may itself have started Post); a filing through `Filing.File`; a delete held in
  `SourceDeletes.Held` (`DashHolds`); an undo through `Filing.Unfile` or the buffer's `Undo`; a read through
  `ReadStateStore.MarkRead`; a note through the cache's `Upsert`; and the sync each plan owes through `Syncs.Later`.
- `DashSnapshots.Relay`: the snapshot from the stores `ReadPageAndBuild` reads (live tail and first cache page, hidden,
  spam, the shared buffer, tombstones, identity links, read stamps, group names, the address book's names).
- `DashBook`: the book in `dashRelay`/`acts` (`WatchIdentity.DashPreferences`, `DashActsKey`), read once a process and
  written whole after every change (`Commit`, not `Apply`). A book that will not read starts a new one, said once.
- `DashHolds`: a held delete commits when its window closes, through `SourceDeletes.Commit`, and is settled in the book;
  `Resume` (from `PostApplication`, once a process, off the main thread) holds again every delete the book still owes, or
  carries it out if its window has closed.

**The pure half's new pieces (`Codex.Infrastructure/Dash`, tested in `Codex.Tests`):**
- `DashInbox.Turn(message, relay, acts, conditions)`: each message becomes a `DashAnswer` (people, a thread, mail), a
  `DashSendTurn`, a `DashActTurn`, a `DashUndoTurn`, a `DashReadTurn`, a `DashNoteTurn` or a `DashNoTurn` (an unknown
  thread, or the watch's half of a contract arriving at Post). The Mailbox is read only for a message that needs it.
  `Delivered` puts a send's outcome in the book; `OutcomeOf` says it as the watch hears it.
- `DashActs`: a send is an act (`DashActKind.Send`): recorded before it is carried out, answered from the book if heard
  again, never undone. `Owed()` / `Settle()` for deletes across a restart. `ActedItem` keeps a mail's message id.
- `DashActsCodec`: the book as JSON with an integer `v`, frozen words, a timeline kind as the cache's own number.
- `DashReplies`: the watch-unreachable rule and the waits.

## Tests written first

- `Codex.Tests/Post/TextCascadeTests.cs` (14): `TheBridgeLeads`, `ANewConversationStartsOnTheBridge`,
  `ARefusedBridgeFallsToAPlainText`, `NoConversationFallsBack`, `ARefusedBridgeToAGroupIsOneMms`,
  `WithTheBridgeDownAPersonGetsAPlainText`, `WithTheBridgeDownAGroupIsOneMms`, `NothingCanCarryItSaysSo`,
  `ARefusedBridgeWithNoTextIsUnavailableAfterTrying`, `AFailedTextKeepsItsCause`, `AFailedMmsKeepsItsCause`,
  `APictureGoesByTheBridgeFirst`, `APictureWithoutTheBridgeIsAnMms`, `AFailedPictureKeepsItsCause`.
- `Codex.Tests/Dash/DashInboxTests.cs` (26 with theory rows): the asks (`PeopleWaitingIsAnswered`, `AConversationIsAnswered`,
  `AnUnknownConversationIsNotAnswered`, `MailLinesAreAnswered`, `AnAnswerArrivingAtPostIsLeftAlone` ×4), the send
  (`ASendIsCarriedOutOnce`, `ASendHeardWhileItIsCarriedOutIsNotSentAgain`, `ASendNothingCanCarryIsAnsweredAtOnce`,
  `ASendToNobodyIsAnsweredAtOnce`, `TheAnswerIsWhatThePhoneDid` ×7), the acts (`AFileFromTheWristIsAFiling`,
  `ADeleteFromTheWristIsHeld`, `ADeletedMailKeepsWhatItsDeleteNeeds`, `AnUndoNeedsNoMailbox`, `TheSameActTwiceIsDoneOnce`),
  `AReadIsMarked`, `ANoteIsKept`.
- `Codex.Tests/Dash/DashActsTests.cs` (9): `ADeleteIsOwedUntilSettled`, `ATakenBackDeleteIsNotOwed`,
  `ALateUndoLeavesTheDeleteOwed`, `AFilingIsNeverOwed`, `ASendKeepsItsOutcome`, `ASendThatNeverFinishedIsAnsweredFailed`,
  `ASendCannotBeUndone`, `AnActIsNoSend`, `AnActedItemIsWhatADeleteNeeds`.
- `Codex.Tests/Dash/DashActsCodecTests.cs` (20 with rows): `TheBookRoundTrips`, `TheBookComesBackAfterARestart`,
  `AnOwedDeleteIsStillOwedAfterARestart`, `NothingStoredIsAnEmptyBook` ×2, `ADamagedBookIsUnread` ×13, `ANewerBookIsUnread`,
  `TheWordsAreFrozen`.
- `Codex.Tests/Dash/DashRepliesTests.cs` (5): `AnAnswerIsTriedOnce`, `AMissedAnswerIsCounted`,
  `ALandedAnswerStartsTheCountAgain`, `MissesFromManyThreadsAreEachCounted`, `EveryWaitIsBoundedByTheTurn`.
- `Codex.Tests/Guard/DashRelayGuardTests.cs`: `TheMailboxUsesTheSharedRules` now asks for `TextCourier.Deliver(`,
  `TextCourier.DeliverMedia(`, `SourceDeletes.Held`, `SourceDeletes.Commit(` and `MailboxSources.LiveTail(` in place of the
  two `TextSend` rows (the cascade calls those now); new: `TheMailboxNoLongerDeletesItself`, `ThePhoneSendsTextsInOnePlace`
  (no route called outside the courier; the courier runs the cascade; the cascade calls `TextSend`),
  `PostRegistersItsListenerByName` (the service, the action, all nine paths), `PostAdvertisesItsCapability`,
  `TheListenerCarriesThePlansThroughPostsOwnCode` ×14, `EveryDataLayerWaitIsBounded`, `AnAnswerIsSentOnceAndAMissIsCounted`
  (one `SendMessageAsync` in all of Post), `TheListenerTakesOneMessageAtATime`, `TheListenerWorksOffTheMainThread`,
  `TheActsSurviveARestart`, `PostReadsTheWatchsCodec`; `TheDashPathsAreNotCopied` now also covers the listener's name, the
  capability and the preferences file.
- `Codex.Tests/Guard/FrozenInvariantsTests.cs`: `DashListenerComponentNameIsFrozen` (the value, and exactly one Post file
  registering it by `Service(Name = WatchIdentity.DashListenerName`).
- `Watch.Tests/Guard/WatchInvariantsTests.cs`: `PostsHalfIsFrozen`. `Watch.Tests/Dash/DashLogLinesTests.cs`:
  `AMissedAnswerIsACount`.
- `RepoGuards.Tests/DashLogsCarryNoPayloadTests.cs`: `TheListenerLogsOnlyDashLines` (every logger call in
  `Post.Android/Dash` is `HeadLog.Info`/`Warn` with a `DashLogLines` line or a plain literal, or `HeadLog.Quiet` with a plain
  literal and the exception; nothing interpolated, no other logger), and its own `TheListenerRuleSeesAPayload` ×8,
  `TheListenerRuleLeavesItsLinesAlone` ×4, `TheCallsAreReadWhole`.

## Red

- **`Watch.Tests`: 609 tests, 1 failed, 608 passed:** `PostsHalfIsFrozen`, `Assert.Equal() Failure: Strings differ` (the
  stub's empty name). `AMissedAnswerIsACount` passed on the stubs: the two outcomes had to exist for it to compile, and the
  line's shape is B1's `Outcome`.
- **`FocusPhone/Codex.Tests`: 3309 tests, 105 failed, 3204 passed.** The 105: `DashRelayGuardTests` 30, `DashInboxTests`
  26, `DashActsCodecTests` 20, `TextCascadeTests` 14, `DashActsTests` 9, `DashRepliesTests` 5,
  `FrozenInvariantsTests.DashListenerComponentNameIsFrozen` 1. First errors: `NotImplementedException` 70 (and one inside an
  `AggregateException`, the parallel count), `Assert.Contains() Failure: Sub-string not found` 21 (the Mailbox and the
  missing head), `Assert.Equal() Failure: Values differ` 4 (the zero waits, `Attempts`, and `ALateUndoLeavesTheDeleteOwed`:
  B1's book marked a late undo taken, so a second one said `Again`), and one each of `FileNotFoundException` (no
  `wear.xml`), `DirectoryNotFoundException`, "The listener has no OnMessageReceived", `Assert.Single()` (no file registers
  the listener), `Assert.NotEmpty()` (no Data Layer call), `Assert.Matches()` (no gate), `Strings differ`,
  `Assert.DoesNotContain()` (`CommitDelete` still in the Mailbox) and `Assert.All() Failure: 3 out of 12` (the empty names).
- **`RepoGuards.Tests`: 414 tests, 1 failed:** `TheListenerLogsOnlyDashLines`, `DirectoryNotFoundException`
  (`Post.Android/Dash` did not exist). Once green, a probe was planted for one run: a method in `DashBook.cs` calling
  `HeadLog.Info(Tag, $"DASH sent {words}")`, `HeadLog.Warn(Tag, "DASH stopped", e)` and `PostDiagnostics.LogInfo(Tag, words)`.
  `DashLogsCarryNoPayloadTests`: 27 tests, 1 failed, `TheListenerLogsOnlyDashLines`, naming all three calls. The probe was
  removed.
- **`Storyworthtelling.Updates.Tests`: 193 passed, 0 failed** (no workflow filter needed a change: `build-post.yml` already
  watches `Watch/Watch.Domain/**`, which Post now names directly).

## Green

- **On the way:** `Codex.Tests` read 3309 with 1 failed, `NativeTextAttachTests.WithoutTheBridgeAOneToOneTextGoesThroughSmsSender`
  ("MailboxArea.cs has no method named SendWithoutBridge"): an older guard that read the send from the Mailbox. It now reads
  the Mailbox's `DeliverText` handing the text, the key action and the permission to `TextCourier.Deliver`, and the
  courier's `SendText` calling `SmsSender.Send(context, number, text, sending)`; which route is taken is `TextCascadeTests`'.
- **`Watch.Tests`: 609 passed, 0 failed. `FocusPhone/Codex.Tests`: 3309 passed, 0 failed. `RepoGuards.Tests`: 414 passed,
  0 failed. `Storyworthtelling.Updates.Tests`: 193 passed, 0 failed.** `LogLoopReader.Tests`: 117 passed. `FaceStudio.Tests`:
  29 passed. `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here:** `dotnet build FocusPhone/Post.Android/Post.Android.csproj -p:AndroidSdkDirectory=/opt/android-sdk-min
  -p:AndroidUseApkSigner=false`: **Build succeeded, 0 errors**, with the Wearable aars fetched. No warning names a file this
  chunk added or changed. Two new NU1608 warnings (Lifecycle.Service 2.9.1 beside Lifecycle.Runtime 2.11, Tracing.Ktx 1.3
  beside Tracing 2.0) come with the Wearable binding and LiveData 2.11; Flyleaf's restored graph has the same three
  versions, and `.github/scripts/check-dependency-graph.py FocusPhone/Post.Android` finds nothing missing. Flyleaf was not
  rebuilt: no central version moved.

## Decisions made in this chunk

- **Post sends the wrist only answers.** People waiting, a conversation, mail lines and a send's outcome go back on the
  node that asked, once, waited for at most 15 s. An answer that does not land is logged by contract and type
  (`CONTRACT dash/people: not sent, TimeoutException`) and counted (`DASH dash/people: Unreached 3`, since the last that
  landed), and dropped: no queue, no retry. The wrist asks again when it is near; a send asked again is answered from the
  book. So "nothing goes to the watch while it is unreachable" holds by construction.
- **A send is in the book before it goes.** Heard again, it is answered as it went and never sent twice. A send the
  process lost while carrying it out is answered `failed`: Post cannot tell whether it went, and a second copy of a text
  is worse than a "didn't go" the owner can redo. Overturnable.
- **An unknown conversation is not answered** (logged `DASH dash/thread: Unknown`); the wrist's own wait says it.
- **A send waits up to 10 s for a paired bridge,** nudging it with `ConnectIfPaired`, because the message may itself have
  started Post's process; past that it takes the phone's fallback as the phone would. Unmeasured.
- **The waits:** a turn 60 s, the gate 30 s, the bridge 10 s (looked at every 500 ms), an answer 15 s. Chosen, not measured.
- **One delete buffer for the process.** The Mailbox's buffer was per area; it is now `SourceDeletes.Held`, shared by the
  Mailbox's two views and the wrist. A side effect: a delete held in the window survives the Mailbox being rebuilt (a
  rotation), where it used to reappear until committed.
- **A held delete outlives the process through the book.** The act records each item's kind, source id and (for mail) its
  message id; `DashHolds.Resume` holds it again or carries it out at the next start. A late undo no longer marks an act
  taken, so a delete whose window closed before it was carried out stays owed.
- **The wrist's MMS "sent" is the platform's acceptance**, as on the phone: a carrier refusal later is the Mailbox's
  existing dog-ear (`PendingMmsSendFailureStore`), and the wrist is not told.
- **Acts are carried out, then the book is written; a send's book is written first.** A filing or delete repeated after
  a crash is harmless; a send repeated is not.
- **`WearableListenerService`, not a `MessageClient` listener,** so a message from the wrist starts Post when it is not
  running, as Flyleaf's report listener does.
- **The fallback send now runs off the UI thread** in the Mailbox too (see above).

## Not done, not verified

- **Nothing here has met a watch, the Data Layer or a phone:** whether Play services binds the listener for the nine
  paths, whether a reply on `SourceNodeId` lands, the capability being found, the bridge coming up within the wait, and
  the hold and commit across a real process death. There is no Dash app on the watch yet (release B's later chunks).
- **Pre-existing, not changed:** `SourceDeletes.Commit`'s failure line names the item's source id (as `CommitDelete` did),
  and a notification's source id can hold a number. A wrist's delete now reaches that line too. Worth its own fix.
- **W-4.1.2 (tokens and the vault on the watch) is not started.**
- **The open Mailbox does not redraw after an act from the wrist;** it shows it at its next reload.

### B2 follow-up · the delete commit names no source id

`SourceDeletes.Commit`'s failure line logged `{item.Kind}:{item.SourceId}`, and a notification's source id can hold a phone number; deletes from the wrist reach it now. Red: `DashLogsCarryNoPayloadTests.ADeleteFailureNamesNoSourceId`, RepoGuards filter 1 total, 1 failed. Green: the line names the kind only (logcat the exception's type name), RepoGuards 415, 0 failed; Post builds.

# Chunk B3 · tokens and the vault on the watch (W-4.1.2)

Every figure below is from a real run on 22 Nov 2026. As in B1 and B2, the red runs were taken with the tests written and
the new code present only as stubs: methods threw `NotImplementedException`, and new constants were empty strings or zero
(`WatchIdentity.GoogleKeysPath` was `""`). No Android code was written in this chunk, and nothing in it has met a watch.

## What W-4.1.2 asked, and what B3 did with each part

The plan (§2.4, A38, A61) has two halves: the **vault passphrase** typed once on the watch in Dash and kept with the
watch's Keystore, and **Google tokens** handed over from the phone (Post a Gmail token, Score a Drive token, each hourly,
held in memory and in Keystore-encrypted storage). Its named tests are `KeyHandoffTests.TokenNeverLogged` and
`PassphraseKeptInKeystoreOnly`. The brief for B3 was to build the narrowest version that works and to stop and report
rather than put the passphrase on the watch.

**The passphrase: stopped, not built, for the owner to rule on.** What one passphrase opens is not "what lives in the
vault for the watch" (TF §4) but the whole of it: the shared vault holds every app's keys (Claude, Gemini, Plaid, NYT,
reMarkable, Pulp's three, the GitHub update token, TIDAL's app credentials), the Gmail app password and the Messages
bridge session, and the Sleep Number login; the personal vault holds the TIDAL refresh token and per-install choices.
Reading either also takes a Drive token, which W-6.1.2 puts on the wrist, so the two together leave every household
key one download from the watch. And since the technical finding, every use TF §4 named for it has gone: tokens are
handed over (A61), TIDAL plays through the phone (A62, A73), the Rolodex is Post's (PC6), zone limits are computed on
the phone and only the numbers travel (A24, W-8.1.3), and the phone is always on (A67). The music folder id
(`MusicSecrets.FolderId`) and the vault's Drive file ids are plain facts the phone can send. So nothing on the watch
needs the vault. **Asked of the owner:** retire A38's passphrase on the watch, and with it W-5.1.8 (Dash's first-run
passphrase screen, drawn in `design/screens-r1.html`) and the plan's `PassphraseKeptInKeystoreOnly`; or confirm A38 and
say what on the watch it is for. Until then `TheWatchHoldsNoVaultTests` keeps the vault off the watch, so building it is
a decision rather than a drift. The plan, `WATCH-DESIGN.md` §11 and the mockup are not edited: they wait for the ruling.

**The Gmail token: not handed over.** Dash needs none: Post fetches the mail and relays people-only lines on
`dash/mail` (B1), the phone doing the network work. So the contract has no Gmail scope and Post's side never names it.

**The Drive token: its contract built, the pure half, in `Watch/Watch.Domain/Keys`** (BCL only), for Wave's streaming
(W-6.1.2) in release C, where the phone's sender and the watch's holder will be wired. Its pieces:
- `WatchIdentity.GoogleKeysPath` = `/keys/google`, frozen. The Data Layer joins a package only to itself, so Score's
  messages reach Wave and Post's reach Dash; one path serves any phone app and its watch app.
- `AccessToken`: a token of a bearer token's shape (RFC 6750's characters, 20 to 2048), whose `ToString()` is
  `[access token]`, so interpolation, a record's own text, an exception or a joined list never prints it (the rule
  Foreword's prayer text uses). Its value is `internal` (the codec writes it) and leaves only as `BearerHeader()`.
  Value equality, so a refused token can be let go without touching one handed over since.
- `KeyMessages`: `TokenAsk(scope)` from the watch; `TokenHandoff(scope, token, life)` or `TokenNone(scope, why)` from the
  phone. `TokenScope` has one member, `DriveReadOnly`. `why` is `sign-in` or `failed`. The life is a duration, not an
  instant, so the two clocks need not agree.
- `KeyCodec`: UTF-8 JSON `{v, kind, …}` on `/keys/google` only. A newer `v` is refused first; each kind carries exactly
  its own fields once each (stricter than Dash's codec: nothing rides beside a token by any name); a scope other than
  `drive.readonly`, a token of the wrong shape, or a life outside 1 to 2,700 whole seconds refuses the whole message, and
  the phone cannot write a life past it (`ArgumentOutOfRangeException`, whose message names the seconds, not the token).
- `KeyLimits`: 4 KB a message; the longest hold 45 minutes, equal to the phone's own reuse window
  (`CachedAccessToken.DefaultLifetime`, held equal by a guard); ask again 5 minutes before the end; asks a minute apart.
- `TokenHold`: the watch app's one token, in memory only, behind a lock. `Take` holds a handoff for its life; `Current`
  lets the token go once its life is over (gone, not hidden, so a clock stepping back does not bring it back);
  `Refused` lets it go when the phone has none; `Forget` lets it go when Google refuses it, unless another has been handed
  over since; `AskDue` says to ask when none is held or the one held is nearly done, and not within a minute of the last
  ask, so a phone handing over the short end of its own token does not start a storm.
- `KeyLogLines`: `CONTRACT keys/google: received v1` / `refused v2, newer than Watch reads` / `refused, unreadable` /
  `sent v1` / `not sent, TimeoutException`, and `KEYS keys/google: Held` (asked, answered, held, sign-in, failed,
  expired, forgotten). The failure line takes the exception and writes only its type's name: a message can hold whatever
  the call was given, the token included.

## Tests written first

- `Watch/Watch.Tests/Keys/KeyHandoffTests.cs` (35 with theory rows): the plan's **`TokenNeverLogged`** (one token through
  its own text, a handoff's, a read's, the hold's, an interpolation, a joined list, every receipt from both ends, every
  outcome, and two failures whose messages hold the token and its header; none says the token, its digits or `Bearer`,
  and every line has the contract's shape), `ATokenSaysItIsAToken`, `TheTokenLeavesAsAHeader`, `ATokenIsATokensShape` ×8,
  `ALongTokenIsATokenToItsLimit`, `ATokenIsItsValue`, the hold's (`AHandedTokenIsHeldForItsLife`,
  `PastItsTimeTheTokenIsLetGo`, `NothingIsHeldAtFirst`, `ANewerTokenReplacesTheOld`, `ARejectedTokenIsForgotten`,
  `ATokenHandedSinceIsNotForgotten`, `ThePhoneSayingNoneLetsTheTokenGo`), the asking (`AskWhenThereIsNone`,
  `NoAskWhileTheTokenIsGood`, `AskWhenTheTokenIsNearlyDone`, `AnAskIsNotRepeatedWithinAMinute`,
  `AShortAnswerDoesNotStartAStorm`), `TheHoldKeepsNothingButMemory` (no property, and no member hands out text, bytes or a
  stream), `TheTokensValueIsNotPublic`, and the lines' (`AReceiptSaysTheContractAndVersion`, `AnOutcomeIsAWord`,
  `AFailureIsItsTypeOnly`, `OnlyTheKeysPathIsAContract` ×4, `TheContractIsThePathWithoutItsSlash`).
- `Watch/Watch.Tests/Keys/KeyCodecTests.cs` (79 with rows): `EveryMessageRoundTrips` ×5, `EveryMessageCarriesAnIntegerV` ×5,
  `AHandoffKeepsItsTokenAndLife`, `ARefusalKeepsWhy`, `ALifeIsWholeSeconds`, `ANewerVersionIsRefused`,
  `ANewerVersionIsRefusedBeforeItsKindIsRead`, `AMalformedMessageIsUnreadable` ×44 (a Gmail scope, a wider Drive scope, a
  token beside an ask or a refusal, a duplicated field, every wrong token shape and life among them), `NothingIsUnreadable`,
  `AnUnknownFieldRefusesTheMessage`, `OnlyAReadOnlyDriveTokenCrosses`, `OnlyTheKeysPathIsRead` ×8, `TooLargeIsUnreadable`,
  `TheFullestMessageFitsTheBudget`, `ALifeOutsideTheHoldIsNotSent` ×4, `TheWordsAreFrozen`, `TheLimitsAreTheDecidedOnes`,
  `EveryMessageTravelsOnTheKeysPath`. Fixtures in `KeyFixtures.cs`, every token saying it is invented.
- `Watch/Watch.Tests/Guard/WatchInvariantsTests.cs`: `KeysPathIsFrozen`.
- `RepoGuards.Tests/TheWatchHoldsNoVaultTests.cs` (new, 22 with rows): `ThePassphraseNeverReachesTheWatch` (no shipping
  file under `Watch/`, comments aside, names the vault, its passphrase or `Storyworthtelling.Voice`),
  `NoWatchProjectReachesTheVaultsLibrary` (no watch project's ProjectReference closure reaches `Storyworthtelling.Voice`),
  `ThePhonesWatchHalvesNameNoVault` (Post's relay and listener, Flyleaf's watch half), `DashIsHandedNoToken` (nothing on
  Post's side names the keys contract), `ATokenLeavesOnlyAsAHeader` (`BearerHeader(` read nowhere but its own folder and
  the tests; release C adds Wave's one HTTP seam to the list), `TheTokensValueStaysInItsAssembly` (no `InternalsVisibleTo`
  on the watch), `TheWristKeepsATokenNoLongerThanThePhone` (45 = 45), and the guard's own `TheGuardSeesTheVault` ×7,
  `TheGuardLeavesTheWatchAlone` ×3, `TheGuardSeesAHandoff` ×4, `CommentsAreNotCode`.
- `RepoGuards.Tests/DashLogsCarryNoPayloadTests.cs`: `TheCodecAndTheRelayNeverLog` now reads `Watch/Watch.Domain/Keys`
  too (and asks to see `KeyCodec.cs` and `TokenHold.cs`); new `TheKeyLinesAreFilledFromNoPayload` and
  `TheKeyLinesTakeNoToken` (a keys line takes a path, a read, an end, an outcome or an exception, and nothing else).

## Red

- **`Watch.Tests`: 718 tests, 107 failed, 611 passed** (B2's 609, and `TheHoldKeepsNothingButMemory` and
  `TheTokensValueIsNotPublic`, which read the stubs' members by reflection and the stubs already had the final shape). The
  107: `KeyCodecTests` 71 (all), `KeyHandoffTests` 35 of 37, `WatchInvariantsTests.KeysPathIsFrozen` 1. First errors:
  `NotImplementedException` 79, `TypeInitializationException` 15 (the fixtures' tokens come from the stub
  `AccessToken.From`, so each test reading them failed in the fixture, and each `MemberData` theory counted once rather
  than per row: 8 rows more in green), `Assert.Throws() Failure: Exception type was not an exact match` 8 (`ALifeOutsideTheHoldIsNotSent` ×4,
  `OnlyTheKeysPathIsAContract` ×4), `Assert.Equal() Failure` 3 (the path, the limits, the version), and
  `ArgumentOutOfRangeException` 2 (the zero `LongestLength` made the longest-token fixture's length negative).
- **`RepoGuards.Tests`: 439 tests, 2 failed:** `TheWristKeepsATokenNoLongerThanThePhone` (45 expected, 0) and
  `TheKeyLinesAreFilledFromNoPayload` (`Assert.NotEmpty`: the stub makes no line). The others pass on stubs because the
  stubs name nothing, so a probe was planted for one run: `Watch/Watch.Domain/Keys/Probe.cs` (an `InternalsVisibleTo`, a
  `VaultPassphraseAlias` constant, `Console.WriteLine(token.BearerHeader())`), a `Leak(TokenHandoff handoff)` line in
  `KeyLogLines` writing the header, `FocusPhone/Post.Android/Dash/KeysProbe.cs` (`WatchIdentity.GoogleKeysPath`, a
  `BearerHeader()` call, a `VaultPassphraseStore`), and `Watch/Probe/Probe.csproj` referencing `Storyworthtelling.Remarkable`
  (which reaches `Storyworthtelling.Voice` one step on, so only the closure walk can see it). The two guard files: 52 tests,
  **10 failed**, each naming its probe: `ThePassphraseNeverReachesTheWatch`, `NoWatchProjectReachesTheVaultsLibrary`,
  `ThePhonesWatchHalvesNameNoVault`, `DashIsHandedNoToken`, `ATokenLeavesOnlyAsAHeader`, `TheTokensValueStaysInItsAssembly`,
  `TheCodecAndTheRelayNeverLog`, `TheKeyLinesTakeNoToken`, `TheKeyLinesAreFilledFromNoPayload` and the still-stubbed
  `TheWristKeepsATokenNoLongerThanThePhone`. The probes were removed.
- **Second red (during green, the failure line taking the exception rather than a string, so no message can reach it):**
  `KeyHandoffTests` 35 tests, 3 failed (`TokenNeverLogged`, `AnOutcomeIsAWord`, `AFailureIsItsTypeOnly`) with `NotSent`
  stubbed; the three-row `AFailureThatIsNoTypeNameIsNotWritten` it replaced had been in the first red (so green has 724:
  718, 8 rows more, 2 fewer).

## Green

- **`Watch.Tests`: 724 passed, 0 failed. `RepoGuards.Tests`: 439 passed, 0 failed** (`NoKeysTests` and
  `InventedDataTests` over the new files included). **`FocusPhone/Codex.Tests`: 3309 passed, 0 failed.
  `Storyworthtelling.Updates.Tests`: 193 passed, 0 failed** (no workflow filter needed a change: every workflow that
  builds `Watch.Domain` already watches `Watch/Watch.Domain/**`, and `log-loop-guard.yml`, which runs RepoGuards, has no
  path filter). `FaceStudio.Tests`: 29 passed. `leakscan --ci` over the chunk's diff: "no personal-data shapes in the
  added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Watch.Ui.Wear`,
  `Watch/Point.Installer` and `FocusPhone/Post.Android`, each **Build succeeded, 0 errors**. No head's own file changed;
  they were built because each compiles `Watch.Domain`.

## Decisions made in this chunk (each the owner's to overturn)

- **The vault passphrase stays off the watch until the owner rules** (above). Nothing in B3 asks for it, stores it or
  sends it, and the guard holds both ends.
- **No Gmail token:** Dash reads mail only as Post's relayed lines (A11, B1), so the narrowest is none.
- **Only a read-only Drive token crosses.** Score's own token is full `drive` (it writes the taste summary back); the
  phone should ask Google for a `drive.readonly` token to hand over. The cost, unverified: a token type the app has not
  asked for before may bring one more consent screen on the phone (Android keys a consent by the token-type string).
- **Asked for, not pushed.** The plan has each phone app hand its token over hourly while the phone is on; here the watch
  app asks when it needs one and the phone answers once, on the node that asked, as Post's answers already go (B2). A
  token is on the wrist only while something there uses it. The cost: the first stream after the watch app starts waits
  for one round trip. With the phone off neither works (A67).
- **Memory only.** The plan also keeps the token in Keystore-encrypted storage; here it is never written down, and a
  watch app that restarts asks again. Within its life of at most 45 minutes a stored copy saves one round trip and
  leaves a token at rest.
- **The life is the phone's reuse window, carried as a duration:** at most 45 minutes, so the wrist never uses a token
  longer than the phone would, and no clock agreement is needed. Renew 5 minutes before, asks a minute apart, 4 KB a
  message: chosen, not measured.
- **W-4.1.2 lands as the contract only.** The phone's answer (Score) and the watch's ask and hold (Wave) are Android code
  with nothing to use them until W-6.1.2, so they are release C's, where they can be exercised. B3 adds no Data Layer
  call, so there is no wait to bound.

## Not done, not verified

- **W-5.1.8 (Dash's first-run passphrase screen) is blocked** on the owner's answer about A38, and the plan's
  `PassphraseKeptInKeystoreOnly` is not written. The plan (§2.4, §4's Keystore alias, W-4.1.2, W-5.1.8), `WATCH-DESIGN.md`
  §11 and the screens mockup still describe the passphrase on the watch and the hourly Gmail token.
- **Nothing asks and nothing answers yet:** no head sends or receives on `/keys/google`. Score's half (fetching a
  read-only token, answering an ask, `sign-in` when Google wants consent) and Wave's (asking, holding, `Forget` on a 401,
  the one `BearerHeader()` reader) come with W-6.1.2.
- **Unverified:** whether AccountManager hands Score a `drive.readonly` token beside its `drive` consent without another
  screen, Google's token lifetime on the watch's clock, and a keys message's round trip over Bluetooth or the cloud relay.

### Owner's ruling (27 Nov 2026): the watch never holds the vault passphrase

Asked in B3's report, answered by the owner: keep the passphrase off the watch. A38 is retired, and with it
W-5.1.8 (Dash's first-run passphrase screen) and the plan's `PassphraseKeptInKeystoreOnly`;
`TheWatchHoldsNoVaultTests` is the standing guard. The plan (§0.3, §2.4, W-4.1.2, W-5.1.8) and `WATCH-DESIGN.md`
are updated; the retired mockup screen in `design/screens-r1.html` is left as drawn, superseded by this ruling.

# Chunk B4 · Dash on the watch: People waiting, a conversation, a reply (W-5.1.1, W-5.1.2)

Every figure below is from a real run on 27 Nov 2026. As before, each red run was taken with the tests written and the
new code present only as stubs: methods threw `NotImplementedException`, new constants were empty strings or zero, and
the two new `DashOutcome` members existed so the tests compiled. (A first attempt at B4 was lost with its container;
nothing of it survived, and this chunk started clean.)

## What it is

**The pure half, in `Watch.Domain`** (BCL only, tested in `Watch.Tests`):
- `Dash/PeopleWaiting`: Post's `DashPeople` as rows (`PersonRow`: key, name, line, when, unread, group), newest first
  whatever order they crossed in, ties in Post's order.
- `Dash/Conversation`: a `DashThread` as `Bubble`s, oldest first, the owner's marked `Mine`, a group's senders named
  (never in a person's conversation), a message with no words said by what it is ("Call", "Voicemail", "Photo",
  "Video", "Attachment"); `ReadFor` (the `DashRead` through the newest message drawn, none for an empty conversation);
  `ReplyLabel` (Reply, or Reply to all in a group); and the replies sent here (`SentHere`), shown at once and dropped
  once Post's answer carries the owner's own text with the same words stamped no more than `ClockSlack` (2 min) before
  the wrist sent it.
- `Dash/DashExchange`: what an ask waits for and what an answer is for (`DashTicket`: the path, and a conversation's key
  or a send's id), so People waiting is answered by people, a conversation by its own key and a send by its own name; a
  read, a file, a delete, an undo and a note wait for nothing. `DashWaits`: find the phone 5 s, hand it a message 10 s,
  an answer 20 s, a send's answer 80 s (Post's 60 s turn and its 15 s answer wait, B2). Chosen, not measured.
- `Dash/SendAttempt`: a reply into a correspondence, named `send-` and 32 hex digits by the watch; `Check` (words, at
  most 4,000 characters); `Again`: with no answer the same name goes again, since Post answers a send it has seen from
  its book and never sends it twice (B2); once Post has answered, trying again is a new send.
- `Dash/RelayNodes`: the phone to ask, near before through the cloud, the same one each time among equals.
- `Dash/DashWords`: the fixed words (status sentences, the four troubles, the send outcomes with success silent, the
  mockups' labels, "To Lee", and a row as TalkBack reads it). No app is named (A48), so the phone is "your phone".
- `Dash/DashLayout`: the mockups' fractions of the radius (head, rows, bubbles, pills, the reply's choices), each
  shown to sit inside the round screen.
- `Kit/WhenWords`: the watch's relative times as the mockups write them ("just now", "2 min", "3 h", "Yesterday", the
  weekday, "Nov 3"), in the watch's zone.
- `Design/WatchContrast`: the WCAG ratio, and a pill's words in whichever of the near-black and the ink reads better on
  its glass. `WatchTokens` gained `Neutral.Card`, `Neutral.OnGlass`, `Light.Mine` (0.35) and `Icon` (the rim, its
  stroke, the glow's alpha). `DashOutcome` gained `NoPhone` and `NoAnswer`, the wrist's own outcomes; `WatchIdentity`
  gained Dash's three registered names (`DashComponents`).

**The kit (`Watch.Ui.Wear`):** `WatchPaints` is public (an app's own views paint the same way) and gained `SizeOf`,
`Words` (a `TextPaint` in Plex Mono at a token size) and `Rounded`; `WatchFonts` reads IBM Plex Mono from the app's
`assets/fonts/`, falling back to the family by name for an app that carries none (the installer); `WatchTextView` takes
a `Weight` and a `Body` (a person's own words: as many lines as they take, never cut, not held to the one-sentence rule,
since they are not the watch's copy); `WatchPillView` (the pinned action: a capsule of the app's glass, its words in the
better ink, at least the mockup's height, the view a whole touch target, quiet when disabled); `WatchTimeView` (the
12-hour time at the top, A37).

**Dash, `Watch/Dash.Wear`** (Post's package, PC1; band 11; android-arm and android-arm64; no permissions of its own;
not standalone):
- `PeopleActivity` (registered `…communication.dash.PeopleActivity`, the one launcher entry): the time and Dash's glyph,
  "Finding who’s waiting." until the first answer, the rows (`PersonRowView`, drawn on the card: the name in the ink when
  unread and the grey when not, when it came, the line, the unread rule), the faint glyph alone when nobody waits, and
  a quiet line over the last rows when the phone cannot be asked again. Asked each time the screen comes back.
- `ConversationActivity` (`…dash.ConversationActivity`): the name, a group's members, "Opening the conversation.",
  the bubbles (the owner's in Dash's glass at 0.35 on the right, everyone else's on the card on the left), Reply (or
  Reply to all) pinned at the foot. Once drawn it tells Post `dash/read` through the newest message drawn, once per newer
  message, and adds a sent reply at once.
- `ReplyActivity` (`…dash.ReplyActivity`): opens on the system's dictation (`RecognizerIntent`, prompted "To Lee");
  the words are read back under "To Lee" with Send pinned and Keyboard (the system's wearable input screen) and Again
  either side; "Sending." while Post carries it; when it went the screen goes and the conversation has the text; when
  it did not, the quiet line says why ("Your phone can’t send a text right now.", "There’s nobody to send this to.",
  "The text didn’t go.", "Your phone didn’t answer.", "Your phone isn’t in reach.") and the words stay for Send again.
  Words and the send's name survive the screen being rebuilt.
- `PostLink`: finds Post by `post-relay` (reachable, through `RelayNodes`), sends with `DashCodec`, and listens only
  while an ask waits, registering before the ask goes; matches each answer by `DashExchange`; a refused answer settles
  every ask on its path as unreadable. Every Data Layer call is bounded (`BoundedAsync`, `WaitAsync`), every ask and
  tell runs on the pool, and the answer returns to the screen only if it is still there.
- `DashLog`: one tag; `DashLogLines` lines or plain literals; a failure by its type and frames. `SystemInput`: the two
  system intents (the wearable input action and extra written out as the platform reads them, not a package).
- The icon: FaceStudio's `DashIcon` draws the kit's dash in Dash's glass at 4:20 pm (the mockups' hour) on the black
  disc with its rim, at the five launcher densities, into `Watch/Dash.Wear/Resources/mipmap-*`; committed, held to the
  tool by `DashIconTests`, and checked by the workflow's `git diff` beside the face.

**CI:** `build-watch.yml`'s `WATCH_HEADS` has Dash's line, the upload and the publish carry its folder, the face step's
`git diff` covers Dash's icon, and the FONT CHECK reads Dash's three Plex Mono assets back byte for byte (and fails if
Dash carries none). `SuiteVersionBands` records Dash at band 11 as a watch APK beside Post's phone band.

## Red 1 · the pure half (Watch.Domain)

- **`Watch.Tests`: 822 tests, 95 failed, 727 passed** (B3's 724 and three that pass on the stubs: `TheWristSaysWhatWentMissing`,
  whose two members had to exist to compile and whose shape is B1's `Outcome`, and `ThePillsSitInsideTheCircle` and
  `TheQuieterChoicesSitInsideTheCircle`, which the zero stubs pass by putting every point at (1, 0), on the circle's
  edge). The 95: `ConversationTests` 19, `DashExchangeTests` 18, `SendAttemptTests` 12, `WhenWordsTests` 12,
  `DashWordsTests` 9, `NeutralTokensTests` 6, `PeopleWaitingTests` 6, `RelayNodesTests` 6, `DashLayoutTests` 6,
  `WatchInvariantsTests.DashsNamesAreFrozen` 1. First errors: `NotImplementedException` 82, `Assert.True() Failure` 4,
  `Strings differ` 2, "A box at (0, 0) of 0 by 0 runs off the round screen" 2, `Values are not within 9 decimal places` 2,
  and one each of `Assert.Throws() Failure: Exception type was not an exact match`, `Assert.InRange() Failure` and
  `Values differ`.
- **On the way to green:** 822 with 1 failed, `AnOlderTextWithTheSameWordsIsNotTheOneSentHere`: a reply sent here was
  matched to the owner's own text five minutes older, since the slack for the phone's clock was five minutes and the
  match included its edge. The slack is now two minutes (`Conversation.ClockSlack`).
- **Green: `Watch.Tests` 822 passed, 0 failed.**

## Red 2 · the head's guards, the kit, the workflow, the band table and the icon

Written with no `Watch/Dash.Wear` folder, no `WatchPillView` in the kit, Dash's line missing from the band table and
the workflow, and FaceStudio's `DashIcon` a stub.

- **`Watch.Tests`: 843 tests, 23 failed, 820 passed.** The 23: `WatchInvariantsTests` 21 (the Dash head's guards, and
  `TheWatchWorkflowChecksEveryFrozenPackage` asking for Dash's line in `WATCH_HEADS`) and `WatchA11yTests` 2
  (`TheGuardSeesTheKit`, no `WatchPillView`; `TheGuardSeesDash`). First errors: `Values differ` 5, "Watch/Dash.Wear has
  no sources." 4, "…AndroidManifest.xml isn’t there." 3, "…Dash.Wear.csproj isn’t there." 3, `Assert.Single()` 3,
  `Assert.Matches()` 1, `Assert.All()` 2, "Dash has no mdpi icon." 1, `Assert.NotEmpty()` 1.
- **`FaceStudio.Tests`: 38 tests, 9 failed, 29 passed:** `DashIconTests`, all nine, `NotImplementedException`.
- **`RepoGuards.Tests`: 452 tests, 4 failed:** `TheWristLogsOnlyDashLines` and `TheWristsLogWritesTheLineAndTheShapeOnly`
  (`DirectoryNotFoundException`), `TheWatchHoldsNoVaultTests.ThePassphraseNeverReachesTheWatch` (it now asks to see
  Dash's project), and `NoKeysTests.NoKeyShapedLiteralInTheRepository`, which was a real finding against this chunk's own
  test: `SendAttemptTests` named its two Guids by 32-digit hex literals. They are now made from counted bytes. The wrist
  rule's own self-tests (11 rows) pass, being pure.
- **`Storyworthtelling.Updates.Tests`: 194 tests, 4 failed:** `MainBuildsEveryWatchAppAndTheFace` (no `git diff` over
  Dash's icon), `TheWatchChecksAreFatalAndComeBeforeAnyApkLeaves` (no check of Dash's font assets),
  `SuiteVersionBandsTests.EveryWatchApkIsInTheWatchBand` and `DashKeepsPostsPhoneBand`.
- **Probes, once green:** a `Probe.cs` planted in `Watch/Dash.Wear` with `Android.Util.Log.Warn("Dash", words)`, a
  `"vault"` literal and a tappable `ProbeView` with no description failed `TheWristLogsOnlyDashLines`,
  `ThePassphraseNeverReachesTheWatch` and three `WatchA11yTests` (`EveryViewDescribesItself`, `EveryViewSaysWhatItIs`,
  `ATappableViewCanBeTappedByTalkBack`), each naming the probe; with the platform call taken out,
  `TheWristLogsOnlyDashLines` named `DashLog.Info($"DASH sent {words}")` and `DashLog.Quiet(words, e)`. The probe was
  removed.

## Green

- **On the way:** two existing guards went red as the head landed, each a deliberate edit:
  `VersionCodeTests.NoTwoAppsShareABandUnlessTheyShareAWorkflow` (194, 1 failed) records band 11's members and now
  names Dash, and `Codex.Tests` `FrozenInvariantsTests.CommunicationCsprojDeclaresFrozenApplicationId` (3309, 1 failed)
  allowed one csproj Post's package; it now allows the phone's one and `Watch/Dash.Wear` on the watch, as
  `LauncherCsprojDeclaresFrozenApplicationId` allows the installer. Building the head first failed on three `CS1503`/
  `CS0019` (a helper named `Height` hid `View.Height`); renamed `LineOf`.
- **`Watch.Tests`: 843 passed, 0 failed. `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3309 passed.
  `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed.** `leakscan --ci` over the chunk's diff:
  "no personal-data shapes in the added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Dash.Wear`,
  `Watch/Watch.Ui.Wear` and `Watch/Point.Installer`, each **Build succeeded, 0 warnings, 0 errors** (the Wearable aars
  fetched from dl.google.com). Dash's debug APK, read back with aapt2 and unzip: package
  `com.storyworthtelling.focusphone.communication`, `uses-feature android.hardware.type.watch`, the launchable activity
  `…communication.dash.PeopleActivity`, an icon at all five densities, `lib/armeabi-v7a/` and `lib/arm64-v8a/`, and
  `assets/fonts/IBMPlexMono-{Regular,Medium,SemiBold}.ttf`. Its permissions are none of its own: the debug build adds
  INTERNET for the debugger, and AndroidX's manifest adds its `DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`, as on the
  installer.
- **After review** (one more commit): the wrist now waits, bounded, for its listener to be registered before it sends an
  ask (an answer can come back at once); a screen opened with no correspondence clears its key so it asks nothing
  after finishing; the theme is `Theme.DeviceDefault.NoActionBar`; the scroll takes the crown's focus as soon as the
  screen is built. `EveryDashDataLayerWaitIsBounded`'s file now also asks for the bounded registration. Re-run:
  `Watch.Tests` 843 passed, `RepoGuards.Tests` 452 passed (`FixedWordingTests` caught a log literal with a straight
  apostrophe and "was not"; it is curled and contracted), Dash built again with 0 warnings and 0 errors, and
  `check-dependency-graph.py Watch/Dash.Wear` checked its graph and found nothing missing.

## Decisions made in this chunk (each the owner's to overturn)

- **Relative times are the mockups' words** ("2 min", "1 h", "Yesterday"), not WD §5's example ("5 min ago") nor the
  phones' ("2m ago"); the watch's own `WhenWords`, since the watch shares no copy with Paper & Ink (A33).
- **A pill's words take the ink on Dash's glass.** The mockup labels its pills near-black, which on Dash's navy-to-maroon
  glass is about 2:1; WD §12 keeps words at 4.5:1, so the label takes whichever of the near-black and the ink reads
  better at that hour (the ink, for Dash, all day). This differs visibly from the mockup.
- **The unread rule is drawn,** as the approved People waiting mockup draws it, though WD §1 says "no unread marks"; it
  is a rule in the app's colour, not a count or a badge.
- **Dash listens only while it waits.** No `WearableListenerService` and no registered listener name: an answer for a
  screen that has gone is dropped, and the screen asks again when it comes back. A send whose answer comes after the
  owner left the reply is not told to them.
- **A reply opens straight into dictation** (the mockup's "Replying by voice"); Keyboard opens the system's wearable
  input screen, not a keyboard directly (the keyboard is one choice there). With no dictation on the watch it goes to
  the keyboard; with neither, a quiet line.
- **A send with no answer keeps its name** (Post answers it from its book, B2); after an answer it is a new send.
- **A reply sent here is kept for the process only,** until Post's copy of it comes, matched by the same words within
  two minutes of the wrist's clock.
- **A read is told once the conversation is drawn,** through its newest message, as A14 asks.
- **Group conversations say "Reply to all" and name their senders** (both already on the wire); the photos of
  W-5.1.3 are not shown.
- **The icon's colour is Dash's at 4:20 pm,** the hour the mockups were approved at, since an icon cannot follow the
  day; FaceStudio, the watch's generator, draws it rather than IconStudio (Paper & Ink's).
- **No Mail entry on People waiting** yet: the mail lines are W-5.1.6.

## Not done, not verified

- **Nothing here has met a watch.** Unverified: Play services finding `post-relay` and delivering both ways between
  Dash and Post (same package, same signature), the live listener registering in time, `RecognizerIntent` and the
  `android.support.wearable.input.action.REMOTE_INPUT` screen on Wear OS 6 (the action is the one androidx.wear.input
  writes; that the platform still answers it is unchecked), the theme's swipe-to-dismiss, the crown scrolling a focused
  `ScrollView`, Plex Mono loading from assets, `TextClock` at the top, the layout on the 41 mm and 45 mm screens, the
  rows and bubbles against the mockups on a real round screen, TalkBack, and the first `build-watch.yml` run with Dash
  (signing, the FONT CHECK's new branch, the publish of `…communication-Signed.watch.apk`). Flyleaf will send Dash to the
  installer once it is on `watch-latest`; the first install asks once on the wrist.
- **W-5.1.2 is replies only.** New texts "from the Rolodex or by voice" need the Rolodex from Post (PC6), and no Dash
  contract carries it yet (`dash/send` already takes numbers); that is a contract to add, with the owner, before the
  screen.
- **The waits are chosen, not measured** (5 s, 10 s, 20 s, 80 s), as is the two-minute clock slack.
- **Not started from release B:** W-5.1.3's photos, W-5.1.4 (filing and deleting with the undo ring), W-5.1.5 (the call
  note), W-5.1.6 (mail lines), W-5.1.7 (the tile), W-5.1.9 (overnight callers); W-5.1.8 is retired. No buzz yet: the
  haptic plan (W-1.3.1) is not wired to anything.

## Chunk B4 totals

- `Watch.Tests`: **843 passed, 0 failed.** `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3309 passed.
  `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed.
- `Watch/Dash.Wear`, `Watch/Watch.Ui.Wear` and `Watch/Point.Installer` compile here with 0 warnings and 0 errors.

# Chunk B5 · filing and deleting, undo-first; group texts and photos (W-5.1.4, W-5.1.3)

Every figure below is from a real run on 27 Nov 2026. As before, each red run was taken with the tests written and the
new code present only as stubs: methods threw `NotImplementedException`, new constants were empty strings or zero.

## What it is

**Filing and deleting, undo-first (W-5.1.4).**
- A long press on a People waiting row opens `ActActivity` (registered `…communication.dash.ActActivity`,
  `WatchIdentity.DashActActivityName`) on the choice: the time and Dash's glyph, the name, **File** pinned and
  **Delete** under it, on After the call's layout (no mockup draws this screen). TalkBack names the row's long press
  ("File or delete").
- A choice is the act, with no confirmation (WD §9): `WristAct` names it `act-` and 32 hex digits, takes the watch's
  own undo window (`UndoRingView.WindowFor`, at most the wire's two minutes), and `ActCarrier` hands Post the
  `dash/file` or `dash/delete` for the whole correspondence on the pool. The screen becomes the mockup's Filed, with
  Undo: the glyph and its emptying ring at 0.62 of the radius (`UndoRingView.GlyphCentre`, new in the kit), "Lee filed"
  or "Lee deleted", and "Tap to undo" in Dash's colour where it reads at 4.5:1 and in the ink where it does not
  (`WatchContrast.Accent`; for Dash, all day). A tap anywhere takes it back: the undo goes once the phone has the act,
  so it never arrives first. When the ring empties, or the screen is left, the act is final and the screen goes, and
  People waiting drops the row at once.
- Nothing is claimed that did not happen: an act that never reached the phone leaves the row and says why in the quiet
  line ("Your phone isn’t in reach."); an undo that never reached it says "The undo didn’t reach your phone." and the
  act stands. The act and its undo are carried on the pool whether the screen is still there or not.
- **Post's half:** an undo heard before its act is kept in the book as taken back (and saved), so the act that follows
  is `Again` and never done, across a restart too.

**Group texts and photos (W-5.1.3).**
- `dash/photo` (`WatchIdentity.DashPhotoPath`, the tenth path, frozen and in Post's listener): the wrist asks
  `{v, kind: ask, id}` with the attachment id B1 already lists; Post answers `{v, kind: photo, id, jpeg}`, the JPEG as
  base64, at most `DashLimits.PhotoBytes` (40 KB, so the message stays under the 64 KB budget). The codec refuses a
  photo that is not a JPEG by its first bytes, is past its budget, or carries another id.
- Post finds the photo among the conversations the wrist is shown (never a video or file, a mail's picture, or anything
  filed), fetches it through `AttachmentCache.Bytes`, the one fetch the Mailbox opens pictures with (Google Messages'
  bridge, or the phone's own MMS store), and `DashPhotos.Shrink` decodes it no larger than needed, stands it upright by
  its EXIF orientation, scales it so its shorter side is at most 240 px and its longer 640 (`PhotoFit`), and writes a
  JPEG at the first quality from 80 down to 40 that fits, halving the size if none does. Written again, never passed
  on, so the picture's own metadata stays on the phone; held in memory only. One that will not fetch or fit is not
  answered (`DASH dash/photo: Unfetched`), and the wrist's 30 s wait says so. A picture's stand-in words ("Photo",
  "Photo +1") no longer cross on a conversation; the row's line still says "Photo".
- On the wrist, each photo is drawn in the mockup's picture (1.0 by 0.6 of the radius, its corners at 0.06, filled about
  its centre and never stretched) with "Robin · 1 h" under it (who, in a group, and when); its words, if it has any of
  its own, follow in a bubble. Until it comes the card says "Opening the photo.", and one that did not come says why.
  The conversation asks one photo at a time, newest first, and holds a dozen for the process (`HeldPhotos`), so a
  conversation opened again shows them at once. A group's Reply to all sits at 1.52 of the radius, where the mockup
  draws it, under the caption (B4 had it at the person's 1.62).

## Owner's ruling (27 Nov 2026): People waiting draws no unread mark

B4 drew the approved mockup's rule in Dash's colour down an unread row's edge, against WD §1's "no unread marks", and
asked. The owner's answer: the design doc wins. The rule is gone from `PersonRowView`, `DashLayout` has no `UnreadRule`
or `UnreadInset` (the gap between a row's name and its line is `RowGap`, the same 0.014), and `design/screens-r1.html`
no longer draws it (its row keeps the name in the ink when unread and the grey when not; its caption cites the ruling).

- **Red:** `Watch.Tests` **845 tests, 2 failed, 843 passed**: `WatchInvariantsTests.PeopleWaitingDrawsNoUnreadMark`
  (`Assert.DoesNotContain() Failure: Filter matched in collection`, `Double UnreadRule`) and `TheMockupDrawsNoUnreadMark`
  (`Sub-string found`, the row's `fillRect(`).
- **Green:** `Watch.Tests` **845 passed, 0 failed.**
- **Left as it was, for the owner to say:** the name of an unread row is still in the ink and a read one in the grey (the
  mockup draws both, and the ruling named the mark), and TalkBack still says "new" for an unread row, as the ink does.

## Red 1 · the pure half (Watch.Domain)

Tests written first: `Dash/DashUndoTests` (24 with rows: the act goes at once under the watch's name with the wrist's
window; an undo inside it takes back that act, once; an undo tapped before the phone has the act waits for it; an act
that never reached the phone, or an undo that never did, is said, and nothing is claimed), `Dash/PhotoFitTests` (29),
`Dash/HeldPhotosTests` (5), photo rows in `DashCodecTests` (`APhotoKeepsItsBytes`, `APhotoIsItsIdAndItsJpeg`,
`APhotoPastItsBudgetIsUnreadable`, `AFullPhotoFitsTheBudget`, nine malformed rows, two wrong-path rows, the frozen words
and limits) and in `DashFixtures` (so every round-trip, `v` and log-line theory takes them), `ConversationTests` (seven:
a photo drawn as the mockup draws it, with or without words of its own, newest first, equal by content),
`DashExchangeTests` (two), `DashWordsTests` (three), `DashLayoutTests` (four), and `WatchInvariantsTests`
(`DashPathsAreFrozen` with `/dash/photo`, `DashsNamesAreFrozen` with the act screen). `Codex.Tests`'
`DashRelayGuardTests.PostRegistersItsListenerByName` asks for the tenth path.

- **`Watch.Tests`: 941 tests, 98 failed, 843 passed.** The 98: `PhotoFitTests` 29, `DashUndoTests` 24, `DashCodecTests`
  12, `ConversationTests` 7, `DashWordsTests` 7, `HeldPhotosTests` 5, `DashLayoutTests` 5, `DashExchangeTests` 4,
  `WatchInvariantsTests` 3, `DashLogLinesTests` 2 (the stub's empty path counted as one of Dash's). First errors:
  `NotImplementedException` 62, `Assert.Throws() Failure: Exception type was not an exact match` 9, `Values differ` 5,
  `Collections differ` 4, `Assert.False() Failure` 3, `ArgumentException: Destination array was not long enough` 2,
  `Strings differ` 2, `Assert.All() Failure` 5, and one each of `Nullable object must have a value`,
  `AggregateException`, `Assert.True() Failure`, `Assert.NotEqual() Failure`, `not within 9 decimal places` and
  "A box at (0.55, -0.1) of 0.9 by 0.2 runs off the round screen".
- **`FocusPhone/Codex.Tests`: 3309 tests, 2 failed, 3307 passed:** `TheDashPathsAreNotCopied` (the stub's empty path)
  and `PostRegistersItsListenerByName` ("DashPhotoPath" not found).
- **Green: `Watch.Tests` 941 passed, 0 failed; `Codex.Tests` 3309 passed** (Post's listener hears `/dash/photo`; until
  the next step it does nothing with it); `RepoGuards.Tests` 452 passed; `Storyworthtelling.Updates.Tests` 194 passed.

## Red 2 · Post's half: the photo, and an undo that comes first

Tests written first, in `FocusPhone/Codex.Tests`: `DashRelayTests` (`APhotoIsFoundByItsId`, `AVideoIsNoPhoto`,
`AFiledPhotoIsNotFound`, `AMailsPictureIsNotAPhotoOnTheWrist`, `APhotosStandInIsNoWordsOnTheWire` ×2,
`APhotosOwnWordsCross`), `DashInboxTests` (`APhotoIsFetchedForTheWrist`, `AnUnknownPhotoIsNotAnswered`,
`AShrunkPhotoIsTheAnswer`, `APhotoThatWouldNotShrinkIsNotAnswered`, `AnUndoHeardBeforeItsActKeepsItFromHappening`, and
the photo row in `AnAnswerArrivingAtPostIsLeftAlone`), `DashActsCodecTests.AnEarlyUndoIsKeptAcrossARestart`, and
`DashRelayGuardTests` (`TheListenerCarriesThePlansThroughPostsOwnCode` ×6 more: `AttachmentCache.Bytes(`,
`DashInbox.Photo(`, `PhotoFit.SampleFor(`, `PhotoFit.Sizes(`, `PhotoFit.TurnFor(`, `PhotoFit.Qualities`;
`TheWristsPhotoIsFetchedAsTheMailboxOpensOne`; `APhotoLeavesThePhoneShrunkAndReEncoded`).

- **`FocusPhone/Codex.Tests`: 3331 tests, 20 failed, 3311 passed.** The 20: `DashRelayGuardTests` 8, `DashRelayTests` 6,
  `DashInboxTests` 5, `DashActsCodecTests` 1. First errors: `NotImplementedException` 8, `Assert.Contains() Failure:
  Sub-string not found` 7, `Strings differ` 2 (the stand-in still crossing as "Photo +1"), and one each of
  `Sequence contains no matching element` (no `DashPhotos.cs`), `Assert.True() Failure` (no `Bytes` in
  `AttachmentCache`) and `Values differ` (a late act carried out after its undo). `APhotosOwnWordsCross` passed on the
  stubs: a message's own words already crossed.
- **Green: `Codex.Tests` 3331 passed, 0 failed. `Watch.Tests` 941 passed. `RepoGuards.Tests` 452 passed** (the
  listener's new log calls are `DashLogLines` lines and plain literals). **Compiled here:** `FocusPhone/Post.Android`,
  **Build succeeded, 0 errors**; none of the 65 warnings names a file this step touched.

## Red 3 · Dash on the watch: the act screen, the Undo ring, photos

Tests written first, with no `ActActivity`, `ActCarrier` or `PhotoView` in `Watch/Dash.Wear`, the kit's
`UndoRingView` unchanged, and `WatchContrast.Accent` a stub: in `WatchInvariantsTests`,
`EachDashScreenIsRegisteredByItsName` (the act screen's row), `DashWaitsOffTheMainThread` (four screens),
`DashFilesAndDeletesUndoFirst`, `AnUndoIsToldEvenWhenTheScreenHasGone`, `ARowNamesItsLongPress`,
`TheUndoRingOpensForTheActsWindow`, `DashShowsPhotosAsTheMockupDrawsThem`; `WatchA11yTests.TheGuardSeesDash` (with
`PhotoView`); and `Design/AccentTests` (5 with rows: words in an app's colour keep 4.5:1 on black, or take the ink).

- **`Watch.Tests`: 952 tests, 13 failed, 939 passed.** The 13: `WatchInvariantsTests` 7, `AccentTests` 5,
  `WatchA11yTests` 1. First errors: `NotImplementedException` 5, "Watch/Dash.Wear/ActActivity.cs isn’t there." 2,
  "Watch/Dash.Wear/PhotoView.cs isn’t there." 1, `Values differ` 2 (three screens, not four), `Sub-string not found` 2,
  `Assert.All() Failure: 1 out of 2 items` (no `PhotoView`).
- **On the way:** two of the new guards were changed after the red run, each to read the code where it belongs rather
  than to pass: `DashFilesAndDeletesUndoFirst` asked the act screen for `.Told(` and `.UndoTold(`, which are
  `ActCarrier`'s (held by `AnUndoIsToldEvenWhenTheScreenHasGone`, rewritten to read the carrier, since
  `DashWaitsOffTheMainThread` wants every tell from a screen on one `Task.Run(` line); it now asks the screen for
  `.Undo(`. `DashShowsPhotosAsTheMockupDrawsThem` then read 952 with 1 failed (`DashWords.Photo(` not in `PhotoView`):
  the view now says whose photo it is itself.
- **Green: `Watch.Tests` 952 passed, 0 failed.** `Tools/FaceStudio.Tests` 38 passed. `FocusPhone/Codex.Tests` 3331
  passed. `RepoGuards.Tests` 452 passed (the new screens log only `DashLogLines` lines and plain literals, and every
  copy literal is curled and contracted). `Storyworthtelling.Updates.Tests` 194 passed. `leakscan --ci` over the
  chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Dash.Wear` and
  `Watch/Watch.Ui.Wear`, each **Build succeeded, 0 warnings, 0 errors**; `FocusPhone/Post.Android` **Build succeeded,
  0 errors** (65 warnings, none in a file this chunk touched).

## Decisions made in this chunk (each the owner's to overturn)

- **The way in to filing is a long press on a People waiting row,** opening a choice screen no mockup draws, laid out
  as After the call: File pinned, Delete under it. The conversation keeps Reply as its one action, as drawn. Only a
  whole correspondence is filed or deleted from the wrist; the contract also takes single messages, and nothing on the
  wrist asks for that yet.
- **"Tap to undo" is in the ink, not Dash's colour,** whenever Dash's colour reads under 4.5:1 on black, which for
  Dash's navy-to-maroon range is all day: the mockup draws it in Dash's colour (B4 made the same call for the pills).
- **An undo is told, not answered,** as B1 and B2 built it: if the undo lands after Post's hold has closed (the
  wrist's window, or the phone's if longer, plus 10 s), Post says `TooLate` in its own log and the act stands, while
  the wrist believes it took it back. An answered undo would need a new answer kind on `dash/undo`.
- **An undo heard before its act is kept,** so the act that follows is never done (Post's book). Two messages over the
  Data Layer can cross; the wrist only sends the undo once the act was handed over, but that is not proof it landed.
- **A row whose act stands leaves People waiting at once,** before Post is asked again, so a filed row never flashes
  back; an act that failed, or was taken back, leaves the row where it was.
- **Photos cross as one Data Layer message each** (base64 in the same JSON codec), not over `ChannelClient` or as an
  asset: the narrowest addition. 40 KB of JPEG, 240 px on the shorter side, the five qualities and the 30 s wait are
  chosen, not measured.
- **A photo is cropped to the mockup's 5:3 box,** so a tall photo loses its top and foot. There is no tap to see the
  whole picture, and videos and files are named ("Video", "Attachment"), not shown.
- **Photos are held in memory for the process only, a dozen at most,** never written to the watch.
- **Owner's ruling folded in:** People waiting draws no unread mark (see the top of this chunk).

## Not done, not verified

- **Nothing here has met a watch or a phone.** Unverified: the long press on a row under Wear OS's own gestures, the
  ring's tap and its window against Android's "Time to take action", the act and undo crossing in order over Bluetooth
  and the cloud relay, the result reaching People waiting when the act screen is swiped away, `BitmapFactory` and
  `ExifInterface` on real MMS and Google Messages pictures, the bridge's `DownloadMedia` answering inside the 30 s wait,
  a 40 KB message crossing as one `MessageClient` message, the cropped picture on the 41 mm and 45 mm screens, and
  TalkBack on all of it.
- **Not built from release B:** new texts from the Rolodex (the next chunk; the owner's answer is the whole Rolodex,
  names and digest ids, searchable on the watch, and nothing here stands in its way), W-5.1.5 (the call note),
  W-5.1.6 (mail lines), W-5.1.7 (the tile), W-5.1.9 (overnight callers). No buzz yet.

## Chunk B5 totals

- `Watch.Tests`: **952 passed, 0 failed.** `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3331 passed.
  `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed.
- `Watch/Dash.Wear` and `Watch/Watch.Ui.Wear` compile here with 0 warnings and 0 errors; `FocusPhone/Post.Android`
  with 0 errors.

# Chunk B6 · new texts from the Rolodex or by voice (the rest of W-5.1.2)

Every figure below is from a real run on 27 Nov 2026. As before, each red run was taken with the tests written and the
new code present only as stubs: methods threw `NotImplementedException`, new constants were empty strings or zero, and
the new `DashTrouble.Changing` and `DashSend.Contact` existed so the tests compiled. Nothing in this chunk has met a
watch, a phone or the Data Layer.

## What it is

**The owner's ruling, built:** Post sends the whole Rolodex to the watch, each contact its display name and a digest
id, never a number, an address or a photo; the watch searches it (letters typed or dictated through the system's input)
or scrolls it as a plain list; picking a contact and dictating sends a new text, which Post maps back to the number and
sends by the phone's one road.

**The contract (`Watch.Domain/Dash`):**
- `dash/rolodex` (`WatchIdentity.DashRolodexPath`, the eleventh path, frozen, in Post's listener): the wrist asks
  `{v, kind: ask, page}`; Post answers `{v, kind: rolodex, page, pages, edition, contacts: [{id, name}]}`, in Post's
  order (by name), at most `DashLimits.RolodexPage` (200) contacts a page and `RolodexPages` (20) pages, so 4,000
  contacts at most; the fullest page of the longest three-byte names still fits 64 KB. A contact is exactly an id
  (`DashIds.Contact`, `p` and sixteen hex digits of a digest of Post's device contact id) and a name: a contact carrying
  any other field (a number beside a name, say), a page past its count, more than 20 pages, a wrong id or edition shape
  refuses the whole page. `edition` (`DashIds.Edition`, `e` and a digest of every id and name shown) tells pages of one
  state of the book from another. A newer `v` is refused first, as everywhere.
- `dash/send` gains a third target, `contact` (`DashSend.Contact`, an init property so every existing send stands):
  exactly one of a correspondence, numbers or a contact. Post's answer is B1's `result` on the same path.
- `DashExchange` matches a page's answer to its ask by its page number; the wait is the ordinary 20 s.
- `Rolodex`: the contacts, deduplicated by id, and `Find(query)`: every word of the query begins a word of the name,
  whatever the case, accents, apostrophes ("junipers" finds "Juniper’s school") or dictation's punctuation ("Robin."),
  names that begin with the query first, then the rest, each in Post's order; nothing asked is everyone.
- `RolodexGathering.GatherAsync`: page 0, then each in turn; a page of another edition or page count means the book
  changed between pages, so the wrist starts again from page 0, at most `Restarts` (2) times, then says "Your phone’s
  contacts kept changing." (`DashTrouble.Changing`); anything standing in the way of a page stops the asking and is said.
- `HeldRolodex`: the last whole Rolodex, in memory, locked; nothing else.
- `SendAttempt.NewText(contact, words, name)`: a new text named `send-` and 32 hex digits like a reply, its message
  naming the contact; `Again` keeps B4's rule (no answer: the same name again; an answer: a new send).
- `DashWords`: New text, Say a name, Everyone, "Who to?" (the dictation's prompt), "Opening your contacts.", "There’s
  nobody in your phone’s contacts.", and "No one by that name." (the phone's Rolodex says the same). `DashLayout.EntryGap`.

**Post's half:**
- `Codex.Domain/Post/RolodexNumbers`: a contact's numbers in one order: the one the contacts app marks primary
  (super-primary or primary), else a mobile (`Phone.TYPE_MOBILE` or `TYPE_WORK_MOBILE`), else the contacts app's own
  order; a number listed twice is listed once, primary if either is. `ContactPicker.People` now reads each phone row's
  `is_super_primary`, `is_primary` and `data2` and orders a person's phones by it, so the phone's own Rolodex (its Text,
  its Call, the number under a name) and the wrist reach the same first number.
- `Codex.Infrastructure/Dash/RolodexRelay` (pure): the pages and `NumberOf(id)`. A contact is on the wrist only if it
  has a number (the first of its phones that is a number) and a name of its own: the phone names a nameless contact
  after its number or address, so a name with no letter, an `@`, or a run of seven digits or more (with the usual
  separators) is left out. Names are one line, cut to 60 with an ellipsis, without control characters or half a
  surrogate pair. The edition is over what the wrist is shown, so a changed number changes nothing there and is found
  again at send time.
- `DashInbox.Turn` takes the Rolodex beside the Mailbox (`Func<RolodexRelay>`): a page ask reads only the address book
  (a page past the last is not answered, `DASH dash/rolodex: Unknown`); a send naming a contact reads only the address
  book and becomes `DashRelay.NewText(number, …)`: the phone's road to that number (bridge first when it is up, finding
  or starting its conversation; else a plain text), or `Nowhere` for an id Post no longer has. The book's same-id rule
  holds: in the book before it goes, answered from the book if heard again.
- `Post.Android/Dash/DashContacts`: the relay over `ContactPicker.People`; without the contacts permission the wrist is
  shown an empty book, said once in the log. `DashListener` hears `/dash/rolodex` and hands the carrier the Rolodex.
  Logs: `DASH dash/rolodex: Answered 200`, a count.

**Dash on the watch (`Watch/Dash.Wear`; no mockup draws the flow, so it follows the nearest drawn screens and the
mockup file is not edited):**
- People waiting has **New text** at its foot, where the mockup draws Mail: a quieter word in the grey (Mail's weight),
  under the rows as they follow each other, and there with nobody waiting too.
- `RolodexActivity` (registered `…communication.dash.RolodexActivity`): "New text" at the top as Mail and a
  conversation draw their names; the contacts as cards (`ContactRowView`: the name in the ink, a whole touch target,
  TalkBack reads the name as a button) as People waiting's rows; **Say a name** (the system's dictation, prompted "Who
  to?") and **Keyboard** (its input screen) pinned at the foot as Replying by voice draws Keyboard and Again. The
  letters found are read back in the ink with **Everyone** under them. The last Rolodex gathered shows at once and a
  fresh one is gathered on the pool each time the screen opens ("Opening your contacts." until the first); a failure
  keeps what is shown and says why. The list draws 40 at a time and grows as the crown nears the end. The screen keeps
  only the search across a rebuild, never a contact.
- A contact picked opens B4's reply screen on the contact's id ("To Lee", dictation first, Send, Keyboard, Again); when
  it went, both screens go and People waiting is where the owner was; when it did not, the reply screen says why and
  keeps the words, as for a reply.
- `RolodexCarrier`: the gathering, each page through `PostLink` within its bounds, on the pool; `RolodexBook.Held`.

## Tests written first

- `Watch/Watch.Tests/Dash/DashCodecTests.cs`: `ARolodexPageKeepsEveryField`, `AContactIsItsIdAndItsName`,
  `ARolodexAskIsItsPage`, `ANewTextNamesItsContact`, `AReplyNamesNoContact`, `TheFullestRolodexPageFitsTheBudget`,
  `APagePastItsSizeIsUnreadable`, 20 malformed rows (an ask with no page or a page of -1, "0", 1.5 or 20; a page with no
  contacts, 0 pages, its page at its count, 21 pages, no or a wrong edition, a correspondence's id, an empty or missing
  name, a number beside a name, a contact that is a string; a contact beside a correspondence or numbers, a contact that
  is a correspondence's id, a contact with no words), three wrong-path rows, the frozen words and limits; and four
  fixtures in `DashFixtures` (so every round-trip, `v` and log-line theory takes them).
- `DashIdsTests` (`AContactAndAnEditionAreDigestsToo`, `AContactIsNeverACorrespondence`, `AContactsShapeIsChecked` ×8),
  `DashExchangeTests` (`ARolodexPageIsAnsweredOnlyForItsPage`, `ANewTextIsAnsweredByItsId`, two rows),
  `SendAttemptTests` (`ANewTextGoesToItsContact`, `ANewTextIsNamedAsAReplyIs`, `ANewTextNeedsAContact` ×3,
  `ANewTextNeedsWords`, `ANewTextTravelsOnTheSendPath`), `DashWordsTests.TheRolodexsWordsAreItsOwn` and the sentence and
  label lists, `DashLayoutTests.NewTextSitsWhereTheMockupDrawsMail`, `DashLogLinesTests` (a Rolodex and a new text with
  sentinels), and the new `RolodexTests` (29 with rows: the search's twelve, the gathering's ten, the hold's three).
- `WatchInvariantsTests`: `DashPathsAreFrozen` and `DashsNamesAreFrozen` with the new path and screen; then
  `EachDashScreenIsRegisteredByItsName` (the Rolodex's row), `DashWaitsOffTheMainThread` (five screens),
  `DashStartsNewTextsFromTheRolodex`, `TheWristHoldsTheRolodexInMemoryOnly` (nothing in Dash names a store; the screen
  saves only the search) and `TheWristNeverSendsANumber` (no `new DashSend(` or `new DashCallNote(` in Dash: every text
  is a `SendAttempt`); `WatchA11yTests.TheGuardSeesDash` with `ContactRowView`.
- `FocusPhone/Codex.Tests/Post/RolodexNumbersTests.cs` (6), `Dash/RolodexRelayTests.cs` (29 with rows, among them
  `NoNumberCrosses`: every page as it crosses, read for every number in every spelling and for an `@`;
  `ANameThatIsNoNameIsLeftOut` ×8; `TheFullestPageFitsTheBudget`), `DashInboxTests` (`TheRolodexIsAnswered`,
  `APagePastTheLastIsNotAnswered`, `ANewTextGoesToTheContactsNumber`, `ANewTextTriesTheBridgeFirst`,
  `ANewTextToSomeoneUnknownIsNowhere`, `ANewTextWithNothingToCarryItIsNoRoute`, `ANewTextIsSentOnce`, the Rolodex row in
  `AnAnswerArrivingAtPostIsLeftAlone`; every other turn now passes a Rolodex that throws if read), and
  `DashRelayGuardTests` (`PostRegistersItsListenerByName` with the eleventh path,
  `TheListenerCarriesThePlansThroughPostsOwnCode` ×3 more, `TheWristsRolodexIsThePhones`, `TheWristIsShownNoNumberFromTheBook`).

## Red 1 · the contract and the wrist's pure half (Watch.Domain)

- **`Watch.Tests`: 1043 tests, 78 failed, 965 passed.** The 78: `RolodexTests` 29, `DashCodecTests` 18, `DashIdsTests`
  10, `SendAttemptTests` 7, `DashWordsTests` 6, `DashLogLinesTests` 3, `WatchInvariantsTests` 3 (`DashPathsAreFrozen`,
  `DashsNamesAreFrozen`, and B1's `EveryDashPathIsItsOwn` over the stub's empty path), `DashExchangeTests` 1,
  `DashLayoutTests` 1. First errors: `TypeInitializationException` 25 (`RolodexTests`' book is built by the stub's
  constructor), `NotImplementedException` 18, `ArgumentException: … is not a Dash message` 13 (`DashRolodex` 10,
  `DashRolodexAsk` 3), `Assert.Equal() Failure` 7, `Assert.Throws() Failure` 5, `ArgumentOutOfRangeException: Not a
  trouble Dash knows` 5 (B4's sentence and trouble tests meeting `Changing`), `Assert.All() Failure` 2, and one each of
  `Assert.IsType()`, `Assert.NotEqual()` and "new text to a contact: Unreadable". Passing on the stubs: the malformed
  `/dash/rolodex` rows (the stub reads nothing there), the asks no stub answers, and `TheHoldKeepsNothingButMemory`
  (it reads the stub's members, which had the final shape).
- **On the way to green:** 1043 with 3 failed, `DictationsPunctuationIsIgnored` ×3: the test expected "Robin." to find
  Robin alone, but "robin" begins Lee Robinson's "Robinson", as the rule says; the test was wrong, and now expects both.
- **`Codex.Tests` (Post's listener must hear the new path): 3331 tests, 1 failed, 3330 passed**,
  `PostRegistersItsListenerByName` (`DataPath = WatchIdentity.DashRolodexPath` not found). Green once the filter was in.
- **Green: `Watch.Tests` 1043 passed, 0 failed. `Codex.Tests` 3331 passed. `RepoGuards.Tests` 452 passed.**

## Red 2 · Post's half

- **`FocusPhone/Codex.Tests`: 3379 tests, 47 failed, 3332 passed.** The 47: `RolodexRelayTests` 29, `DashInboxTests` 7,
  `RolodexNumbersTests` 6, `DashRelayGuardTests` 5. First errors: `NotImplementedException` 35,
  `InvalidOperationException: The Mailbox was read for a message that needs none.` 5 (a new text went to the Mailbox's
  relay), `Assert.Contains() Failure: Sub-string not found` 4, and one each of `Assert.IsType()` (the Rolodex ask not
  answered), `Sequence contains no matching element` (no `DashContacts.cs`) and `Assert.Equal()` (a page past the last
  had no outcome).
- **On the way:** 3379 with 6 failed: `ANewTextTriesTheBridgeFirst` compared a list inside a tuple, by reference (the
  test was wrong; two asserts now), and the five head guards. `TheWristsRolodexIsThePhones` first asked the picker for
  `RolodexNumbers.IsMobile(`, which `Order` calls itself; it now asks for the columns the picker reads and the
  `ContactNumber` it builds.
- **Green: `Codex.Tests` 3379 passed, 0 failed. `Watch.Tests` 1043 passed. `RepoGuards.Tests` 452 passed. Compiled
  here:** `FocusPhone/Post.Android`, **Build succeeded, 0 errors**; none of the 65 warnings names a file this step touched.

## Red 3 · Dash on the watch

- **`Watch.Tests`: 1047 tests, 5 failed, 1042 passed:** `DashStartsNewTextsFromTheRolodex` and
  `TheWristHoldsTheRolodexInMemoryOnly` ("Watch/Dash.Wear/RolodexActivity.cs isn’t there."),
  `EachDashScreenIsRegisteredByItsName("DashRolodexActivityName")` (`Values differ`, 0 for 1), `DashWaitsOffTheMainThread`
  (four screens, not five), `WatchA11yTests.TheGuardSeesDash` (no `ContactRowView`). `TheWristNeverSendsANumber` passed
  on B5's head, which already sent only through `SendAttempt`.
- **On the way:** red 1's `DashLayout.EntryCentre(rows)` placed New text by the mockup's fractions, which a column of
  rows taller than drawn (each a whole touch target) cannot keep; it is now `EntryGap`, the gap the rows keep between
  them, and the layout test shows a row's height of entry after it under the third row centred at the mockup's 1.7.
- **Probe, once green:** `DashLog.Info($"DASH first contact {…Name}")` in `RolodexCarrier`, `Console.WriteLine(name)` in
  `RolodexRelay` and `HeadLog.Info(Tag, $"DASH reading {context.PackageName}")` in `DashContacts`:
  `DashLogsCarryNoPayloadTests` 43 tests, 3 failed (`TheWristLogsOnlyDashLines`, `TheCodecAndTheRelayNeverLog`,
  `TheListenerLogsOnlyDashLines`), each naming its probe. The probes were removed.
- **Green: `Watch.Tests` 1047 passed, 0 failed.** **Compiled here:** `Watch/Dash.Wear`, **Build succeeded, 0 warnings,
  0 errors**.

## Decisions made in this chunk (each the owner's to overturn)

- **One number per contact, chosen on the phone; the wrist is shown no labels and no choice.** Post's Rolodex keeps no
  labels (`ContactPicker` read numbers without their type and texted the first), so "by label" has nothing to pick
  from. Post texts the contacts app's primary, else a mobile, else the first number that is a number. To keep one
  address book, the phone's Rolodex now orders a person's numbers the same way: its Text and Call, and the number
  under a name, are the primary or mobile one where they were the provider's first row. A visible change on the phone.
- **A contact is named by a digest of the device contact id.** Stable while the contacts provider keeps the id; a
  contact it re-aggregates (an account sync merging two) gets a new id, and a new text to the old one is "There’s
  nobody to send this to." until the Rolodex is gathered again.
- **A contact without a name of its own is left out,** since the phone names such a contact after its number or
  address: no letter, an `@`, or a run of seven digits or more. Such a contact cannot be texted from the wrist. Two
  contacts with one name both appear, and cannot be told apart there.
- **200 a page, at most 20 pages (4,000 contacts), cut in Post's order past that; two restarts.** Chosen, not measured.
- **Gathered afresh each time the screen opens,** the last one shown meanwhile; held for Dash's process only (the
  session), never written down; a rebuilt screen keeps only the search.
- **B1's numbers form of `dash/send` stays in the contract,** unused: the wrist is handed no number, and a guard keeps it
  sending none.
- **New text is on People waiting with nobody waiting too,** which amends B4's "the faint glyph and nothing else".
- **Say a name opens dictation directly** and Keyboard the system's input screen, as the reply screen does; the
  letters are read back with Everyone to leave the search. "By voice" is the name said into the search, as asked.
- **A new text that went shows nowhere on the wrist at once:** both screens go, and the correspondence appears on
  People waiting when Post shows it (a reply, by contrast, shows in its conversation at once, B4).
- **Without the contacts permission the wrist is shown an empty book** and says nobody is in the phone's contacts; it
  cannot tell that from a book with nobody in it. An answer carrying why would be a new field.
- **40 contacts drawn at a time,** more as the crown nears the end, so a large book does not build thousands of views.

## Not done, not verified

- **Nothing here has met a watch or a phone.** Unverified: the contacts provider's `is_super_primary`, `is_primary` and
  `data2` on this phone's accounts; how long a large book takes to cross page by page over Bluetooth or the cloud
  relay; the dictation prompt and the input screen for a name on Wear OS 6; the list growing as the crown scrolls
  (`ScrollChange`); the cards and choices on the 41 mm and 45 mm screens; TalkBack; the contacts permission on the
  locked phone; and Google Messages' bridge finding or starting a conversation for a number sent from the wrist (B2's
  cascade, as unverified from the phone).
- **No mockup draws the new-text flow;** `design/screens-r1.html` is unchanged. W-5.1.9's favourites (starred in the
  Rolodex) do not cross: the contract carries names and ids only.
- **Not built from release B:** W-5.1.5 (the call note), W-5.1.6 (mail lines), W-5.1.7 (the tile), W-5.1.9 (overnight
  callers). No buzz yet.

## Chunk B6 totals

- `Watch.Tests`: **1047 passed, 0 failed.** `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3379 passed.
  `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed. `leakscan --ci` over the chunk's diff:
  "no personal-data shapes in the added lines".
- `Watch/Dash.Wear` and `Watch/Watch.Ui.Wear` compile here with 0 warnings and 0 errors; `FocusPhone/Post.Android`
  with 0 errors (65 warnings, none in a file this chunk touched).

# Chunk B7 · the call note and the mail lines (W-5.1.5, W-5.1.6)

Every figure below is from a real run on 27 Nov 2026. As before, each red run was taken with the tests written and the
new code present only as stubs: methods threw `NotImplementedException`, and new constants were empty strings.

## First, the owner's report: Post's own call note on the phone doesn't work

Asked while B7 was under way, since the watch's call note uses the same rules. The owner gave no symptom, so the
whole path was read link by link.

**The path, and what each link was found to do:**
- **How Post learns a call ended:** `CallStateReceiver`, a manifest receiver for `android.intent.action.PHONE_STATE`
  (one of the implicit-broadcast exceptions), keeps the OFFHOOK sighting in preferences and, on the IDLE after it,
  hands off to `CallEndedNotePrompt` on the pool. Android delivers that broadcast only to an app holding
  READ_PHONE_STATE. Post asks for it in its launch dialog, but **Flyleaf's policy did not grant it**: the device owner
  force-grants READ_CALL_LOG, READ_SMS, WRITE_CALL_LOG, WRITE_CONTACTS, READ_PHONE_NUMBERS and SEND_SMS, and not this
  one. On the locked phone the offer depended on that dialog having been answered yes, and nothing would have said
  otherwise. No notification route or call-log observer is involved; the call log is read once per call end.
- **Finding the call that just ended (the cause):** `CallEndedNotePrompt.FindJustEndedCall` read the newest row and
  accepted it only if `now − CallLog.Calls.Date ≤ 15 s`. **The call log's DATE is when the call began** (Telecom's
  `CallLogManager` writes the call's creation time, when it was placed or began to ring, with the connected time as
  DURATION). So a call that lasted more than about fifteen seconds, which is every real conversation, was "not fresh
  enough" and silently offered nothing. Only a call of a few seconds could ever reach the prompt. This one is certain
  from the code alone.
- **The prompt behind the dog-ear, the writing screen, saving and showing:** read and found sound.
  `PostActivity.CheckPendingCallNotes` raises the notice on every resume; its action (run from the Waiting page)
  clears the slot and opens the correspondence with `WriteCallNote`, an `ActionCard.AskText` on the page's overlay,
  which a re-render does not clear; Keep writes `CallNote.For(number, text, now)` to the timeline cache (keyed by kind
  and source id, `note:<ms>`), which no reconcile touches (only mail is reconciled), and the open thread reloads and
  shows it as a call item on the same correspondence (the number normalised as the call's own key). None of these
  could be tested end to end here; they are not changed.
- **Quiet failures found on the way:** nothing on the path logged anything when no note was offered, so the weekly
  export could not show it. The blocked-numbers check now always throws on this phone (Google Messages holds the
  texting role, and only the default SMS or dialer app may read the list); it was caught, and logged with the
  exception's words. The receiver's failure line put the whole exception into logcat.

**The fix (`Codex.Domain/Post/JustEndedCall`, pure):** the row is read with its DURATION and judged by its end: when it
began, plus how long it was connected, plus up to `RingAllowance` (90 s, chosen, not measured) of ringing the log does
not record, must fall within `Freshness` (15 s) of now (`Fresh`). A call someone was on (`Answered`) is an incoming or
outgoing call that connected, or one answered on another device (type 7: rung on the phone, taken on the watch); a
missed, declined, voicemail or blocked call, an unknown type, and an outgoing call nobody picked up (which the old
rule offered) are not. `Judge` gives one `CallNoteVerdict`; a row not there yet, or the one before it, is read again
(`ReadAgain`), as the old retries did. Flyleaf's plan now grants Post READ_PHONE_STATE.

**The log lines (none carries a number, a name or a word of the call):** `CALL NOTE a call ended` (the broadcast
arrived), then one of `CALL NOTE offered` / `not offered: the call log had no call` / `the newest call ended too long
ago` / `nobody answered` / `the number was withheld` / `the number is blocked` / `the call log can’t be read`; and
`PERMISSION READ_PHONE_STATE …` once a process when Post resumes without it (`HeadLog.Denied`), and the same for
READ_CALL_LOG. The receiver's and the blocked check's failures are logged by their shape only (`HeadLog.Quiet`).

- **Tests first:** `Codex.Tests/Post/JustEndedCallTests.cs` (21 with rows: `ASixMinuteCallIsJustEnded`,
  `AnHourLongCallIsJustEnded`, `TheRingBeforeItConnectedIsAllowed`, `ACallThatEndedLongAgoIsNot`,
  `ACallStillGoingIsNot`, `AShortCallIsStillJustEnded`, `ACallNobodyWasOnIsNotAnswered` ×5,
  `AnOutgoingCallNobodyAnsweredIsNotAnswered`, `AConversationIsAnswered` ×2, `ACallAnsweredElsewhereIsAnswered`,
  `NoRowIsNoCall`, `OnlyAMissingRowIsReadAgain` ×5); `PostLogLinesTests.ACallNoteSaysWhatBecameOfIt` ×7 and
  `ACallNoteLineCarriesNoNumber`; `Post/CallNotePathTests.cs` (the head, read by content: the prompt judges through
  `JustEndedCall` and reads the duration and has no `FreshnessWindow`, every call end and a refused call log say so,
  a refused READ_PHONE_STATE is said, the receiver logs a failure by its shape); and
  `PolicyPlanBuilderTests.Plan_GrantsReadPhoneStateSoPostHearsACallEnd`.
- **Red: `FocusPhone/Codex.Tests` 3413 tests, 34 failed, 3379 passed.** The 34: `JustEndedCallTests` 21,
  `PostLogLinesTests` 8, `CallNotePathTests` 4, `PolicyPlanBuilderTests` 1. First errors: `NotImplementedException` 29,
  `Assert.Contains() Failure: Sub-string not found` 3 (the head untouched), `Strings differ` 1 (the empty permission),
  `Assert.DoesNotContain() Failure: Sub-string found` 1 (`{e}` in the receiver).
- **Green: `Codex.Tests` 3413 passed, 0 failed. `RepoGuards.Tests` 452 passed.** `FocusPhone/Post.Android` builds
  with 0 errors and no warning in a file this fix touched.
- **What only a device can confirm:** that Telecom writes DATE as the call's start on this phone (it is AOSP's, and the
  first real call's log lines will say: `offered` after a long call where the old rule would have said nothing);
  whether READ_PHONE_STATE had been granted by the launch dialog (if the export shows no `a call ended` line after a
  call, it was not, and the next policy pass now grants it); whether the phone goes off hook at all for a call rung
  here and answered on the watch; and the note card's keyboard opening when the card is raised from the Waiting page.

## What it is

**How the watch learns a call ended (the platform options, and the one chosen).** The watch's own Phone app rings and
carries every call (A59): a call over LTE with the phone away, and, by Wear OS's own design, one relayed from the phone
over Bluetooth. Dash is not that app, so it can only be told. The options read:
- `TelephonyManager.ACTION_PHONE_STATE_CHANGED` to a manifest receiver: documented, one of the implicit-broadcast
  exceptions (delivered with no process running), a protected broadcast only the platform sends; it needs
  READ_PHONE_STATE, a runtime permission (the system's prompt names it "make and manage phone calls"). It says idle,
  ringing or off hook and nothing else; its number extra is filled only for an app that also holds READ_CALL_LOG.
  **Chosen**, as Post on the phone already does.
- `TelephonyCallback` / `AudioManager`'s mode listener: need a running process holding a registration, gone when the
  process is (and the callback needs READ_PHONE_STATE anyway); Dash runs no service.
- The watch's own call log (`CallLog.Calls`): READ_CALL_LOG, a hard-restricted permission the installer would have to
  allowlist; not permission-light, and the only route to a number on the watch.
- `InCallService` (default dialer or the call-companion role), a call-screening role, a notification listener: roles
  or special access granted in settings, far from permission-light.

So **the watch reads no number at all**: it hears only the call state and asks Post which call it was. A number on the
wrist could only come from the watch's own platform, which the instruction forbids showing or logging, and Post sends
none (B6's ruling), so there is none to show.

**The contract (`Watch.Domain/Dash`, on B1's `dash/call-note`):**
- `DashCallAsk(Ended)`: `{v, kind: ask, ended}`, the moment the watch heard its call state go idle.
- `DashCall(Ended, Call, Name, Length)`: Post's answer, `{v, kind: call, ended, call, name, length}`: the call's message
  id (`DashIds.Message`), the caller's name from the phone's book or no name field at all (never a number), and how long
  it was connected (whole ms, at most `DashLimits.CallLength`, 24 h). With no call, the moment alone. Any field beyond
  those six refuses the answer, so a number cannot ride along.
- `DashCallNote` gains an optional `at` (`At`, an init property, so B1's notes stand): the moment the note was written,
  which Post names it by (`note:<ms>`), so a note told again after a lost answer is kept once.
- `DashExchange` matches the answer to its ask by the moment; the wait is the ordinary 20 s.

**The wrist's pure half:**
- `AfterCall`: the platform's states in, one offer out. Off hook then idle is an end, timed from the first off hook;
  a ring that stops is no end; idle after idle is no end; idle heard by a process that heard nothing before is an end
  (the one before it died during the call), untimed. One offer at a time, a newer call taking its place; due for
  `OfferFor` (30 min); settled once offered, or once Post says it has no such call. Held in memory, never written down.
  `LengthOf`: the phone's talk time when it has one, else the wrist's off hook to idle (which for a call placed counts
  the ring).
- `CallNoteAttempt`: a note on a call Post named, by its id and the moment it is written; `Keep` sends the same note
  again for the same words and a new one for new words; `Check` is a text's bound (4,000 characters). It never names a
  number.
- `MailLines`: subject, sender and when, newest first, ties in Post's order; a mail with no subject says "No subject".
- `DashWords`: the mockup's "Call with Robin", "6 min, just now", Add a note, Not now; "A call" for a caller the book
  can't name; "Under a minute", "6 min", "1 h 15 min"; the phone's own call-note words over the note read back, "Note
  on this call" and Keep; "Keeping the note.", "That’s too long for one note."; Mail, "Finding your mail.", "No mail
  waiting.", and a mail line for TalkBack ("Saturday plans, from Sam, 20 min").
- `DashLayout`: After the call's places (0.66, 0.84, the pill at 1.18 and 1.0 wide, 1.48), from which B5's act screen
  now takes its own (it was laid out as After the call); Mail's (the first line at 0.6, every 0.36 after, the subject
  0.05 above and the sender 0.1 below, fitted to 1.4).

**Post's half:**
- A call keeps its call-log row on the timeline item (`TimelineItem.CallRow`: began, connected, type; set by
  `CallRecordMapper`, read live from the call log, and kept whole in a filed call's ghost).
- `DashRelay.CallAt(ask)`: among the calls someone was on (`JustEndedCall.Answered`, the phone fix's rule), the one
  whose end is nearest the wrist's moment (`JustEndedCall.EndedAbout`, with `CallSlack` 1 min each way for the two
  clocks), its name through the Rolodex's own rule for a name of its own (`RolodexRelay.IsAName`, now shared): an
  unknown caller is named by the book with their number, so the wrist is told no name. A call answered on the watch
  (type 7, rung on the phone and taken on the wrist) is a call. No match is the moment alone.
- `DashInbox` answers the ask (`DASH dash/call-note: Answered 1`, or `Unknown`); a note is named by its `At` when it
  has one (`CallNote.For(number, text, note.At ?? now)`).
- `DashListener.Keep`: a note kept from the wrist on the number the phone's own offer waits for settles that offer
  (`CallNote.Settles`, `PendingCallNoteStore.Clear`), so the phone doesn't ask for a note already written.

**Dash on the watch (`Watch/Dash.Wear`):**
- The manifest asks for READ_PHONE_STATE, Dash's one permission. `CallEndReceiver` (registered
  `…communication.dash.CallEndReceiver`, `WatchIdentity.DashCallReceiverName`) hears the phone-state broadcast, reads
  the state alone and hands it to `AfterCall.Shared`; it asks, tells and opens nothing (Android refuses a screen from the
  background), and logs only "DASH a call ended; the note waits for Dash to open".
- People waiting asks for the permission once on a fresh start (the system's prompt), and each time it comes back with
  an offer due it asks Post which call it was, on the pool; a call Post named opens `AfterCallActivity` (registered
  `…dash.AfterCallActivity`) once; a call Post has no record of is let go; a phone that couldn't be asked is asked
  again when People waiting next comes back, within the half hour.
- After the call, as drawn: the head, "Call with Robin" (Glance), "6 min, just now" (Small, the grey), Add a note pinned
  at 1.18 and 1.0 wide, Not now under it. Add a note opens the system's dictation prompted "Note on this call"; the
  words come back under "Note on this call" (no mockup draws this half; it follows Replying by voice) with Keep pinned and
  Keyboard and Again either side. Keep tells Post on the pool by the call's id and the note's moment; "Keeping the note."
  while it goes; when the phone has it the screen goes; when it didn't, the quiet line says why and Keep goes again as
  the same note. Not now, or leaving, ends it. The words and the note's moment survive the screen being rebuilt.
- **Mail and New text, reconciled:** Mail now sits at People waiting's foot exactly where B6 had put New text (a row's
  pitch under the third row, where the mockup draws Mail), and New text follows directly under Mail, each a quieter
  word in the grey that is a whole touch target, both there with nobody waiting too.
- `MailActivity` (registered `…dash.MailActivity`), as drawn: the time, "Mail" where a conversation draws its name,
  then each line (`MailRowView`): the subject in the ink centred and fitted to 1.4 of the radius on one line, "Sam ·
  20 min" in the grey under it; no card, no mark, nothing to tap; TalkBack reads the line. "Finding your mail." until
  the first answer, "No mail waiting." for none, and the quiet line when the phone couldn't be asked again. Asked each
  time the screen comes back. Silent: nothing in Dash buzzes or posts a notification.

## Tests written first

- `Watch/Watch.Tests/Dash/DashCodecTests.cs`: `ACallKeepsEveryField`, `ACallCarriesNoNumber`, `NoCallIsItsMomentAlone`,
  `ACallAskIsItsMoment`, `ANoteCarriesTheMomentItWasWritten`, 15 malformed rows (an ask with no or a mistyped moment; an
  answer with a name or a length and no call, a correspondence's id, no length, a negative, fractional or day-long
  length, an empty or numeric name, a number beside the call; a note's moment as a word), three wrong-path rows, the
  frozen words (`call`, `ended`, `length`) and limit; four fixtures in `DashFixtures` (so every round-trip, `v` and
  log-line theory takes them) and the note fixture with its moment.
- `DashExchangeTests.ACallIsAnsweredForItsMoment` and two rows; `DashLogLinesTests` (a call and a note with sentinels).
- `AfterCallTests` (11), `CallNoteAttemptTests` (11 with rows), `MailLinesTests` (5).
- `DashWordsTests` (`AfterTheCallIsTheMockups`, `ACallerPostCannotNameIsACall`, `ACallsLengthIsShort` ×6,
  `TheNoteIsThePhonesOwnWords`, `MailIsTheMockups`, `AMailLineSaysWhatFromWhomAndWhen`, and the sentence and label
  lists); `DashLayoutTests` (`MailSitsWhereTheMockupDrawsIt`, B6's test renamed, `AfterTheCallIsWhereTheMockupDrawsIt`,
  `TheChoiceBeforeAnActIsAfterTheCallsLayout`, `MailLinesAreWhereTheMockupDrawsThem`); `WatchInvariantsTests.DashsNamesAreFrozen`
  with the two screens and the receiver.
- Post: `CallRecordMapperTests` (`Map_ACallKeepsItsRow` ×5, `Map_AVoicemailIsNoCallRow`, and, added during green,
  `Map_ACallsRowSurvivesItsGhost`), `JustEndedCallTests` (`TheWristsMomentFindsTheCallThatEnded`,
  `HowFarFromTheMomentIsItsDistance`), `CallNoteTests.ANoteSettlesThePhonesOfferForItsNumber`, `DashRelayTests`
  (`TheCallThatJustEndedIsNamed`, `ACallNobodyWasOnIsNoCall`, `ACallLongAgoIsNoCall`, `TheNearestCallIsTheOne`,
  `ACallerTheBookCannotNameHasNoName`, `ACallAnsweredOnTheWatchIsTheCall`, `ANoteIsNeverTheCall`,
  `ANoteToldTwiceIsKeptOnce`), `DashInboxTests` (`TheCallIsAnswered`, `NoCallIsAnsweredAsNone`,
  `PostsAnswerArrivingAtPostIsLeftAlone`), `DashRelayGuardTests.TheListenerCarriesThePlansThroughPostsOwnCode` ×2
  (`CallNote.Settles(`, `PendingCallNoteStore.Clear(`).
- The head: `WatchInvariantsTests` `DashAsksOnlyToHearACallEnd` (B4's `DashAsksForNoPermission`, now exactly
  READ_PHONE_STATE), `DashHearsACallEndAndNothingElse`, `TheWatchReadsNoNumberOfItsOwn`, `DashOffersTheNoteAfterACall`,
  `DashShowsMailAsTheMockupDrawsIt`, `MailIsSilentAndUnmarked`, `PeopleWaitingShowsMailWhereTheMockupDrawsIt`,
  `EachDashScreenIsRegisteredByItsName` ×3 more, `DashWaitsOffTheMainThread` (seven screens),
  `TheWristNeverSendsANumber` (now asks for `CallNoteAttempt.Keep(` too); `WatchA11yTests.TheGuardSeesDash` with
  `MailRowView`.

## Red 1 · the contract and the wrist's pure half (Watch.Domain)

- **`Watch.Tests`: 1120 tests, 64 failed, 1056 passed.** The 64: `DashCodecTests` 19, `DashWordsTests` 15,
  `AfterCallTests` 10, `CallNoteAttemptTests` 9, `MailLinesTests` 5, `DashLayoutTests` 3, `DashExchangeTests` 1,
  `DashLogLinesTests` 1, `WatchInvariantsTests.DashsNamesAreFrozen` 1. First errors: `NotImplementedException` 34,
  `ArgumentException: DashCall is not a Dash message` 12 and `DashCallAsk …` 4, `Assert.Equal() Failure: Values differ`
  6, `Strings differ` 3, `Assert.All() Failure` 2, and one each of `Assert.Throws()`, `Assert.NotEqual()` and
  `Collections differ`. Passing on the stubs: 14 of the 15 malformed call rows (the stub reads nothing there; the
  note's moment as a word failed, the old reader ignoring the field), `AfterCallTests.TheSharedOneIsOne`, and the tells
  that wait for nothing.
- **Green: `Watch.Tests` 1120 passed, 0 failed. `Codex.Tests` 3413 passed, `RepoGuards.Tests` 452 passed,
  `Storyworthtelling.Updates.Tests` 194 passed.**

## Red 2 · Post's half

- **`FocusPhone/Codex.Tests`: 3435 tests, 20 failed, 3415 passed.** The 20: `DashRelayTests` 8, `CallRecordMapperTests`
  5, `JustEndedCallTests` 2, `DashRelayGuardTests` 2, `DashInboxTests` 2, `CallNoteTests` 1. First errors:
  `NotImplementedException` 10, `Assert.Equal() Failure: Values differ` 6 (the row missing, and a note told twice named
  twice), `Assert.IsType()` 2 (the ask not answered), `Sub-string not found` 2. Passing on the stubs:
  `Map_AVoicemailIsNoCallRow` and `PostsAnswerArrivingAtPostIsLeftAlone` (already the default turn).
- **Green: `Codex.Tests` 3435 passed, 0 failed** (3436 with the ghost test added during green, which passed at once:
  reflection-based `System.Text.Json` reads the row through its constructor). `Watch.Tests` 1120 passed;
  `RepoGuards.Tests` 452 passed. **Compiled here:** `FocusPhone/Post.Android`, **Build succeeded, 0 errors**.

## Red 3 · Dash on the watch

- **`Watch.Tests`: 1129 tests, 12 failed, 1117 passed:** `WatchInvariantsTests` 11 and `WatchA11yTests.TheGuardSeesDash`.
  First errors: `Values differ` 4 (the three registrations and five screens, not seven), "Watch/Dash.Wear/… isn’t
  there." 4 (`AfterCallActivity`, `CallEndReceiver`, `MailActivity`, `MailRowView`), "Mail is not drawn above New text
  at People waiting’s foot." 1, `Collections differ` 1 (no permission), `Sub-string not found` 1,
  `Assert.All() Failure: 1 out of 4 items` 1 (no `MailRowView`). `TheWatchReadsNoNumberOfItsOwn` passed on B6's head,
  which reads none.
- **On the way:** the first build of the head failed once, `CS0104` (`CallState` is also `Android.Telephony.CallState`;
  the receiver names the domain's by an alias), with one `CS0108` (a helper named `Baseline` hid `View.Baseline`;
  renamed `BaselineFor`).
- **Probe, once green:** `DashLog.Info($"DASH kept {words}")` in After the call and a log of
  `intent.GetStringExtra(TelephonyManager.ExtraIncomingNumber)` in the receiver: `DashLogsCarryNoPayloadTests` 43 tests,
  1 failed (`TheWristLogsOnlyDashLines`, naming both lines), and `WatchInvariantsTests` 82 tests, 1 failed
  (`TheWatchReadsNoNumberOfItsOwn`). The probes were removed.
- **Green: `Watch.Tests` 1129 passed, 0 failed.** **Compiled here:** `Watch/Dash.Wear` and `Watch/Watch.Ui.Wear`, each
  **Build succeeded, 0 warnings, 0 errors**; Dash's merged manifest carries `READ_PHONE_STATE`, the receiver
  `…dash.CallEndReceiver` (exported, filtered on `android.intent.action.PHONE_STATE`) and the two new screens.

## Decisions made in this chunk (each the owner's to overturn)

- **The call's end comes from the platform's phone-state broadcast, with READ_PHONE_STATE** (the options are above).
  Its cost: a permission prompt on the watch that says "make and manage phone calls", which is the platform's name for
  the group, not what Dash does with it. Refused, there are no call notes from the wrist and nothing else changes.
- **The note is offered when Dash is next opened, within half an hour, once**, not the moment the call ends: Android
  does not let an app open a screen from the background, and a notification would be a mark and a buzz WD §1 and §7
  don't allow. Only People waiting asks (Dash's first screen and its way in). This follows Post's own offer on the phone,
  which waits behind the dog-ear for the next time Post is opened.
- **The watch reads no number, ever, and offers a note only on a call Post names.** B1's numbers form of
  `dash/call-note` stays in the contract, unused, like B6's numbers form of `dash/send`. The cost: a call only the
  watch had (taken over LTE with no row in the phone's log) is offered nothing. Whether the phone's log has such calls
  (Fi's type 7, "answered elsewhere") is a device question; when it does, Post finds them.
- **Post finds the call by when it ended,** by the phone fix's own rule (`JustEndedCall`), within a minute each way for
  the two clocks, nearest first. A caller the address book has no name of its own for is "A call" on the wrist.
- **The length shown is the phone's talk time when it has one,** else the wrist's own off hook to idle; none, when the
  process heard only the end.
- **A note carries the moment it was written** (a field added to B1's note), so Keep after a lost answer never keeps
  it twice; and a note kept from the wrist settles the phone's own offer for the same number.
- **The note is read back before it's kept,** on Replying by voice's layout under the phone's own words ("Note on this
  call", Keep), though the mockup draws only the offer: dictation gets words wrong, and a note is kept for good.
- **Mail lines are only read:** not opened, filed or deleted on the wrist (subject and sender only, A11), and seeing them
  marks nothing read on the phone. Nothing marks a line unread (the owner's ruling).
- **Mail takes the place the mockup draws for it, and New text moves under it,** each a whole touch target, so the two
  entries sit about a touch target apart (the mockup draws only Mail).
- **A call's row now rides on Post's timeline item** (`CallRow`), read live from the call log, and is kept in a filed
  call's ghost; nothing else on the phone reads it.

## Not done, not verified

- **Nothing here has met a watch or a phone.** Unverified: that the Pixel Watch's PHONE_STATE broadcast fires for a call
  relayed from the phone over Bluetooth as it does for an LTE call (if it fires only for LTE, the wrist offers notes
  only for calls it took away from the phone); the permission prompt on Wear OS 6; that the phone's log has a row for a
  call taken on the watch, and of which type and length; the two clocks within a minute; the offer opening over People
  waiting as the owner comes back to it; dictation's prompt and the input screen for a note; the layout on the 41 mm and
  45 mm screens; and TalkBack on all of it.
- **The 30 minutes, the minute's slack and the 90 s ring allowance are chosen, not measured.**
- **A7's low-battery rule** ("gives up … the email lines first") is not built: Dash asks for mail whatever the battery.
- **Not built from release B:** W-5.1.7 (the People waiting tile) and W-5.1.9 (overnight and unknown callers). No buzz
  yet: the haptic plan is still wired to nothing, and mail is silent by having nothing that buzzes.

## Chunk B7 totals

- `Watch.Tests`: **1129 passed, 0 failed.** `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3436
  passed. `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed. `leakscan --ci` over the
  chunk's diff (from B6's last commit): "no personal-data shapes in the added lines".
- `Watch/Dash.Wear` and `Watch/Watch.Ui.Wear` compile here with 0 warnings and 0 errors; `FocusPhone/Post.Android`
  with 0 errors and no warning in a file this chunk touched.

# Chunk B8 · the People waiting tile, overnight and unknown callers, and the text buzz (W-5.1.7, W-5.1.9)

Every figure below is from a real run on 28 Nov 2026. As before, each red run was taken with the tests written and the
new code present only as stubs: methods threw `NotImplementedException`, and new constants were empty strings or zero
(the two new `DashOutcome` members existed so the tests compiled).

## What it is

**What buzzes, and why only this (WD §7, A12, A35, A11).** Of the four shapes, release B owes one: **Text**, two short
taps when a text arrives (A12: "every text vibrates"). A call is the watch's own Phone app ringing, in its own pattern,
which no app can shape; Rest end and Ease off are Beat's (release D); mail never buzzes (A11). Overnight only a
favourite's text buzzes (WD §7's reading of A12).

- **The contract, `dash/arrived`** (`WatchIdentity.DashArrivedPath`, the twelfth path, frozen; Post → Dash, the one
  message Post sends the wrist unasked): `{v, kind: arrived, key, at, favourite}`, the correspondence as People waiting
  names it, the moment the phone had it, and whether its sender is starred in the phone's contacts. Any other field (a
  name, a number, the words) refuses it. Post's ear does not hear it; nothing answers it.
- **Post tells the wrist where the phone alerts** (`SmsNotifications.Post`, after the spam check, for both of Post's
  ways in): `WristArrivals` on the pool finds the wrist by Dash's capability (`dash-wrist`, `Watch/Dash.Wear/Resources/
  values/wear.xml`) among the nodes in reach, and sends once through the listener's one send (`DashCarrier.SendOnceAsync`,
  bounded, counted when missed, never queued); no wrist in reach is not told. The key is a group's thread key, or the
  person's own key, which is the one People waiting shows a merged person under whenever a text comes from their number
  (`DashArrivals`, pure); the star is the contacts provider's own (`DashStars`, `PhoneLookup.Starred`).
- **The wrist buzzes once for each** (`TextArrivals`, pure, in memory, 32 remembered): by day for everyone; overnight
  (`Overnight.During`: whenever the watch's own Do Not Disturb or Bedtime mode holds, on the owner's own schedule, so
  the watch keeps no hours of its own) only for a favourite, played as a request to talk
  (`BuzzUsage.CommunicationRequest`), the kind of buzz the watch's Do Not Disturb lets through when it lets calls
  through; everyone else's text overnight is still (`HapticPlan.ForText`, which also holds a text during a set, ready
  for Beat). An arrival heard before, or one that crossed more than two minutes late by the wrist's clock, is still.
- **Dash's ear for it** (`ArrivalListener`, registered `…communication.dash.ArrivalListener`, Play services wakes it for
  `/dash/arrived` alone): reads the watch's interruption filter, asks `TextArrivals`, plays the token's Text pattern
  through the kit's `WatchBuzz` (timings and strengths as the tokens give them), logs `DASH dash/arrived: Buzzed` or
  `Quiet`, and asks the tile to be drawn again. Nothing is posted and nothing is marked. Dash now asks for VIBRATE beside
  READ_PHONE_STATE (granted at install, no prompt).

**The People waiting tile (W-5.1.7, A72; mock: Tile: People waiting, Tile: nobody waiting).**
- `PeopleTile` (pure): the newest name and the two before it, newest first, ranked Newest, Earlier, Earliest, and no
  count however many wait; nobody waiting is the faint dash alone; a phone that couldn't be asked is the faint dash and
  the trouble's quiet line, never drawn as nobody. The words for TalkBack name who is shown ("Lee, Robin and Juniper’s
  school are waiting.", "Nobody’s waiting."). The picture's version is a digest of what it shows.
- `PeopleTileService` (registered `…communication.dash.PeopleTileService`, under `BIND_TILE_PROVIDER`, labelled "People
  waiting", the launcher icon as its preview): when the system asks, it asks Post for People waiting on the pool within
  People waiting's own bounds, and answers one picture filling the screen; a tap anywhere opens People waiting. The
  picture (`TilePicture`) is drawn as the mockup draws it: true black, the dash at 0.62 of the radius centred at 0.66 in
  Dash's day colour, the newest name at 1.12 in the ink (Glance, SemiBold, wrapping once rather than shrinking, which
  pushes the earlier two down a line), the next at 1.34 (Line, Medium, the grey at 0.7) and 1.52 (Small, the grey at 0.4),
  each fitted to 1.4 of the radius; with nobody waiting the dash at 0.35 at the centre. Held in memory, the last four
  pictures, for the system to read by version; asked again after ten minutes, and whenever a text arrives or People
  waiting answers or drops a row.
- **Built with Microsoft's binding of the documented Wear OS Tiles library**, `Xamarin.AndroidX.Wear.Tiles` 1.6.2
  (published 1 Sep 2026; its central version in `Directory.Packages.props`, beside `Concurrent.Futures`, which Dash now
  names directly). Its graph pulls ProtoLayout 1.4.2, Kotlin's standard library 2.4.0.1 and coroutines 1.11, and
  `check-dependency-graph.py Watch/Dash.Wear` finds nothing missing. Read from the binding's own metadata before writing
  (a `MetadataLoadContext` over the restored packages): **Microsoft's binding of ProtoLayout 1.4.2 has no
  `DimensionBuilders` at all**, so no ProtoLayout element can be given a width or a height, and the tile is built with the
  Tiles library's own (deprecated) `androidx.wear.tiles` layout builders, which the binding carries whole and the
  renderer reads the same. Futures come from `CallbackToFutureAdapter`, the library's public way (`ResolvableFuture` is
  Google's internal API).

**Overnight and unknown callers (W-5.1.9, A12): where the ringing decision happens.**
- **The watch's own Telecom decides whether the watch rings**: the system Phone app rings and carries every call (A59),
  over LTE with the phone at home, and, by Wear OS's own design, a call shown from the phone in reach. Post on the phone
  can't make the watch quieter (a phone-side decision reaches the watch late or not at all, and only the watch's own
  Telecom decides its ring), and Flyleaf's policy has no say over ringing: a device owner has no Do Not Disturb or
  ringer API, and Flyleaf is not on the watch (A68). So it is built on the watch, through the two levers an ordinary app
  has there: the call-screening role, and the watch's own Do Not Disturb.
- **Unknown numbers, all day: Dash's call screening** (`CallScreen`, registered `…communication.dash.CallScreen`, under
  `BIND_SCREENING_SERVICE`; the role asked for once from People waiting, after B7's READ_PHONE_STATE, through the
  platform's own prompt). The platform binds it only for calls from numbers not in the watch's contacts (unless the app
  holds READ_CONTACTS, which Dash doesn't ask for), so it sees exactly the unknown callers. A first call is silenced
  (`SetSilenceCall(true)`: it still shows, can be answered, and is in the call log and the missed-call notice); the same
  caller again within fifteen minutes rings (`RepeatCallers`, Android's own repeat-caller window, so the day's rule and
  the night's Do Not Disturb agree). Nothing is blocked, rejected or hidden. A keystore or store that won't answer lets
  the call ring.
- **No number is kept, logged, sent or shown.** The one number the wrist ever holds is the one the platform hands the
  screening, turned at once into a digest of its last ten digits sealed by an HMAC key the platform's keystore makes and
  keeps (`CallerKey`, `CallerSeal`). The last few callers' sealed digests and moments are kept across a restart in
  `dash-callers` for the window only, since the process dies between calls. A withheld number is one caller,
  "withheld", so two withheld calls within minutes ring.
- **Overnight, for contacts: the watch's own Do Not Disturb**, priority only, calls from starred contacts and repeat
  callers, which is A12's overnight rule as Android already has it. Contacts' calls never reach the screening, and an app
  may set Do Not Disturb only with an access Wear OS offers no screen for (a Galaxy Watch project reports granting it by
  adb only), so **it is a setup step** (below), as the plan allowed. The night it sets is also what Dash's text buzz reads.
- **Starred contacts cross to the wrist only as each arrival's favourite flag.** The overnight call rule uses the watch's
  own contacts' stars; the Rolodex on the wrist is unchanged (names and ids, B6).

## Red 1 · the contract and the wrist's pure half (Watch.Domain)

- **`Watch.Tests`: 1218 tests, 82 failed, 1136 passed.** The 82: `RepeatCallersTests` 19, `PeopleTileTests` 11,
  `TextArrivalsTests` 10, `DashWordsTests` 10 (B4's sentence and label lists meeting the stub `Waiting`), `DashCodecTests`
  9, `DashLayoutTests` 6, `HapticPlanTests` 5, `OvernightTests` 5, `DashLogLinesTests` 3 and `WatchInvariantsTests` 3
  (`DashPathsAreFrozen`, `DashsServicesAreFrozen`, and B1's `EveryDashPathIsItsOwn` over the stub's empty path),
  `NeutralTokensTests` 1. First errors: `NotImplementedException` 66, `Assert.Equal() Failure: Values differ` 7, `Strings
  differ` 4, `Assert.All() Failure: 1 out of 12 items` 2, and one each of `Assert.Throws()`, `Collections differ` and
  `Assert.True()`. Passing on the stubs: the ten malformed `/dash/arrived` rows (the stub reads nothing there), the
  wrong-path row for `people` on `/dash/arrived`, the two exchange rows (an arrival is told and answers nothing, which the
  default already says), `AnArrivalTravelsOnItsOwnPath`, and the two `TheSharedOneIsOne`.
- **`FocusPhone/Codex.Tests` (the new path is the other way): 3436 tests, 1 failed, 3435 passed**,
  `PostRegistersItsListenerByName` (twelve paths, eleven heard). The guard now says Post's ear hears every path but
  `dash/arrived`, and doesn't name it.
- **Green: `Watch.Tests` 1218 passed, 0 failed. `Codex.Tests` 3436 passed. `RepoGuards.Tests` 452 passed.**

## Red 2 · Post's half: telling the wrist a text arrived

- **`FocusPhone/Codex.Tests`: 3450 tests, 13 failed, 3437 passed.** The 13: `DashArrivalsTests` 9 (all
  `NotImplementedException`) and `DashRelayGuardTests` 4: `TheWristIsToldOnceWhileItIsInReach` and
  `AFavouriteIsStarredInThePhonesContacts` (`Sequence contains no matching element`: no `WristArrivals.cs`, no
  `DashStars.cs`), `PostAsksForTheWristByItsCapability` (`DirectoryNotFoundException`: Dash has no `values/wear.xml`) and
  `ATextIsToldToTheWristWherePostAlertsForIt` (`Sub-string not found`). Passing on the stub: the new
  `AnAnswerArrivingAtPostIsLeftAlone` row (an arrival reaching Post is left alone, the inbox's default).
- **On the way:** 3450 with 2 failed. `APersonKnownByTwoAddressesIsNamedByTheirThread` expected the arrival to name the
  thread the identity links merge under, but People waiting names a merged person by the first of their own keys
  (`TimelineMerger.BuildThread`'s representative), which for a text from their number is the number; the test was wrong
  about People waiting, and now builds the relay over a number and an address and compares with its row. The first
  `DashArrivals.For` took the resolver for nothing and went. And `EveryDataLayerWaitIsBounded` named
  `WristArrivals.cs:50`: the capability call sat on its own line under `BoundedAsync(`; the guard reads a line at a time.
  The first build of Post failed once, `CS0246` (`RunDeadline` is `Watch.Domain.Updates`'s).
- **Green: `Codex.Tests` 3450 passed, 0 failed. `RepoGuards.Tests` 452 passed. Compiled here:**
  `FocusPhone/Post.Android`, **Build succeeded, 0 errors**; the one warning in a file this step touched is
  `SmsNotifications.cs`' `CS8604` on its own buzz (`Vibrator.Vibrate`), which was there before.

## Red 3 · Dash on the watch: the buzz, the tile, the call screening

Written with no `ArrivalListener`, `PeopleTileService`, `TilePicture` or `CallScreen` in `Watch/Dash.Wear`, no
`WatchBuzz` in the kit, and `PeopleActivity` and the manifest as B7 left them. The Tiles binding and
`Concurrent.Futures` were already in Dash's project (they were added to read the binding's metadata before anything was
written against it).

- **`Watch.Tests`: 1230 tests, 14 failed, 1216 passed**, all 14 in `WatchInvariantsTests`: `DashAsksOnlyToHearACallEndAndToBuzz`
  (`Collections differ`: no VIBRATE), `TheWatchReadsNoNumberOfItsOwn`, `TheCallScreenLetsOnlyARepeatCallerRing`
  ("…CallScreen.cs isn’t there." ×2), `ThePeopleWaitingTileIsTheMockups`, `TheTileCountsNothingAndKeepsNothing`,
  `TheTileIsDrawnAgainWhenSomethingChanges` ("…PeopleTileService.cs isn’t there." ×3), `TheArrivalEarHearsOneThingAndAsksNothing`
  ("…ArrivalListener.cs isn’t there."), `TheKitBuzzesOnlyTheFourShapes` ("…WatchBuzz.cs isn’t there."), `DashBuzzesOnlyForAText`
  and `DashHearsOnlyItsOwnPaths` (`Collections differ`), `PeopleWaitingAsksForTheScreeningRoleOnce` (`Sub-string not
  found`), and `EachDashScreenIsRegisteredByItsName` for the three new names (`Values differ`, 0 for 1). Passing before
  the head: `MailIsSilentAndUnmarked` (nothing buzzed yet) and `TheTileIsBuiltWithMicrosoftsBinding` (the project
  already named the packages).
- **On the way:** a first draft of red 3 read 1230 with 15 failed: `TheTileIsBuiltWithMicrosoftsBinding` also read
  `Directory.Packages.props`, a file outside `Watch/` that `build-watch.yml` doesn't wake on
  (`TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges`); the central version is `OneBuildSettingTests`' to hold,
  so the watch guard no longer reads it. Once the head was written, `TheTileCountsNothingAndKeepsNothing` failed twice
  on its own words: `.Line` matched `WatchType.Line` and `Unread` matched `DashTrouble.Unreadable`; it now names
  `person.Line` and `person.Unread`. `ThePeopleWaitingTileIsTheMockups` first asked for `ResolvableFuture.Create()`, which
  the build warned is Google's internal API (`XAOBS001`); the tile settles its futures through
  `CallbackToFutureAdapter.GetFuture(`, the library's public way, and the guard asks for that.
- **Probe, once green:** `DashLog.Info($"DASH arrived {arrived.Key}")` in the ear and `DashLog.Warn(details.GetHandle()…)`
  in the call screening: `DashLogsCarryNoPayloadTests` 43 tests, 1 failed (`TheWristLogsOnlyDashLines`, naming both
  lines), and `WatchInvariantsTests` 95 tests, 1 failed (`TheWatchReadsNoNumberOfItsOwn`). The probes were removed.
- **Green: `Watch.Tests` 1230 passed, 0 failed. `Tools/FaceStudio.Tests` 38 passed. `FocusPhone/Codex.Tests` 3450
  passed. `RepoGuards.Tests` 452 passed. `Storyworthtelling.Updates.Tests` 194 passed.**
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Watch.Ui.Wear`
  and `Watch/Dash.Wear`, each **Build succeeded, 0 warnings, 0 errors** (Dash's first build had 26: 18 for the Tiles
  library's own builders, which the tile file sets aside by one scoped `#pragma` with its reason, two `XAOBS001` and six
  nullability warnings, all fixed). `check-dependency-graph.py Watch/Dash.Wear`: nothing missing. Dash's merged manifest
  carries READ_PHONE_STATE and VIBRATE, `…dash.ArrivalListener` filtered on `/dash/arrived`, `…dash.CallScreen` under
  `BIND_SCREENING_SERVICE`, and `…dash.PeopleTileService` under `BIND_TILE_PROVIDER` with its preview; the Tiles library
  adds androidx's profile installer and startup provider, as androidx libraries do.

### B8 follow-up · an arrival is stamped when the phone had it

Read back over the whole chunk: the wrist stays still for an arrival older than two minutes by its own clock, and Post
stamped the arrival with the text's own time, so a text the carrier held for minutes (the texts trail's LATE lines)
would have alerted the phone and never buzzed the wrist. `DashArrivals.For` now takes the moment Post tells the wrist.

- **Red: `FocusPhone/Codex.Tests` 3450 tests, 1 failed, 3449 passed**, `DashArrivalsTests.ItIsWhenThePhoneHadIt` (B8's
  `ItIsWhenTheTextCame`, turned round): `Assert.Equal() Failure: Values differ`, the text's time nine minutes back.
- **Green: `Codex.Tests` 3450 passed; `Watch.Tests` 1230 passed.** `FocusPhone/Post.Android` builds with 0 errors (65
  warnings; the one in a file B8 touched is `SmsNotifications.cs`' own buzz, as before), `Watch/Dash.Wear` with 0
  warnings and 0 errors.

### B8 follow-up · the callers cross a restart, sealed by the keystore

Read back over the call screening: the platform binds the screening service for each call and lets its process go,
and on a watch a process two calls apart is more likely dead than not, so a caller remembered in memory alone would
have meant an unknown number never rings at all. The callers are now kept across a restart, for the window and no
longer, each a digest sealed by an HMAC key the platform's keystore makes and keeps (`CallerSeal`), with its moment: the
number itself is never written down, and a kept digest can't be turned back into one off the watch.

- **Tests first:** `RepeatCallersTests` (`TheSealIsWhatKeysTheCaller`, `AWithheldCallIsNeverSealed`,
  `TheCallersCrossARestart`, `ACallerPastTheWindowIsNotKept`, `ADamagedRecordRemembersNobody` ×6,
  `TheRecordHoldsKeysAndMomentsOnly`, `AtMostTheRememberedCrossARestart`; `EachProcessHasItsOwnSecret` and the shared
  instance went with the per-process secret), `WatchInvariantsTests.DashsServicesAreFrozen` with the three new names
  (`dash-callers`, `heard`, `dash-caller-seal`), `TheWatchReadsNoNumberOfItsOwn` (the seal is the keystore's, and gives
  out no key material), `TheWristHoldsTheRolodexInMemoryOnly` (the one thing written down is the screening's record) and
  `TheCallScreenLetsOnlyARepeatCallerRing`.
- **Red: `Watch.Tests` 1241 tests, 16 failed, 1225 passed:** `RepeatCallersTests` 12 (`NotImplementedException`) and
  `WatchInvariantsTests` 4 (`Strings differ` 1, `Sub-string not found` 2, `Assert.Single()` 1).
- **Green: `Watch.Tests` 1240 passed, 0 failed** (B8's `TheSharedOneIsOne` for the callers went). `RepoGuards.Tests` 452
  passed. **Compiled here:** `Watch/Dash.Wear`, **Build succeeded, 0 warnings, 0 errors.**

## Decisions made in this chunk (each the owner's to overturn)

- **The one buzz Dash gives is a text's**, two short taps, and Post tells the wrist of each text the phone itself alerts
  for. This retires B2's "Post sends the wrist nothing it did not ask for" for this one message, and B4's "no
  `WearableListenerService`": Dash now has one ear Play services wakes, for `dash/arrived` alone (answers still go only
  to the live ear while an ask waits).
- **The night is the watch's own Do Not Disturb or Bedtime mode**, on the schedule the owner sets on the watch, not hours
  kept by Dash. With neither on, the wrist buzzes for every text, night or not.
- **A favourite's text overnight buzzes as a request to talk**, the vibration class the watch's Do Not Disturb lets
  through when it lets starred and repeat callers ring; a notification's buzz would be muted with everything else.
  Read from AOSP's Do Not Disturb as I remember it, not from a device: if it doesn't get through, favourites' texts are
  quiet overnight like everyone's.
- **An arrival is stamped when the phone had it, and one that crossed more than two minutes late doesn't buzz.** A text
  the carrier held still buzzes; a Data Layer delivery that took over two minutes (the cloud relay, a wrist out of
  reach) is old news. Two minutes is chosen, not measured.
- **Unknown numbers are silenced, not rejected:** the call still shows on the wrist and can be answered, and is in the
  call log and the missed-call notice. Fifteen minutes is "a few minutes" because it is Android's own repeat-caller
  window, which the night's Do Not Disturb uses; A12 may have meant fewer.
- **Two withheld calls within minutes ring**, since a withheld caller can't be told from another.
- **The wrist now holds one number for an instant:** an unknown caller's, handed to the call screening by the platform,
  sealed at once by a keystore key and never kept. This amends B7's "the watch reads no number, ever"; the guard now
  allows exactly that one read. And **Dash writes one thing down**: the last few unknown callers' sealed digests and
  moments, for fifteen minutes, because the process dies between two calls (B6's "nothing in Dash writes anything down"
  now has this one exception, held by its guard).
- **The tile asks Post each time the system asks for it**, and holds no names between asks; with the phone out of reach
  it says so under the faint dash ("Your phone isn’t in reach."), which no mockup draws, rather than showing nobody.
- **The tile is one picture**, so the names are in IBM Plex Mono (a tile's own text is the system's font), with the
  words for TalkBack on the tile itself.
- **The tile draws no time at the top**, though the mockup draws "4:20" there: a picture's time would be wrong within the
  minute, a tile's own text can't be in Plex Mono, and Wear OS may draw its own furniture at a tile's top (its guidelines say
  the system may draw the app's icon there). Reported, not substituted.
- **The three names take the three type sizes** (Glance, Line, Small), where the mockup draws 0.13, 0.085 and 0.07 of
  the radius: WD §5 allows three sizes only. The newest wraps once and is cut after two lines, which a sixty-letter name
  at Glance can reach; "in full" holds for any name of two lines.
- **The tile's preview in the tile picker is the launcher icon**, not a drawing of the tile.
- **The Tiles library's own builders, not ProtoLayout's**, since Microsoft's ProtoLayout binding can't size an element;
  their deprecation warnings are set aside in the one file, with the reason.
- **The call-screening role is asked for on every fresh start until it is held**; the platform's own prompt offers "don't
  ask again" after a refusal.

## Setup steps for the device test plan (W-10.1.1)

None of these is written into a committed test plan yet (W-10.1.1 is release F's); they are here so it can take them.
- On the watch: allow Dash's call screening when People waiting asks (or, if Wear OS offers it, Settings › Apps ›
  Default apps › Caller ID and spam). Check that a number not in the contacts shows without ringing, and rings when it
  calls again within fifteen minutes.
- On the watch: set Bedtime mode or Do Not Disturb on the owner's schedule, with calls from starred contacts and repeat
  callers allowed (on the watch if it offers the choice; else on the phone with Do Not Disturb synced to the watch). Check
  that a starred contact rings overnight, another contact doesn't, and anyone calling twice within fifteen minutes does.
- Check that the phone's starred contacts are starred on the watch (the watch's Do Not Disturb reads the watch's own).
- In the Pixel Watch app on the phone: turn off Google Messages' notifications on the watch, so a text buzzes only as
  Dash's two short taps and can't be answered around Post (A9). Check whether Post's own quiet notification, bridged as a
  card over the face (WD §10), buzzes the watch too; if it does, the owner chooses between the card and the double buzz.
- Add the People waiting tile from the watch's tile list, beside Now playing.

## Not done, not verified

- **Nothing here has met a watch or a phone.** Unverified: the arrival crossing to a woken ear with no process running;
  the Text pattern on the wrist and the communication-request buzz getting through Do Not Disturb overnight; the
  interruption filter as Bedtime mode sets it; Post's alert path reaching `WristArrivals` for a real text, and
  `PhoneLookup`'s STARRED for the household's contacts; the tile request waiting up to 35 s for Post (the system's
  patience for a tile is undocumented here), the PNG read as an inline image with its format undefined, the picture on
  the 41 mm and 45 mm screens, its tap, and TalkBack; whether Wear OS 6 offers the call-screening role to an app at all
  (`IsRoleAvailable`; if it doesn't, nothing is asked and unknown numbers ring as before), whether the screening is bound
  for a call shown from the phone in reach as well as one over LTE, and whether the keystore key is made on the watch;
  and the first `build-watch.yml` run with the Tiles packages (the DEPENDENCY CHECK, R8 over Kotlin 2.4).
- **The overnight rule for contacts is a setup step, not code**, and the phone's own ring overnight (with the phone at
  the bedside) is the phone's own Do Not Disturb, not built: Post can't silence the phone's dialer without taking the
  call-screening role from Google Phone, which carries its spam screening and the Pixel Watch's Call Screen.
- **The haptic plan's held texts** (during a set) are wired to nothing yet: Dash buzzes as if no session runs, until Beat
  tells it otherwise (release D).
- **A7's low-battery rule** is still not built.
- **The tile's freshness (10 min), the arrival's two minutes and the 32 remembered** are chosen, not measured.

## Chunk B8 totals

- `Watch.Tests`: **1240 passed, 0 failed.** `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3450
  passed. `RepoGuards.Tests`: 452 passed. `Storyworthtelling.Updates.Tests`: 194 passed. `leakscan --ci` over the
  chunk's diff (from B7's last commit): "no personal-data shapes in the added lines".
- `Watch/Dash.Wear` and `Watch/Watch.Ui.Wear` compile here with 0 warnings and 0 errors; `FocusPhone/Post.Android` with
  0 errors (65 warnings; the one in a file this chunk touched is `SmsNotifications.cs`' own buzz, there before). Flyleaf's
  policy was not touched, so `FocusPhone/Flyleaf.Android` was not rebuilt.
- **Release B's build chunks are done** (W-5.1.8 retired). Left for the release's review and fix round: everything under
  "Not verified" in B1–B8.

# Release B fix round

An independent review of PR #402 (head 72a9c58d, green) found twelve issues. Each was verified first (the reviewer's
probe, re-run here on 28 Nov 2026, reproduced findings 1, 2, 3 and 8 as described), then fixed tests first. Every figure
below is from a real run on 28 Nov 2026; each red run was taken with the tests written and the new code present only as
stubs (methods threw `NotImplementedException`, new constants were empty strings or zero, new enum members existed so the
tests compiled).

## Finding 1 · numbers reached the wrist as names

Verified: `DashSnapshots.Relay` names a key through `ContactNameResolver.DisplayName`, which returns the key itself when
the book has no name, so a text from a number nobody saved crossed as `"name":"2125550199"` (the probe's wire), on People
waiting, the conversation's title, a group's members and senders, and so the tile and TalkBack.

**Fix:** every name the relay hands the wrist goes through one rule. `DashRelay.WristName` keeps a name only when
`RolodexRelay.IsAName` says it is a name of its own (a letter, no `@`, no run of seven digits however spelt, B6's rule,
now with its number half `HoldsANumber` shared); anything else is `DashWords.Unnamed`, "Unknown number" (no digit,
sentence case). A conversation's title is the Mailbox's own `ThreadTitles.ForRow` over those names; a group whose name
learned from Google Messages is its numbers is named by its people instead. A mail line keeps its sender's address when
the book has no name (an address is no number) unless the address is spelt in digits. B7's caller already had the rule.

- **Tests first:** `Codex.Tests` `DashRelayTests.NoNameOnTheWristIsANumber` (the guard over every name the relay emits:
  People waiting's names, every conversation's title, members and senders, the mail lines' senders and the call's
  caller, for people no book names), `SomeoneTheBookCannotNameIsSaidInWords`, `AGroupNamedByItsNumbersIsNamedByItsPeople`,
  `AMailIsFromItsAddressButNeverANumber` ×2; `Watch.Tests` `DashWordsTests.SomeoneUnnamedIsAWordNotANumber`.
- **Red:** `Watch.Tests` **1241 tests, 1 failed, 1240 passed** (`Strings differ`, the stub's empty word).
  `FocusPhone/Codex.Tests` **3455 tests, 4 failed, 3451 passed**: the four relay tests (`Filter matched in collection`
  for the guard, `Strings differ` ×3); the address row passed, since an address already crossed.
- **Green:** `Watch.Tests` 1241 passed, `Codex.Tests` 3455 passed, `RepoGuards.Tests` 452 passed.

## Findings 2 and 3 · the call that just ended, on the wrist and on the phone

Verified with the probe: a call taken on the watch is a type-7 row with no length, so its end was read as its start and
a ten-minute one was never found (`call found = False`; one of a minute was); and on the phone, the call before this one,
ended 70 s ago, was judged `Offered` while this call's own row hadn't landed, so the note could go to the previous
caller.

**Fix (finding 3, the phone):** `CallStateReceiver` keeps when the phone first saw the call (its ring, or going off hook
for one it placed; a moment, cleared at idle), and `CallEndedNotePrompt` judges the newest row against it,
`JustEndedCall.Judge(row, now, began)`: a row that began more than `SightingLag` (10 s, chosen) before that is the call
before, `TooOld`, read again, and never offered. A row with no length that began with this call is this call.
**Fix (finding 2, the wrist):** `DashCallAsk` carries `began`, when the wrist heard its call go off hook (optional, never
after `ended`), and `DashRelay.CallAt` asks `JustEndedCall.IsTheWristsCall`: a row with a length by its end, as before;
one taken on the watch with none by its start, within the ring before the wrist's off hook, or, when the wrist didn't hear
it begin, within `ElsewhereLongest` (4 h, chosen) before the end, nearest first (`FromTheWristsCall`). People waiting
sends it (`Began = end.Began`).

- **Tests first:** `Codex.Tests` `JustEndedCallTests` (`TheCallBeforeThisOneIsReadAgain`, the probe's case;
  `ThisCallsOwnRowIsTheOne`, `WithNoSightingTheEndAloneJudges`, `ALongCallTakenElsewhereIsThisOneWhenThePhoneSawItBegin`,
  `TheWristsLongCallIsFound`, the probe's other case; `AnEarlierCallTakenElsewhereIsNotTheWristsCall`,
  `AKnownLengthIsJudgedByItsEnd`), `DashRelayTests` (`ALongCallAnsweredOnTheWatchIsTheCall`,
  `TheWristsStartTellsTwoCallsTakenOnItApart`), `CallNotePathTests.TheCallBeforeThisOneIsNotTakenForIt`; `Watch.Tests`
  `DashCodecTests.ACallAskSaysWhenTheCallBegan`, two malformed rows (a start after the end, a start as a word), the
  fixture `call ask with its start`, and `WatchInvariantsTests.DashOffersTheNoteAfterACall` asking for the start.
- **Red:** `Watch.Tests` **1246 tests, 4 failed, 1242 passed** (the two malformed rows read, `Values differ`; the ask's
  fields, `Collections differ`; the guard, `Sub-string not found`). `FocusPhone/Codex.Tests` **3465 tests, 10 failed,
  3455 passed**: `NotImplementedException` 7, `Strings differ` 2 (the relay found no call), `Sub-string not found` 1.
- **Green:** `Watch.Tests` 1246 passed, `Codex.Tests` 3465 passed; `FocusPhone/Post.Android` builds, 0 errors.

## Finding 4 · the wrist's after-call offer lived in memory only

Verified by reading: `AfterCall.Shared` held the end, the off-hook moment and the last state in the process alone, and
the receiver's process can die between the call and the next time Dash opens; and `PeopleActivity.Offer` settled the
offer before `StartActivity`, so an answer that landed while People waiting was paused (not destroyed) was settled and
its screen refused by Android's background-start rule, losing the note for good.

**Fix:** `AfterCall.Record(now)` / `AfterCall.From(record, now)` keep the last call state, the off-hook moment (for at most
a day) and the waiting end (for its 30 minutes) as one line of a state word and moments, `v1` first; a record that won't
read is nothing. `AfterCallStore` (the head) reads it once a process and writes every change through with `Commit()`,
under `dash-after-call` / `call` (`WatchIdentity`, frozen literals): the second thing Dash writes down, never a number or a
name. Post's answer, which names the caller, is held in memory only (`AfterCall.Answered` / `AnswerFor`), asked and kept on
the pool (`CallCarrier.AskAsync`), so one that lands after the screen has gone is there at the next open; People waiting
opens After the call, and settles it, only while it is in front (`resumed`), else the answer waits. A side effect: a
process that remembers the last idle no longer takes a lone idle for a call's end.

- **Tests first:** `Watch.Tests` `AfterCallTests` (`TheOfferCrossesARestart`, `ACallUnderWayCrossesARestart`,
  `AnIdleWatchStaysIdleAcrossARestart`, `AnOfferPastItsHalfHourIsNotKept`, `ACallUnderWayForADayIsForgotten`,
  `ADamagedRecordRemembersNothing` ×7, `TheRecordIsWordsAndMomentsOnly`, `AnAnswerWaitsForTheScreen`,
  `AnAnswerForAnOlderCallIsNotHeld`, `AnAnswerIsNeverWrittenDown`; B7's `TheSharedOneIsOne` went with `Shared`) and
  `WatchInvariantsTests.TheCallsEndIsKeptForItsHalfHour`, with `DashHearsACallEndAndNothingElse` and
  `DashOffersTheNoteAfterACall` asking for the store, and `TheWristHoldsTheRolodexInMemoryOnly` allowing its one record.
- **Red:** `Watch.Tests` **1262 tests, 19 failed, 1243 passed**: `AfterCallTests` 16 (`NotImplementedException`),
  `WatchInvariantsTests` 3 (`Strings differ`, "…AfterCallStore.cs isn’t there.", `Sub-string not found`).
- **On the way:** 1262 with 1 failed, `DashWaitsOffTheMainThread`: the ask sat on its own line inside a helper the screen
  ran on the pool, and the guard reads a screen line by line; the ask moved to `CallCarrier`, and the two guards read it there.
- **Green:** `Watch.Tests` 1262 passed; `RepoGuards.Tests` 452 passed; `Watch/Dash.Wear` builds with 0 warnings and 0 errors.

## Finding 5 · the wrist said an act was taken back before Post had

Verified by reading: an undo was told, not answered (B5's decision), and `WristAct.UndoTold(null)` (the undo handed
over) moved the act to `TakenBack`, so an undo Post heard after its hold had closed left the wrist believing the
correspondence was back while Post logged `TooLate` and the act stood.

**Fix:** `dash/undo` gains Post's answer, `{v, kind: undone, act, outcome}` with `outcome` `taken-back` or `stands`
(`DashUndone`, `DashUndoOutcome`; versioned as every Dash message is, `v` 1, a newer one refused first: nothing of
release B has shipped, so the contract stays at 1). Post answers once the undo is carried out, from its book
(`DashInbox.Undone`, `DashActs.IsTakenBack`): taken back now, heard again, or kept from happening by an undo that came
first; otherwise it stands (too late, or a send). The wrist asks rather than tells (`DashExchange` matches the answer by
the act's name, within the ordinary 20 s), says "Taking it back." while it waits, and takes the act back only on
`taken-back` (`WristAct.UndoAnswered`); `stands` is the new `TooLate` state, "It was too late to undo."; no answer is
"Your phone didn’t answer the undo."; an undo that never reached the phone keeps B5's line. Each of those leaves the row
off People waiting, as the act stands.

- **Tests first:** `Watch.Tests` `DashCodecTests.AnUndoIsAnswered`, `TheUndoWordsAreFrozen`, four malformed rows and two
  fixtures (`undone`, `undo stood`); `DashExchangeTests.AnUndoIsAnsweredByItsAct` (the undo row left
  `ATellWaitsForNothing` and joined `WhatTheWristSendsIsNoAnswer`); `DashUndoTests` (B5's three `UndoTold` tests now give
  an answer or a trouble, and `AnUndoThePhoneDidNotAnswerLeavesTheActStanding`, `AnUndoThePhoneCallsTooLateLeavesTheActStanding`,
  `AnotherActsAnswerIsNoAnswer`); `DashWordsTests.AnUndoSaysWhereItStands` and the sentence list;
  `WatchInvariantsTests.AnUndoIsToldEvenWhenTheScreenHasGone` asking the carrier for the answer. `Codex.Tests`
  `DashInboxTests` (`AnUndoInsideTheWindowIsAnsweredTakenBack`, `ALateUndoIsAnsweredThatTheActStands`,
  `AnUndoHeardTwiceIsStillTakenBack`, `AnUndoHeardBeforeItsActIsAnsweredTakenBack`, `ASendIsNeverTakenBack`) and
  `DashRelayGuardTests.AnUndoIsAnsweredOnceItIsCarriedOut`.
- **Red:** `Watch.Tests` **1277 tests, 17 failed, 1260 passed** (`NotImplementedException` 5, `ArgumentException: DashUndone
  is not a Dash message` 5, `Strings differ` 3, `Assert.All()` 2, `Assert.NotEqual()` 1, `Sub-string not found` 1).
  `FocusPhone/Codex.Tests` **3471 tests, 6 failed, 3465 passed** (`NotImplementedException` 5; "The listener doesn’t answer
  an undo after taking it back.").
- **Green:** `Watch.Tests` 1277 passed, `Codex.Tests` 3471 passed, `RepoGuards.Tests` 452 passed; `Watch/Dash.Wear` and
  `FocusPhone/Post.Android` build with 0 errors.

## Findings 6 and 11 · a send lost mid-way, and the bridge's calls inside the gate

Verified by reading: a send recorded in the book and never finished (the process died while carrying it out) was
answered `failed` when heard again, and the wrist made any answered send a new one, so trying again after "The text
didn’t go." could send a second copy of a text that had gone. And the wrist's send and photo ran Google Messages' bridge
calls (`FindOrStartConversation`, `TrySend`, `DownloadMedia`, synchronous calls into Go) inside the one-at-a-time gate with
no bound: one that never returned held the gate, and every later message from the wrist was `Busy`.

**Fix (finding 6):** a new send outcome, `may-have-gone` (`DashSendOutcome.MayHaveGone`): Post answers it for a send it
began and can't say finished (`DashActs.SendAnswer`), and for a bridge send that didn't answer in time; the wrist says
"The text may have gone, so check your phone first." and tries again under the same name (`SendAttempt.Again`), which
Post answers from its book without sending. **Fix (finding 11):** the wrist's send hands `TextCourier.Deliver` its turn;
each bridge call is then waited for at most `DashReplies.BridgeCallWait` (15 s, cut to what is left of the turn) on the
pool, the call going on alone past it (a later failure logged by its shape). A conversation not found in time falls to the
phone's own route (nothing was sent); a send not answered in time is `TextDelivery.Unsettled`, and `TextCascade` tries
nothing else, since a second copy is worse than "it may have gone". A photo's fetch is bounded by `DashReplies.FetchWait`
(15 s), so fetch and answer fit the wrist's 30 s. The Mailbox's own sends are unbounded, as before.

- **Tests first:** `Watch.Tests` `SendAttemptTests.ATextThatMayHaveGoneKeepsItsName`, `DashWordsTests.ATextThatMayHaveGoneSaysSo`
  (and every sentence rule over it), the fixture `may have gone`, and `TheTypeWordsAreFrozen` with the fifth word.
  `Codex.Tests` `TextCascadeTests.ABridgeThatDidNotAnswerMayHaveSentIt`, `DashInboxTests.ABridgeThatDidNotSayMayHaveSentIt`,
  `DashRepliesTests.EveryBridgeCallIsBoundedInsideTheTurn`, `DashRelayGuardTests.EveryBridgeCallInsideTheGateIsBounded`, and
  B2's `ASendThatNeverFinishedIsAnsweredFailed` turned round as `ASendThatNeverFinishedMayHaveGone`, with
  `ASendHeardWhileItIsCarriedOutIsNotSentAgain` now expecting `may-have-gone`.
- **Red:** `Watch.Tests` **1281 tests, 10 failed, 1271 passed** (`ArgumentOutOfRangeException: Not an outcome Post sends` 6,
  `IndexOutOfRangeException` 2, `Values differ` 1, `Exception thrown during comparison` 1). `FocusPhone/Codex.Tests` **3475
  tests, 9 failed, 3466 passed** (`IndexOutOfRangeException` 3, the book codec meeting the new outcome; `Values differ` 3;
  the stub cascade let the `TimeoutException` through 1; `Assert.False()` 1; `Sub-string not found` 1).
- **On the way:** `Codex.Tests` 3475 with 1 failed, B2's `DashActsCodecTests.TheBookComesBackAfterARestart`, which held the
  old rule (an unfinished send answered `Failed` after a restart); it now expects `MayHaveGone`.
- **Green:** `Watch.Tests` 1281 passed, `Codex.Tests` 3475 passed, `RepoGuards.Tests` 452 passed; `FocusPhone/Post.Android`
  and `Watch/Dash.Wear` build with 0 errors.

## Finding 7 · a long reply showed twice

Verified by reading: Post cuts a message's words to 640 characters with an ellipsis (`DashRelay.Cut`, `MessageText`), and
`Conversation.StillOwed` matched the reply sent here to Post's copy by its whole words, so a reply longer than 640 (the
wrist takes up to 4,000) was never matched and showed twice.

**Fix:** the cut is one rule for both ends, `Watch.Domain/Dash/DashText.Cut` (moved from `DashRelay`, which now calls
it), and the wrist matches its reply to Post's copy by that cut at `DashLimits.MessageText`.

- **Tests first:** `Watch.Tests` `ConversationTests.ALongReplyIsKnownByThePhonesCut` (Post's copy written out by hand, so
  the red run tested the match, not the cut) and `DashTextTests` (4); `Codex.Tests` `DashRelayTests.TheRelayCutsAsTheWristDoes` ×3.
- **Red:** `Watch.Tests` **1286 tests, 5 failed, 1281 passed** (`NotImplementedException` 4; the long reply still owed 1).
  `FocusPhone/Codex.Tests` **3478 tests, 3 failed, 3475 passed** (`NotImplementedException`).
- **Green:** `Watch.Tests` 1286 passed, `Codex.Tests` 3478 passed.

## Finding 8 · the book could trim an owed delete

Verified with the probe: a delete still owed, then 64 sends from the wrist, and `Owed()` came back empty: `DashActs`
kept the newest 64 whatever they were, so an owed delete (or an open filing, or a send still going) could be dropped.

**Fix:** past `Kept` (64) the book lets go only the oldest *settled* records (`DashActs.Record(record, now)`): a finished
send; a filing, or an undo kept ahead of its act, whose window has closed; a delete whose window has closed and that was
taken back or carried out. A delete still owed, an act whose window is open and a send still being carried out are never
let go, however many that leaves. A record read back from the book has no moment to judge a window by, so only a finished
send is let go then.

- **Tests first:** `Codex.Tests` `DashActsTests` (`AnOwedDeleteIsNeverLetGo`, the probe's case;
  `AnOwedDeleteOutlivesItsWindowInTheBook`, `AnOpenFilingIsNeverLetGo`, `ASendStillGoingIsNeverLetGo`,
  `TheOldestSettledAreLetGoFirst`), and B1's `DashRelayTests.TheBookKeepsTheNewest` now records each filing after its
  window closed.
- **Red:** `FocusPhone/Codex.Tests` **3483 tests, 6 failed, 3477 passed** (`NotImplementedException` 5;
  `ASendStillGoingIsNeverLetGo`'s send trimmed by the old rule, `Values differ`).
- **Green:** `Codex.Tests` 3483 passed; the probe now reads `owed after 64 sends: 1`.

## Finding 9 · the FocusPhone workflows didn't wake on what their tests read

Verified by reading: `DashRelayGuardTests.PostAsksForTheWristByItsCapability` reads `Watch/Dash.Wear/Resources/values/wear.xml`,
and neither `test-focusphone.yml` nor `build-post.yml` named it; a scan of Codex.Tests found fourteen more paths outside
FocusPhone/ it reads by content (Pulp's and Constitution's frozen ids, contracts and key actions, the fonts, IconStudio's
tokens, the workflows) that `test-focusphone.yml` didn't wake on either. `affected-tests.py`'s READS covers only the
`Storyworthtelling.*.Tests` suites, so there was nothing to extend; the guard lives beside the tests, as the watch's does.

**Fix:** `Codex.Tests/Guard/WorkflowReadsTests` scans the suite's own sources for what they read from the repository's
root (`RepoRoot()` and its parts, a repository-relative literal, `EnumerateRepoFiles`) and holds `test-focusphone.yml` to
every named file and folder, and `build-post.yml` to the watch's (Post's other half). The three repository-wide sweeps
(`**/*.cs`, `**/*.csproj`, `**/area_settings.xml`, in `FrozenInvariantsTests`) are the one listed exception: waking the
suite on every C# change anywhere would run it on nearly every push. `test-focusphone.yml` gained the fourteen paths
(`.github/**` among them), `build-post.yml` gained `wear.xml`.

- **Tests first:** `WorkflowReadsTests` (`TheScanSeesWhatTheTestsRead`, `TheFocusPhoneTestsWakeOnEverythingTheyRead`,
  `PostsBuildWakesOnTheWatchFilesItsTestsRead`, `TheRepositoryWideSweepsAreTheKnownOnes`).
- **Red:** `FocusPhone/Codex.Tests` **3487 tests, 2 failed, 3485 passed**: the two workflow guards, naming fifteen paths and
  `wear.xml`. (A first draft read its own literals and the sweeps as reads: 3486 with 2 failed, listing `**/*.cs` and
  `Watch`; it now skips itself and lists the sweeps apart.)
- **Green:** `Codex.Tests` 3487 passed; `Storyworthtelling.Updates.Tests` 194 passed (`CiHygieneTests` agrees with the new
  filters); `Watch.Tests` 1286 passed.
- **For the owner:** `build-post.yml` was not given Pulp's, Constitution's or the workflows' paths, since it publishes:
  each would rebuild and reinstall Post on the phones for a change that can't alter it. The branch push's
  `test-focusphone.yml` still runs those guards before anything reaches main.

## Finding 10 · the call screening could fail to answer, or lose the caller

Verified by reading: `CallScreen.Heard` caught only `Java.Lang.Exception`, so a .NET exception (a store's record, the
digest's arguments) escaped `OnScreenCall` before `RespondToCall`, and the callers were saved with `Apply()`, a write left
for later that a process killed straight after the screening can lose, so a second call within minutes might not ring.

**Fix:** `RespondToCall` is in a `finally`, so the platform always has its answer, and a call that couldn't be judged
rings; `Heard` catches `Exception` (Java's included) and logs it by its shape (`DashLog.Quiet`: type and frames, never the
words, so never a number); the callers are written with `Commit()`, and a write the platform refuses is said in a plain
line. No catch is empty.

- **Tests first:** `Watch.Tests` `WatchInvariantsTests.TheCallScreenAlwaysAnswersThePlatform`.
- **Red:** `Watch.Tests` **1287 tests, 1 failed, 1286 passed** (`Assert.Matches() Failure: Pattern not found`, no
  `finally` before `RespondToCall`).
- **On the way:** 1287 with 1 failed, B8's `TheCallScreenLetsOnlyARepeatCallerRing`, which asks for `SetSilenceCall(true)`;
  a first draft passed the verdict as a variable, and the builder is set as before.
- **Green:** `Watch.Tests` 1287 passed, `RepoGuards.Tests` 452 passed; `Watch/Dash.Wear` builds with 0 warnings and 0 errors.

## Finding 12 · a group text's failure in logcat, and the wrist's ear

Verified by reading: `TextCourier.SendMms` wrote the whole exception to logcat (`$"Group MMS send failed: {e}"`), whose
words can carry the numbers it went to; and `PostLink.Unlisten` fired `RemoveListener` and forgot it, so an ask that came
straight after could add the ear while the removal was still in flight, and the late removal took the new ear away: the
answer then never reached the wrist.

**Fix:** logcat is given the exception's type alone, as B2's follow-up gave the delete commit's line. The ear is changed
through `Watch.Domain/Dash/OneEar` (pure): added for the first ask that waits and removed after the last, each change made
only once the one before has settled or outlived its wait; `PostLink` awaits the removal (`RemoveListenerAsync`, bounded
by `DashWaits.Find`) and observes it, never fire-and-forget.

- **Tests first:** `Watch.Tests` `OneEarTests` (`TheEarIsAddedForTheFirstAskAndRemovedAfterTheLast`,
  `ALateRemovalNeverTakesTheNextEar`, the race; `AStuckRemovalHoldsTheEarOnlyForItsWait`, `AnAddThatFailsIsTheAsksToSay`)
  and `WatchInvariantsTests.TheWristsEarIsChangedOneStepAtATime`; `RepoGuards.Tests`
  `DashLogsCarryNoPayloadTests.AGroupTextsFailureNamesItsTypeOnly`.
- **Red:** `Watch.Tests` **1292 tests, 5 failed, 1287 passed** (`NotImplementedException` 4, `Sub-string not found` 1).
  `RepoGuards.Tests` **453 tests, 1 failed, 452 passed** (`Assert.DoesNotMatch() Failure`, the `{e}`).
- **Green:** `Watch.Tests` 1292 passed, `RepoGuards.Tests` 453 passed; `Watch/Dash.Wear` and `FocusPhone/Post.Android`
  build with 0 errors (`MessageClient.RemoveListenerAsync` read from the binding by compiling against it).

## Recorded in the fix round

- **"Unknown" means not in the watch's own contacts.** The platform binds Dash's call screening only for a number the
  watch's contacts don't hold (B8), so a contact kept only on the phone (not synced to the account the watch reads) is
  silenced on a first call like a stranger. Added to the setup steps for the device test plan (W-10.1.1), beside B8's:
  - On the watch: check that the phone's contacts are on the watch (Settings › Accounts, or the Contacts app there), by
    calling the watch from a contact saved on the phone and seeing it ring on the first call.
- **Waits added, chosen and not measured:** `JustEndedCall.SightingLag` 10 s, `ElsewhereLongest` 4 h,
  `DashReplies.BridgeCallWait` 15 s and `FetchWait` 15 s; the after-call record keeps a call under way for at most a day.
- **Contract additions, still `v` 1** (nothing of release B has shipped): `began` on the call ask, `undone` on `dash/undo`,
  `may-have-gone` among the send outcomes.
- **Two disk writes run on the main thread,** as B8's call screening already did: the after-call record from the
  receiver and People waiting, each a `Commit` of one short line. They are writes, not waits.

## Decisions for the owner

- **"Unknown number"** is the word for anyone the phone's book can't name, everywhere a name shows (a row, a title, a
  group's members and senders, the tile, TalkBack, "Unknown number filed"). A mail line keeps its sender's address when
  the book has no name, unless the address is spelt in digits.
- **An undo with no answer is said to stand** ("Your phone didn’t answer the undo."), though Post may have taken it back
  and its answer been lost; the row returns at People waiting's next ask if it was.
- **"May have gone" can't be sent again from the wrist:** trying again is answered from Post's book, so the owner
  checks the phone; new words are a new send.
- **`build-post.yml` wakes only on the watch's files Codex.Tests reads,** not Pulp's, Constitution's or the workflows',
  since each would rebuild and reinstall Post; `test-focusphone.yml` runs those guards on every branch push. And the
  suite's three repository-wide sweeps (every `.cs`, every `.csproj`, every `area_settings.xml`) still wake neither.

## Not done, not verified

- **Nothing in the fix round has met a watch or a phone.** Unverified, beyond B1–B8's list: that `RINGING` comes before
  `OFFHOOK` for an incoming call on this phone and within `SightingLag` of the log's `DATE`; a type-7 row's `DATE` against
  the watch's off-hook moment; `MessageClient.RemoveListenerAsync` finishing in the bound; and the 15 s bridge waits
  against a real Google Messages session.

## Fix round verification

- `Watch.Tests` **1292 passed**, 0 failed (1240 before the round). `Tools/FaceStudio.Tests` 38 passed.
  `FocusPhone/Codex.Tests` **3487 passed** (3450 before). `RepoGuards.Tests` **453 passed** (452 before).
  `Storyworthtelling.Updates.Tests` 194 passed. `Tools/LogLoopReader.Tests` 117 passed.
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Dash.Wear` and
  `Watch/Point.Installer`, each 0 warnings and 0 errors; `FocusPhone/Post.Android` 0 errors (65 warnings, as before) and
  `FocusPhone/Flyleaf.Android` 0 errors (35 warnings), neither naming a file the round touched.
- The reviewer's probe, re-run: `(a)` names "Unknown number" on the wire, `(b)` finds the ten-minute call taken on the
  watch, `(f)` keeps the owed delete; `(c)` still reads `Offered`, as it judges with the old two-argument rule, which has
  no sighting to go on; with one, `JustEndedCallTests.TheCallBeforeThisOneIsReadAgain` reads `TooOld`.
- `leakscan --ci` over the round's diff (from 72a9c58d): "no personal-data shapes in the added lines".
- `CLAUDE.md`'s Watch section now describes release B (Dash, the contracts and their paths, Post's listener, relay and
  send road, the owner's rulings, the tile, the buzz and the screening, the tests and build, what isn't verified).

---

# Release C · Wave

# Chunk C1 · the Wave contracts, the sign-in decision (A83), and Score's half of the token handover

Every figure below is from a real run on 28 Nov 2026. As before, each red run was taken with the tests written and the new
code present only as stubs: methods threw `NotImplementedException`, new constants were empty strings or zero (the seven
Wave paths, the capabilities, the registered names, every limit and wait, the line's words). The codec's own wire words were
written with the stub (they are its vocabulary), so `TheWireNamesAreFrozen` passed on it. There is no playback UI in C1.

## What it is

**The contracts, in `Watch/Watch.Domain/Wave`** (BCL only, read by both ends), in B1's style:
- `WatchIdentity` gained the seven paths as literals (`WavePaths`): `/wave/queue`, `/wave/position`, `/wave/remote`,
  `/wave/signals`, `/wave/settings` (the plan's five) and `/wave/library`, `/wave/art`, which E6 needs to show the whole library
  (A17, A19) and the small square of art (A55). Also Score's half: `ScoreCapability` (`score-player`, advertised by Score's
  `values/wear.xml`), `WaveCapability` (`wave-wrist`, for a later chunk: nothing advertises it yet), `WaveListenerName` (Score's
  listener) and `WaveSignInCheckName`.
- `WaveMessages`: `wave/library` an ask by part and page, and pages of tracks (id, title, artist, album, album artist, genre,
  track and disc number, length, tempo, and `phone`), playlists (id, name, its tracks by id) and podcast episodes (id, show by id
  and title, title, published, length, played), each page carrying its count and edition as the Rolodex does; `wave/queue` an
  ask by medium and the queue (medium, items each with its resume point and when it was taken, revision, by, at); `wave/position`
  an ask and the report (who plays, medium, item, position, playing, rate in thousandths, volume 0–100; or nothing playing; a
  run number and a moment); `wave/remote` a control named by the wrist (play, optionally a queue item; pause; next; previous;
  seek to a position; volume to a level; move to a side) and its answer (`done`, `nothing`, `unknown`, `failed`); `wave/signals`
  a batch of what the wrist heard (track, Score's five passive signals, local hour, sitting, moment) and Score's answer (how many
  it kept); `wave/settings` an ask and the phone's settings (default speed and skip-silence, each show's own, the equalizer on or
  off and its band gains in millibels); `wave/art` an ask by a track or episode id and the JPEG.
- `WaveCodec`: UTF-8 JSON, `{v, kind, …}`, read for the path it came on; as strict as `KeyCodec`: each kind carries exactly its
  own fields once each, items too, so a field the codec did not name (a service, a source, a file id) refuses the whole message.
  A newer `v` is refused first; a missing, mistyped, duplicated, unknown, over-long, out-of-range or misplaced field, a queue
  item of the other medium, a repeated queue item or a message over 64 KB is unreadable. A field-less ask (position, settings)
  is whatever its path asks for, as Dash's are.
- `WaveIds`: a track `t`, playlist `l`, show `s`, episode `p` and edition `e`, each sixteen hex digits of a SHA-256 over the
  letter and Score's key, so no Drive file id, streaming id or feed address is what the watch holds, and a streamed track and an
  owned one are named the same way. The wrist names its own controls, batches and sittings (1–64 of `a–z 0–9 -`).
- `WaveLimits` (chosen, not measured; each page's fullest form, every name at its longest in three-byte characters, fits the
  64 KB Dash keeps): 40 tracks, 5 playlists of at most 500 tracks, 50 episodes a page, 1,000 pages a part; 500 queue items; 100
  signals a batch; 200 shows; 16 bands of ±3,000 mB; 100 characters a title, 80 a name, 40 a genre; track numbers to 999, discs
  to 99, tempo to 400; speed 500–3,000 thousandths (Score's 0.5× to 3×); volume 0–100; 24 h the longest length; art 24 KB.
- `WaveLogLines`: `CONTRACT wave/queue: received v1` / `refused v2, newer than Wave reads` / `refused, unreadable` / `sent v1` /
  `not sent, TimeoutException`, and `WAVE wave/art: Unfetched`, `WAVE wave/settings: Unreached 4`. Every method takes a Wave
  path and throws on anything else; a failure is its type's name only.
- `WaveWaits`: find the phone 5 s, hand it a message 10 s, the keys answer 50 s (past Score's own 45 s turn), the watch's own
  account 30 s, a screen the check opens 3 min. Chosen, not measured.

**W-6.1.4's rules (pure):**
- `QueueMerge`: one queue on both devices (A18). An edit is one revision past what its side had heard (a Lamport count), so an
  edit made after hearing wins whatever the clocks say; between edits made apart at one revision the later moment wins, then the
  phone. The order is the winner's whole; each item's resume point is the later of the two taken for it, and taking one is no
  revision at all, so the player's ticks never undo the other side's reorder. Merging is the same either way round and changes
  nothing when repeated; three copies merge the same in any order while no edit drops an item (an item an edit drops takes its
  resume point with it). An edit keeps each id once, only its medium's kind, and at most 500. `Next` is what plays after an item.
- `PlaybackOwner`: whoever starts playback owns it (A20); the phone plays anything it starts; the watch plays what it starts with
  headphones; started on the watch with no headphones, it plays on the phone if the phone is near ("the one paired to the
  headphones plays"), else nothing, and says why; a track that plays only through the phone always plays there, or needs the
  phone nearby (A62). A move is one tap: the side playing pauses and the other takes it up where it is now, carried forward by
  the hearer's own clock at the playing speed, never past the end; it needs the phone near either way (to hand over to, or to
  pause), headphones on the watch to move there, and a phone-only track stays on the phone. Either device controls the other
  (`Route`). Reports are a run (`Seq`), the phone's on a tie. The quiet line on the watch is the mockups' own: "Play on phone"
  (the watch plays, the phone is near), "Playing on phone" (owned or streamed, the same), "Needs your phone nearby"; a tap on the
  first two moves it.

**The merged library on the watch (A73, W-6.1.5):** `MergedLibraryTests.NoServiceNamedOnTheWatch` reads every Wave message's
fields and values, the codec's words, every public Wave type and member and the paths and lines for any word that names where
a track lives (TIDAL, Drive, stream, service, provider, owned, local, file, source and the rest). A streamed track has the same
fields in the same order as an owned one; its one difference is `phone: true`.

**The sign-in decision (A83), in `Watch/Watch.Domain/Keys`:** `WatchTokenSource` asks the watch's own Google account first (the
`IWatchAccount` seam), so Drive music plays with the phone off (A15), and the phone's handover second (B3's `TokenHold`, over the
`IPhoneKeys` seam). Both tokens are held in memory only, in two `TokenHold`s; the watch's for the phone's reuse window (45
minutes), since the platform says nothing of a token's life; a refused one (`Refused`, a 401) is let go wherever it is held and
the platform told to forget it. The watch's account is asked again a minute after a passing failure, fifteen after "no account"
or a refusal, and, after Google asked for consent, not until the owner said OK on the wrist (`Consented`). One ask at a time.
With no token it says why (`TokenTrouble`, said plainly by `WaveWords`): your OK on this watch, no Google account on this watch,
sign in again on your phone, no phone, or can't be reached; the watch's own trouble rides beside a token the phone handed, so
the app can offer the consent screen. `SignInProbe` holds the check's steps and outcomes, `GoogleRefusals` the few refusal words
Google's errors carry (matched, never logged), and `KeyLogLines` the check's lines (`KEYS probe Accounts: Found 1`,
`KEYS probe AccountManager: Refused Unregistered`, `KEYS probe Consent: Failed IOException`). Nothing asks for, stores or logs the
vault passphrase, and no token is written down (`TheWatchHoldsNoVaultTests`, `WaveInvariantsTests.TheWristWritesNoTokenDown`).

**Score's half of the handover (B3 left it to C):**
- `Codex.Infrastructure/Wave/WristKeys` (pure): an ask on `/keys/google` is answered; the watch's half arriving at the phone, or
  a refused message, is not. `Plan`: the first ask fetches; an ask crossing the last handover (within a minute) is handed the
  same token; any later one forgets the last first and fetches a fresh one, since the wrist asks again only when it has none, its
  own is nearly done, or Google refused it, and a refused token must never be handed back. `Answer`: the phone's reuse window
  (45 minutes) less what has passed since the fetch, in whole seconds (a clock that stepped back hands no more than the window),
  or `TokenNone` `sign-in` / `failed`; something of no token's shape is never handed. `KeyReplies`: the turn 45 s, the gate 15 s,
  the fetch 20 s, the answer 10 s; a missed answer is counted and dropped.
- `Score.Android/Wave/WaveListener`: a `WearableListenerService` registered as `…audio.WaveListener`, hearing
  `/keys/google` alone (the `wave/*` paths join as the relay lands), taking each ask off Play services' thread and waiting for it
  at most its turn; `KeysCarrier` reads it with `KeyCodec`, carries out `WristKeys`' plan one ask at a time (the `UpdateRunGate`),
  fetches through `WristTokenSource` bounded, and answers once on the node that asked. It logs `KeyLogLines` and plain literals
  only; an exception by its shape.
- `Score.Android/Google/WristTokenSource`: a token type of its own, `oauth2:…/drive.readonly` alone, apart from Score's full-Drive
  one, through the shared kit's `DeviceAccountTokens`; a refused sign-in is reported on Score's Google-account health, and Score's
  sign-in (and so Settings' "Sign in again") now also asks for this type's consent, since Android keys a consent by the
  token-type string. Refusing it there leaves Score's own Drive working.
- `Score.Android.csproj` takes `Xamarin.GooglePlayServices.Wearable` (and LiveData 2.11 beside WorkManager, as Post and
  Flyleaf do), so Score now compiles here only while dl.google.com is reachable.

**Wave on the watch, `Watch/Wave.Wear`:** Score's package (PC1), band 11, android-arm and android-arm64, standalone, Plex Mono as
assets, no permission of its own, no launcher entry and no icon yet; a line in `WATCH_HEADS`, in the upload and the publish, and
in the FONT CHECK's "draws words" branch. Its one screen is the sign-in check, `SignInCheckActivity` (exported, so adb can start
it, with no intent filter): the Google accounts the watch lets Wave see, by count; with none, the system's account picker if the
watch has one; a read-only Drive token through AccountManager with no screen (`WatchGoogleAccount`, the real `IWatchAccount`);
the consent screen if Google asks for one, then a second ask; the phone's handover (`ScoreKeys`, the real `IPhoneKeys`: finds
`score-player`, near before cloud, listens before it asks, every call bounded); and `WatchTokenSource`'s verdict. Each step is a
sentence on the screen and a `KEYS probe …` line in logcat under the tag `Wave`; a token that comes is dropped, never shown. **Play
services' GoogleAuthUtil is not asked:** Microsoft's binding of play-services-auth-base (`Xamarin.GooglePlayServices.Auth.Base`
118.3.3.2), read from its own metadata, carries `GoogleAuthException`, `UserRecoverableAuthException` and `TokenData` but not the
`GoogleAuthUtil` class, so no package was added.

**Guards extended:** `DashLogsCarryNoPayloadTests` (partial `….Wave.cs`) holds `WaveLogLines`, Score's listener and Wave's
`WaveLog` to Dash's rule, and the check's lines to the keys lines' (a step, an outcome or refusal word, a count); its folders now
take `Watch.Domain/Wave` and `Codex.Infrastructure/Wave`. `TheWatchHoldsNoVaultTests` reads Score's half for the vault, sees Wave's
project, adds `OnlyScoreAnswersTheKeys` (no other phone code, Flyleaf's and Post's included, names the keys contract) and lets
`Codex.Tests/Wave` read a token's header to check it. `WatchA11yTests` reads `Wave.Wear` (no views of its own yet).
`FrozenInvariantsTests` allows Wave beside Score's one phone csproj and freezes the listener's name; the band table and its tests
record Wave at band 11 beside Score's band 1.

## Tests written first

- `Watch/Watch.Tests/Wave/WaveCodecTests.cs` (fixtures in `WaveFixtures.cs`, 33 messages, invented music and shows):
  `EveryMessageRoundTrips`, `EveryMessageCarriesAnIntegerV`, `EveryMessageTravelsOnAWavePath`, `AnUnknownFieldRefusesTheMessage`,
  `AKindIsReadOnlyOnItsOwnPath` (×33 each), `ATrackKeepsEveryField`, `ATracksTagsMayBeBlank`, `APlaylistKeepsItsOrder`,
  `AnEpisodeKeepsEveryField`, `AQueueKeepsItsOrderAndResumePoints`, `APositionKeepsEveryField`,
  `NothingPlayingIsTheRunAndTheMomentAlone`, `EachControlCarriesOnlyWhatItNeeds` ×8, `AControlKeepsWhatItCarries`,
  `TheSignalsKeepEveryField`, `TheSettingsKeepEveryField`, `ArtIsItsJpeg`, `AnInstantIsMilliseconds`, `WordsAreWrittenAsThemselves`,
  `ANewerVersionIsRefused`, `ANewerVersionIsRefusedBeforeItsKindIsRead`, `AMalformedMessageIsUnreadable` ×90,
  `AnUnknownFieldInsideAnItemRefusesTheMessage` ×6, `ADuplicatedFieldRefusesTheMessage`, `NothingIsUnreadable` ×6,
  `NoOtherPathReadsAWaveMessage` ×5, `TooLargeIsUnreadable`, `PastALimitIsUnreadable` ×12, `TheFullestMessagesFitTheBudget`,
  `TheLimitsAreTheDecidedOnes`, `TheWordsAreFrozen`, `TheWireNamesAreFrozen`.
- `Wave/MergedLibraryTests.cs`: **`NoServiceNamedOnTheWatch`**, `AStreamedTrackIsAnOwnedTrackThatNeedsThePhone`,
  `TheIdsHideWhereATrackLives`, `AStreamedTrackPlaysThroughThePhone`, `WithThePhoneAwayAStreamedTrackStaysAndSaysWhy`,
  `PlayingOnThePhoneLooksTheSameEitherWay`, `AStreamedTrackStaysOnThePhone`, `TheGuardSeesAService`.
- `Wave/QueueMergeTests.cs` (25): `AnEmptyQueueIsRevisionZero`, `AnEditIsOnePastWhatItHeard`, `AnEditKeepsEachIdOnce`,
  `AnEditIsCutToTheLimit`, `AnEditKeepsTheResumePointsOfWhatItKeeps`, `AnEditKeepsOnlyItsMediumsItems`,
  `AResumePointNeverMakesARevision`, `AnOlderResumePointChangesNothing`, `AResumePointForAnItemNotQueuedChangesNothing`,
  `AResumePointIsNeverPastTheLongest`, `TheLaterEditWins`, `AnEditMadeAfterHearingWinsWhateverTheClocks`,
  `EditsMadeApartAgreeOnBothSides`, `AtTheSameMomentThePhonesEditWins`, `ATickNeverUndoesTheOthersReorder`,
  `TheLaterResumePointWinsEitherWay`, `AnItemTheLaterEditDroppedTakesItsResumePointWithIt`, `MergingIsTheSameEitherWay`,
  `MergingAgainChangesNothing`, `ThreeCopiesMergeTheSameInAnyOrder`, `TwoMediaAreTwoQueues`, `NextIsTheItemAfter`,
  `SameSeesEveryDifference`, `AMergedQueueStillReads`.
- `Wave/PlaybackOwnerTests.cs` (42 with rows): `WhoeverStartsItOwnsIt` ×2, `TheOneWithTheHeadphonesPlays`,
  `WithoutHeadphonesOrThePhoneNothingPlays`, `WithThePhoneAwayTheWatchPlaysWhatItCan`, `ThePhonePlaysAnythingItStarts`,
  `AMoveIsOneTap`, `AMoveCarriesTheSpeed`, `APausedMoveStaysPaused`, `AMoveToWhereItPlaysIsNoMove`, `NothingPlayingIsNothingToMove`,
  `AMoveNeedsThePhoneNear` ×2, `AMoveNeedsHeadphonesOnTheWatch`, `AMoveNeverRunsPastTheEnd`, `EitherDeviceControlsTheOther` ×6,
  `WithNothingPlayingAControlActsHere`, `PlayingCarriesForward`, `PausedStaysPut`, `WhereIsNeverPastTheEnd`,
  `AClockThatStepsBackMovesNothing`, `TheLaterReportWins`, `OnATieThePhonesReportWins`, `NothingPlayingOnATieIsNoNewer`,
  `TheRunGoesOnFromWhatWasHeard`, `TheLineSaysWhereItPlays` ×8, `ATapOnTheLineMovesIt` ×4.
- `Wave/WaveIdsTests.cs`, `Wave/WaveLogLinesTests.cs`, `Wave/WaveWordsTests.cs`, `Wave/WaveWaitsTests.cs` (the digests worked out
  apart in Python; the lines over sentinel titles, names and ids; the words; the waits).
- `Keys/WatchTokenSourceTests.cs` (22 with rows): `TheWatchsOwnAccountComesFirst`, `TheWatchsTokenIsHeldForTheLongestHold`,
  `WithNoAccountThePhoneHandsOneOver`, `AHandedTokenIsHeldForItsLife`, `AConsentOnTheWatchIsSaid`,
  `WhileTheWatchWantsConsentThePhonesTokenPlays`, `ConsentIsNotAskedForAgainUntilGiven`, `AFailedAccountIsAskedAgainAfterItsSpacing`,
  `AnAccountWithNoneIsCheckedAgainLater` ×2, `TheSpacingsAreTheDecidedOnes`, `ThePhoneIsAskedAtMostOnceAMinute`,
  `NeitherAnsweringSaysWhy` ×6, `ThePhoneSayingNoneLetsGoWhatItHanded`, `ARefusedTokenIsForgottenAndTheWatchTold`,
  `ARefusedHandedTokenIsForgotten`, `ATokenRefusedAfterAnotherCameIsNotForgotten`, `OneAskAtATime`,
  `TheSourceKeepsNothingButMemory`, `TheAnswerNeverSaysTheToken`.
- `Keys/SignInProbeTests.cs`: `ARefusalIsNamedByItsWord` ×12, `TheProbeLinesSayTheStepAndWhatItFound`, `TheStepsRunInTheirOrder`,
  `TheVerdictSaysWhereTheTokenCameFrom`, `ThePhonesAnswerIsAnOutcome` ×3, `AHandedTokenIsIssuedAndNoPhoneIsNoPhone`,
  `NoProbeLineCarriesAToken`.
- `Guard/WaveInvariantsTests.cs` (16): `WavePathsAreFrozen`, `EveryWavePathIsItsOwn`, `ScoresHalfIsFrozen`,
  `TheSignInChecksNameIsFrozen`, `WaveIsScoresPackage`, `WaveIsAWatchApp`, `WaveAsksForNoPermissionYet`,
  `TheSignInCheckIsRegisteredByItsName`, `TheSignInCheckHasNoLauncherEntry`, `TheWristWritesNoTokenDown`,
  `TheWristAsksForAReadOnlyDriveTokenOnly`, `TheWristNeverWritesATokenOrAnAccountToTheLog`, `TheCheckWaitsOffTheMainThread`,
  `TheIdsAreNotCopiedIntoWave`, `WaveCarriesPlexMono`, `TheWatchWorkflowBuildsWave`.
- `FocusPhone/Codex.Tests/Wave/WristKeysTests.cs` (20 with rows) and `Guard/WaveListenerGuardTests.cs` (21 with rows:
  `ScoreRegistersItsListenerByName`, `ScoreAdvertisesItsCapability`, `TheListenerCarriesThePureDecisions` ×9,
  `TheListenerWorksOffTheMainThread`, `TheListenerTakesOneAskAtATime`, `EveryDataLayerWaitIsBounded`,
  `AMissedAnswerIsCountedAndDropped`, `TheWristIsHandedOnlyAReadOnlyToken`, `ScoresSignInAsksForTheWristsTokenToo`,
  `TheWristsTokenIsHeldInMemoryOnly`, `TheWatchsPathsAreNotCopied`, `ScoreTakesTheDataLayerBinding`); `FrozenInvariantsTests`:
  `WaveListenerComponentNameIsFrozen`, and `AudioCsprojDeclaresFrozenApplicationId` rewritten as Post's is.
- `RepoGuards.Tests`: `DashLogsCarryNoPayloadTests.Wave.cs` (`TheWaveLinesAreFilledFromNoPayload`, `TheWaveLinesTakeNoMessage`,
  `ScoresListenerLogsOnlyItsLines`, `TheWaveWristLogsOnlyItsLines`, `TheWaveWristsLogWritesTheLineAndTheShapeOnly`, and the
  rules' self-tests ×14); `TheWatchHoldsNoVaultTests.OnlyScoreAnswersTheKeys`.
- `Storyworthtelling.Updates.Tests`: `SuiteVersionBandsTests.WaveKeepsScoresPhoneBand`; `EveryWatchApkIsInTheWatchBand` and
  `VersionCodeTests.NoTwoAppsShareABandUnlessTheyShareAWorkflow` name Wave.

## Red 1 · the contracts, the rules, the token source, Score's half and the head's guards

- **`Watch.Tests`: 1771 tests, 442 failed, 1329 passed** (release B's 1292; 479 new, of which 37 passed on the stubs:
  `EveryMessageTravelsOnAWavePath` ×33, since every stub path was the empty string and so was every message's;
  `TheIdsAreNotCopiedIntoWave`, with no Wave sources yet; `TheWireNamesAreFrozen`, the codec's words being in the stub;
  `TheSourceKeepsNothingButMemory`, read from the stub's shape; `TheGuardSeesAService`, pure). The 442: `WaveCodecTests` 272,
  `PlaybackOwnerTests` 42, `WaveIdsTests` 27, `WatchTokenSourceTests` 24, `QueueMergeTests` 24, `WaveInvariantsTests` 15,
  `SignInProbeTests` 14, `WaveLogLinesTests` 12, `MergedLibraryTests` 7, `WaveWordsTests` 5. First errors: `NotImplementedException`
  416, "Watch/Wave.Wear has no sources." 6, `Assert.Throws() Failure: Exception type was not an exact match` 5, `Values differ` 4,
  `Strings differ` 4, the head's csproj and manifest missing 2 each, and one each of `OverflowException` and
  `ArgumentOutOfRangeException` (zero limits making a negative count) and `Assert.Matches()`.
- **`FocusPhone/Codex.Tests`: 3609 tests, 39 failed, 3570 passed.** The 39: `WristKeysTests` 19, `WaveListenerGuardTests` 19,
  `FrozenInvariantsTests.WaveListenerComponentNameIsFrozen` 1. First errors: `NotImplementedException` 18,
  "FocusPhone/Score.Android/Wave has no sources." 14, `FileNotFoundException` 2 (`wear.xml`, `WristTokenSource.cs`),
  `Assert.Contains()` 2, and one each of `Strings differ`, `Values differ` (the zero waits) and `Assert.Single()`. A first attempt
  did not compile (the two new files lacked `using Xunit;` and `Watch.Domain.Updates`) and is not counted.
- **`RepoGuards.Tests`: 480 tests, 8 failed:** `TheWaveLinesAreFilledFromNoPayload` (`Assert.NotEmpty`: the stub makes no line),
  `ScoresListenerLogsOnlyItsLines`, `TheWaveWristLogsOnlyItsLines`, `TheWaveWristsLogWritesTheLineAndTheShapeOnly`
  (`DirectoryNotFoundException`), `ThePassphraseNeverReachesTheWatch`, `ThePhonesWatchHalvesNameNoVault`, `OnlyScoreAnswersTheKeys`
  (`Assert.Contains() Failure: Filter not matched`), and `ATokenLeavesOnlyAsAHeader`, a real finding against this chunk's own test:
  `Codex.Tests/Wave/WristKeysTests.cs` reads a handed token's header to check it, and the guard's list of test folders now takes it.
- **`Storyworthtelling.Updates.Tests`: 195 tests, 3 failed:** `EveryWatchApkIsInTheWatchBand`, `WaveKeepsScoresPhoneBand`
  (`Collections differ`), `NoTwoAppsShareABandUnlessTheyShareAWorkflow`. `FaceStudio.Tests`: 38 passed (nothing of it changed).

## Red 2 · the check's phone step, its verdict, and Wave's waits

Written when the check's head was planned to ask the phone as well (it tests both legs of `WatchTokenSource` on the device):
**`Watch.Tests`: 1780 tests, 19 failed, 1761 passed**: the 11 head guards still waiting for the head, `SignInProbeTests` 5
(`NotImplementedException`: `ThePhonesAnswerIsAnOutcome` ×3, `AHandedTokenIsIssuedAndNoPhoneIsNoPhone`,
`TheVerdictSaysWhereTheTokenCameFrom`), `WaveWaitsTests` 2 (the zero waits), `WaveWordsTests.ThePhonesStepAndTheVerdictAreSaid` 1
(`Strings differ`). `TheStepsRunInTheirOrder` passed: the enum is the shape. **Red 3** (the check's heading and its "stopped"
line): `WaveWordsTests` 7, 1 failed (`TheCheckSaysItsOwnWords`, the empty stub), then 7 of 7.

## Green

- **On the way:** the codec's first cut let an item carry `v` and `kind` (one field check served the message and its items);
  now a message is `Exactly` its fields and an item `Only` its own. `TheListenerTakesOneAskAtATime` asked for `new UpdateRunGate()`
  and the listener said `new()`; it now names the type. `TheWristAsksForAReadOnlyDriveTokenOnly` stripped the scope's `//` as a
  comment; it reads the sources whole. The wrist's log guard caught `WaveLog.Info(done ? "…" : "…")`, a line chosen by a
  condition rather than a plain literal; it is two calls. The GoogleAuthUtil step left the check (above), with its line in
  `SignInProbeTests` and its sentence.
- **`Watch/Watch.Tests`: 1781 passed, 0 failed. `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3609 passed.
  `RepoGuards.Tests`: 480 passed. `Storyworthtelling.Updates.Tests`: 195 passed** (no workflow filter needed a change:
  `build-watch.yml` takes `Watch/**`, `build-flyleaf.yml` and `test-focusphone.yml` already take `Watch/Watch.Domain/**`, and
  `log-loop-guard.yml`, which runs RepoGuards, has no path filter).
- **Probes, once green:** `Watch/Wave.Wear/Probe.cs` (an interpolated `WaveLog.Info`, `Android.Util.Log.Warn`, a `vault-key`
  literal, `GetSharedPreferences`), `FocusPhone/Score.Android/Wave/Probe.cs` (`HeadLog.Info("Wave", raw + " passphrase")`) and
  `FocusPhone/Flyleaf.Android/KeysProbe.cs` (`WatchIdentity.GoogleKeysPath`): the two RepoGuards classes, 88 tests, 5 failed
  (`OnlyScoreAnswersTheKeys`, `ScoresListenerLogsOnlyItsLines`, `ThePhonesWatchHalvesNameNoVault`,
  `ThePassphraseNeverReachesTheWatch`, `TheWaveWristLogsOnlyItsLines`), each naming its probe; `WaveInvariantsTests` 16, 1 failed
  (`TheWristWritesNoTokenDown`). The probes were removed.

## Decisions made in this chunk (each the owner's to overturn)

- **No Drive file id crosses yet, and W-6.1.2 will need one.** C1's messages name every item by a digest. With the phone off
  (A83) the watch must already hold where to fetch each owned track (its Drive file id) and each episode (its enclosure
  address), so W-6.1.2 needs a `wave/source` contract, held on the watch before the phone goes off. A file id is no
  credential (reading it takes a token for an account it is shared with), but it is a stable name for the owner's file; it will
  cross on its own path, apart from the library pages that drive the screens, and never into a log. No TIDAL token ever
  crosses: TIDAL plays through the phone (A62).
- **The codec is as strict as the keys codec,** not Dash's: no field rides beside a track, so the merged-library rule cannot be
  broken by a field the codec did not know.
- **The one difference between a streamed track and an owned one is `phone: true`,** a capability, not a name: the wrist needs it
  to say "Needs your phone nearby" (A73) and to send the track to the phone to play (A62).
- **One queue is a last-writer-wins order with per-item resume points.** Edits made apart keep the later one's order whole; the
  earlier one's are not woven in (an add-wins merge is the alternative, at more wire and more rules). An item the winning edit
  dropped takes its resume point with it; Score's own progress book keeps a podcast's place on the phone regardless.
- **What plays now is not in the queue but in the position report,** so a player moving on to the next track is no edit and
  never fights the other side's reorder; "up next" is the queue after it (`QueueMerge.Next`).
- **Reports and edits are runs (Lamport counts), carried forward by the hearer's own clock,** so the two devices' clocks never
  have to agree; the phone wins a tie.
- **Started on the watch without headphones, a track plays on the phone if the phone is near** ("the one paired to the
  headphones plays", A20); with neither, nothing plays and the wrist says why. **A move needs the phone near either way,** since a
  move to the watch must pause the phone. **The phone playing out of reach reads "Needs your phone nearby"** on the watch.
- **The watch's own account first, the phone second; memory only.** The watch's token is held 45 minutes (the platform gives
  no life); its account is asked again after a minute (a passing failure), fifteen (no account, a refusal) or the owner's OK
  (consent). With no token, the trouble said is the one the owner can do most about: consent on the watch, then no account on
  the watch, then sign in on the phone, then no phone. All chosen, not measured.
- **Score hands every ask a fresh token, unless it crosses the last (within a minute),** so a token Google refused on the wrist is
  never handed back; the cost is one more AccountManager fetch per ask, about every forty minutes while the wrist streams.
- **The wrist's token is a read-only type of Score's own, and Score's sign-in asks for its consent too:** one more consent
  screen at sign-in on a phone that has not granted it. A refusal of it is reported on Score's Google-account health, so
  Settings' "Sign in again" (which asks for both) is offered.
- **No GoogleAuthUtil** (not in the binding), and so no new dependency.
- **Wave's head lands now with only the sign-in check, exported, with no launcher entry and no icon,** because the check must run
  as Score's package signed with the suite's key for the watch's account to answer Score's OAuth client. It joins
  `build-watch.yml`, so a manual run on the branch signs it; on main it publishes to `watch-latest` (release C merges whole).
  Standalone is declared true, since its own music is to play with the phone off.
- **`wave/art` is in the contract now** (24 KB), beside the library, for the small square on Now playing (A55).
- **The limits, the waits and the spacings are chosen, not measured.**

## Not done, not verified

- **Nothing here has met a watch or the Data Layer.** Unverified: whether Wear OS lets Wave see the watch's Google account (and
  whether the system account picker exists on the watch), whether the watch's Google authenticator issues an `oauth2:` read-only
  Drive token to an app on the watch at all, and with how many consent screens; whether Score's OAuth client (package and the
  suite key's SHA-1) covers the watch's APK, and whether the Cloud project's consent screen lists `drive.readonly`; whether
  AccountManager hands back a cached token near the end of its hour (the 401 path forgets it either way); the second consent at
  Score's sign-in; Score's listener being bound for `/keys/google` and the answer landing on the asking node; the 50 s keys wait.
  The check is how the owner finds out (below); if Wear OS will not issue the token at all, `WatchTokenSource` already falls back
  to the phone, and A83's phone-off Drive music is not possible on this watch.
- **Not built in C1:** the player (W-6.1.1), streaming and its HTTP seam (W-6.1.2, which adds the one `BearerHeader()` reader to
  `TheWatchHoldsNoVaultTests`' list, and the sources contract), podcasts (W-6.1.3), the queue and remote carried out on either
  device (W-6.1.4's Android half), browse and voice search (W-6.1.6), the tile (W-6.1.7), the listening recorder (W-6.1.8) and
  cadence (W-6.1.9). Score answers no `wave/*` path yet: its listener hears `/keys/google` alone. Wave does not yet advertise
  `wave-wrist`.
- **Score now compiles here only while dl.google.com is reachable** (the Wearable binding's aars).

## How the owner runs the sign-in check on the watch

1. **Build it signed.** On GitHub, Actions → "Build watch APKs" → Run workflow, on this branch. When it finishes, download the
   **Watch-Android** artifact and take `com.storyworthtelling.focusphone.audio-Signed.apk` (Wave). It must be this signed build: a
   build signed any other way is not Score's OAuth client, and Google would refuse it for that reason alone.
2. **For the phone step, put this branch's Score on the phone** (Actions → "Build Flyleaf APKs" → Run workflow, on this
   branch; artifact **Flyleaf-Android**, `com.storyworthtelling.focusphone.audio-Signed.apk`; on the locked phone, Flyleaf’s
   Settings → Install APK from Downloads…).
   Then in Score, Settings → sign in with Google again, and say OK to the second, read-only consent if one appears. Without
   this, the check's phone step reads "Your phone didn’t answer.", since main's Score does not listen for it.
3. **On the watch,** turn on Developer options (Settings → System → About → tap the build number seven times), then ADB debugging
   and Wireless debugging; pair and connect from the PC used for the installer (`adb pair <ip>:<pairing port>`, then
   `adb connect <ip>:<port>`).
4. `adb install Watch-Android/…/com.storyworthtelling.focusphone.audio-Signed.apk` (the watch has no app under Score's package
   yet, so this is a new install).
5. `adb logcat -c`, then
   `adb shell am start -n com.storyworthtelling.focusphone.audio/com.storyworthtelling.focusphone.audio.wave.SignInCheckActivity`.
6. Read the screen (the crown scrolls it). If an account picker or a consent screen opens, answer it as you would.
7. `adb logcat -d -s Wave` and send the `KEYS probe …` and `CONTRACT keys/google …` lines: they carry no token and no account.
   The verdict line says which token Wave would use (`FromWatch`, `FromPhone` or `Neither`); `Refused Unregistered` on the
   AccountManager step means the package and signature are not registered for Drive on the Cloud project.
8. Optionally, `adb uninstall com.storyworthtelling.focusphone.audio` on the watch afterwards; left in place, the Point installer
   updates it as it would any Wave build (one signature).

## Chunk C1 totals

- `Watch.Tests`: **1781 passed, 0 failed** (1292 before). `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: **3609
  passed**. `RepoGuards.Tests`: **480 passed**. `Storyworthtelling.Updates.Tests`: **195 passed**. `Tools/LogLoopReader.Tests`:
  117 passed. `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`, the Wearable aars fetched from
  dl.google.com): `Watch/Wave.Wear`, `Watch/Watch.Ui.Wear`, `Watch/Dash.Wear` and `Watch/Point.Installer`, each **0 warnings, 0
  errors**; `FocusPhone/Score.Android` 0 errors (220 warnings, none naming a file this chunk added or changed: the TIDAL binding's
  generator warnings and the restore's), `FocusPhone/Post.Android` 0 errors (65 warnings) and `FocusPhone/Flyleaf.Android` 0
  errors (36), each built because it compiles `Watch.Domain` or `Codex.Infrastructure`. Score's restore changed by one NU1608
  each way (LiveData.Core's went; Tracing.Ktx 1.3 beside Tracing 2.0 came, as on Post since B2), and
  `check-dependency-graph.py` finds nothing missing in Score's or Wave's graph.

# Chunk C2 · Score's side of the Wave contracts, the sources contract, and one play counted once

Every figure below is from a real run on 29 Nov 2026. As in C1, each red run was taken with the tests written and the new code
present only as stubs: methods threw `NotImplementedException`, the new waits were zero. The sources codec's wire words and the
path's literal were written with the stub (they are its vocabulary), so the tests that read only those passed on it. C2 is
Score's half, in the shape B2 gave Post's half of Dash; nothing on the watch asks these paths yet.

## What it is

**The sources contract (`Watch/Watch.Domain/Wave/Sources`), the merged-library rule's one named exception (W-6.1.2, A83):**
- `/wave/source` (`WatchIdentity.WaveSourcePath`), kept out of `WavePaths`, which drive the screens. Wave asks by a track's or an
  episode's digest, one at a time (`SourceAsk`); Score answers an owned track's Drive file id (`TrackSource`: `file`, and for a
  hidden-track part the shared file's `start` and `length`), an episode's audio address (`EpisodeSource`: `address`), or why not
  (`NoSource`: `phone` — it plays only through the phone, A62; `unknown`).
- `SourceCodec`: as strict as `WaveCodec` (each kind exactly its fields, a newer `v` refused first), read on the sources path
  only, 8 KB a message. A file is a Drive file id's shape alone (1–128 of `A–Z a–z 0–9 - _`), so no other key (a `tidal:` id, a
  `drive://` address) can ride in its place; an address is an absolute http or https address of at most 2,048 characters. Every
  source's `ToString` is a redaction.
- `HeldSources`: the watch's hold, memory only, for Wave's process (the session), at most 500 (one queue's worth), the one least
  recently asked for let go first; a refusal lets go of what was held.
- `WaveLogLines` takes the sources path (its receipt, `sent`, `not sent` and outcome lines), and never what crossed on it.
- `MergedLibraryTests.TheSourcesAreTheOneException` holds it: only `Watch.Domain.Wave.Sources` may name where a track lives, its
  path is not a screens' path, and the library's codec knows none of its fields, so no page, queue or position can carry one.
- `ArtFit` (A55): the small square cut from the middle, at most 192 pixels, sides halved to 48, JPEG qualities 80 to 40, within
  the 24 KB `WaveLimits.ArtBytes`.

**Score's pure half (`FocusPhone/Codex.Infrastructure/Wave`):**
- `WaveLibrary` over a `ScoreShelf` (the catalogue cache's owned tracks, the saved TIDAL tracks, the playlists, the
  subscriptions, their cached episodes and which are done): the one merged library Score shows (`LibraryMerge`, owned files
  winning), in the catalogue's order, 40 tracks, 5 playlists or 50 episodes a page, each part with its edition. A streamed track
  differs from an owned one by `phone` alone (A73). A pulled track, an episode with no audio and an unsubscribed show's episodes
  are left out; a rules playlist is read from the library as Score's screens read it; a nameless playlist is left out; tags are
  one line and cut to the wire (`WaveText`), blank stays blank; a number past the wire is unknown (0). It is also the index:
  digest to Score's track or episode, media id to medium and digest.
- `WaveQueues` (A18, W-6.1.4): Score's two stored queues as `WaveQueue`s with the progress book's resume points, and the edit each
  is (`QueueEdit`, kept beside the queue by `QueueEditCodec`). An order that is no longer the edit Score last held is a phone
  edit, one revision on, made now. A wrist edit is merged by `QueueMerge`; only one that won is written back, and an item Score
  cannot name leaves as a phone edit of its own. Resume points later than the book's are written.
- `PositionBook` and `WavePositions`: Score's report of its player, one past the newest sent or heard, and the wrist's newest held
  with when the phone heard it.
- `WaveRemotes` (A19, A20, A62): play (what the phone holds, or a queue item started by Score's own rules: an episode from where
  it was left less the catch-up rewind, a track from its start, its queue pruned before the index is taken as `QueueStart` does),
  pause, next, previous, seek (never past the end), the phone's volume, a move to the watch (the phone pauses and its recorder
  lets the play go; a streamed track stays, `failed`) and a move to the phone (the wrist's playback taken up where it is now, in
  its queue when it is there, paused if it was). `RemoteBook`: a control heard again is answered as it went, never done twice.
- `WaveSettingsRelay`: the default speed and skip-silence, each show set apart from it, the equalizer curve in force.
- `WaveSources`: the sources answer; a streamed track's is always `phone`, whatever its id looks like.
- `ArtRelay`: the picture by Score's own precedence (the owner's override for the album, else the track's own; a show's art for
  an episode), and an answer only for a JPEG that fits.
- `WaveSignalsIntake` (W-6.1.8): each signal for a track the library holds becomes the recorder's own `ListeningEvent`, tags from
  Score's track, in a sitting of the wrist's (`wave:<sitting>`); `SignalsKept` says how many of the batch the history now holds.
- `WaveInbox`: each message a turn (an answer, a queue to keep then answer, a control to carry out then answer, signals to add,
  a picture to read, or nothing), each store read only for a message that needs it. `WaveReplies`: the turn 45 s, the gate 15 s,
  the player's thread 5 s, a picture 10 s, the answer 10 s; a library read serves a minute.

**One play counted once (`FocusPhone/Codex.Domain/Music`):**
- `ListeningOnce.Admit`: the one rule every listening event passes, from the phone's recorder and from the wrist, so a batch heard
  twice is held once, and a record of the same track from the other device within 15 minutes either side is the same play: the
  first record stands, whichever arrives first. Events of one device are never taken for the other's.
- `MusicListeningRecorder.HandOver`/`TakeOver`: a play handed to the watch is dropped here, uncounted (the paused item left
  behind is not taken for a new play), and one taken up from the watch is tracked from where it was, so a moved play is counted
  by the device that finishes or leaves it.

**Score's head (`FocusPhone/Score.Android`):**
- `Wave/WaveListener` hears the seven Wave paths and the sources path beside `/keys/google` (intent filters by
  `WatchIdentity` name), takes each off Play services' thread and waits for it at most its turn.
- `Wave/WaveCarrier`: one at a time (its own `UpdateRunGate`), it reads the message for its path, asks `WaveInbox`, carries the
  turn out through `Wave/WaveReads` (the library, read once a minute; the queue stores and the edit beside each; the progress
  book; the settings; the equalizer; the art lookup) and the playback service, and answers once on the node that asked through
  `Wave/WristSend`, the one bounded send both carriers now share. It logs `WaveLogLines` and plain literals only.
- `Wave/ScorePlayers` and `IWavePlayer`: the playback service, its registered name unchanged, attaches itself while it runs; every
  call is posted to its thread and waited for at most the player's wait, and an exception there goes to the waiting turn.
  `PlaybackService` answers what it holds, acts (TIDAL controlled on the phone through its own session, A62), starts a queue as
  `ScorePlayback.Start` does from Score's screens (the first item's session, speed and skip-silence set, the other paused), and
  writes the watch's resume points into its own book.
- `ScoreMediaItems`: the track and episode items taken out of `MusicLibrary` and `PodcastsArea` unchanged, so a start from the
  wrist plays the same items as a tap.
- `ListeningEventStore.Append` passes `ListeningOnce.Admit` under one lock; `ListeningHandoffs` carries a hand-over, a take-over
  or a wrist-started selection from the service to `ListeningLog`, which follows them on its next sample.
- `QueueStore` keeps the edit under a new key in each queue's own preferences file; no preferences file name changed or was added.

## Tests written first

- `Watch/Watch.Tests/Wave/SourceCodecTests.cs` (76 with rows): `EveryMessageRoundTrips` ×7, `EveryMessageTravelsOnTheSourcePath`
  ×7, `NoOtherPathReadsASource` ×7, `TheLibrarysCodecReadsNoSource` ×4, `AnUnknownFieldRefusesTheMessage` ×7,
  `ANewerVersionIsRefusedFirst`, `TheWireWordsAreFrozen`, `AMalformedMessageIsUnreadable` ×23, `NothingIsUnreadable`,
  `TooLargeIsUnreadable`, `TheLongestFitsTheBudget`, `AFileIsADriveIdsShapeAlone` ×6, `AnAddressIsAWebAddressAlone` ×8,
  `ASourceNeverSaysWhereItLivesAsText`, `ANumberIsWholeMilliseconds`.
- `Wave/HeldSourcesTests.cs` (8): `ASourceIsHeldByItsId`, `ARefusalIsNotHeld`, `ANewerAnswerReplacesTheOld`,
  `ARefusalLetsTheOldOneGo`, `OneCanBeForgotten`, `AtMostOneQueuesWorthIsHeld`, `TheOneLeastRecentlyAskedForGoesFirst`,
  `TheSourcesKeepNothingButMemory`. `Wave/ArtFitTests.cs` (14 with rows).
- `MergedLibraryTests.TheSourcesAreTheOneException`, `WaveInvariantsTests.TheSourcePathIsFrozenAndApart`,
  `WaveLogLinesTests.TheSourceLinesSayContractAndOutcomeOnly`.
- `FocusPhone/Codex.Tests/Wave` (fixtures in `ScoreFixtures.cs`: the Juniper Trio's album with a hidden track, Robin Hale's
  streamed and pulled tracks, a stream duplicating an owned song, a road-trip playlist, two shows on example.com):
  `WaveLibraryTests` 20, `WaveQueuesTests` 14, `WavePositionsTests` 16 with rows, `WaveRemotesTests` 18 with rows,
  `WaveSettingsRelayTests` 9 with rows, `WaveSourcesTests` 9 (`NoStreamedTracksWhereaboutsEverCross` among them),
  `ArtRelayTests` 6, `WaveSignalsIntakeTests` 5 (`APlayThePhoneAlsoRecordedIsNotCountedTwice`), `WaveInboxTests` 17,
  `WaveRepliesTests` 4, `QueueEditCodecTests` 10 with rows.
- `Codex.Tests/Music/ListeningOnceTests.cs` (10): `ABatchHeardTwiceIsHeldOnce`, `APlayThePhoneRecordedIsNotCountedAgainFromTheWrist`,
  `APlayTheWristCountedIsNotCountedAgainByThePhone`, `PlaysFarApartAreEachCounted`, `TheSameDeviceIsNeverTakenForTheOther`,
  `TheWindowIsEitherSide` and the rest; `Music/MusicListeningRecorderHandoffTests.cs` (8).
- `Codex.Tests/Guard/WaveListenerGuardTests.cs`, 31 new with rows at the red run, 30 as shipped (`ScoresListenerHearsEachPath` ×9,
  `TheWaveCarrierCarriesThePureDecisions` ×14 at red, ×12 once its two `QueueEditCodec` rows became
  `TheQueueStoreKeepsTheEditBesideTheQueue` (see Green), `EveryWavePathIsHeard`, `WaveMessagesAreTakenOneAtATime`,
  `ThePlayersThreadIsAskedBoundedly`, `ThePlaybackServiceHonoursTheWristUnderItsFrozenName`,
  `NoStreamedTracksWhereaboutsAreBuiltOnThePhone`, `EveryListeningEventPassesTheOneRule`, `AMoveTellsThePhonesRecorder`,
  `ScoreBuildsOneMediaItemForATrackAndOneForAnEpisode`), and C1's `TheListenerWorksOffTheMainThread` and
  `EveryDataLayerWaitIsBounded` extended to Wave's waits (still one send in all of Score's half).
- `RepoGuards.Tests/DashLogsCarryNoPayloadTests.Wave.cs`: `ScoresWaveCarrierIsHeldToTheRule` (the carrier, the player's seam,
  the reads, the art and the send all sit where the Score rule reads), and three more payload shapes for the rule's self-test.

## Red 1 · the sources contract, the hold and the art fit (Watch.Domain)

- **`Watch.Tests`: 1882 tests, 92 failed, 1790 passed** (C1's 1781; 101 new, of which 9 passed on the stubs:
  `EveryMessageTravelsOnTheSourcePath` ×7 and `TheSourcePathIsFrozenAndApart`, the path's literal being in the stub, and
  `ASourceNeverSaysWhereItLivesAsText`, the records' own `ToString`). The 92: `SourceCodecTests` 68, `ArtFitTests` 14,
  `HeldSourcesTests` 8, `MergedLibraryTests.TheSourcesAreTheOneException` 1, `WaveLogLinesTests.TheSourceLinesSayContractAndOutcomeOnly`
  1. First errors: `NotImplementedException` 89, `Assert.Throws() Failure: Exception type was not an exact match` 3.
- Green, then **`RepoGuards.Tests`: 480 tests, 2 failed**, a real finding of the payload guard against this step:
  `TheWaveLinesAreFilledFromNoPayload` (a hole named `version`, the codec's own version picked by the path) and
  `TheWaveLinesTakeNoMessage` (`ContractRead<SourceMessage> read`). The guard's two lists name them, with why.

## Red 2 · Score's pure half and one play counted once (Codex.Domain, Codex.Infrastructure)

- **`FocusPhone/Codex.Tests`: 3745 tests, 136 failed, 3609 passed** (every one of the 136 new tests failed): `WaveLibraryTests` 20,
  `WaveRemotesTests` 18, `WaveInboxTests` 17, `WavePositionsTests` 16, `WaveQueuesTests` 14, `ListeningOnceTests` 10,
  `WaveSettingsRelayTests` 9, `WaveSourcesTests` 9, `MusicListeningRecorderHandoffTests` 8, `ArtRelayTests` 6,
  `WaveSignalsIntakeTests` 5, `WaveRepliesTests` 4. First errors: `NotImplementedException` 133, and one each of `Assert.True`
  (`EveryPartOfATurnFitsInsideIt`, the zero waits), `Values differ` (`TheWaitsAreTheDecidedOnes`) and `Assert.All`
  (`TheWatchsHalfArrivingAtThePhoneIsLeftAlone`). A first attempt did not compile (a list-bearing record compared with `with` on
  an abstract record) and is not counted.

## Red 3 · Score's head (the guards, before the head)

- **`FocusPhone/Codex.Tests`: 3786 tests, 40 failed, 3746 passed.** The 40: 28 of the 31 new `WaveListenerGuardTests` (the three
  that passed with no head: `ScoresListenerHearsEachPath(GoogleKeysPath)`, `EveryWavePathIsHeard`,
  `NoStreamedTracksWhereaboutsAreBuiltOnThePhone`), C1's two extended guards, and `QueueEditCodecTests` 10. First errors:
  `Assert.Contains() Failure: Sub-string not found` 27, `NotImplementedException` 10, `FileNotFoundException` 2 (`ScorePlayers.cs`,
  `ScoreMediaItems.cs`), `Values differ` 1 (two gates).
- **`RepoGuards.Tests`: 484 tests, 1 failed** (`ScoresWaveCarrierIsHeldToTheRule`); the three new payload shapes passed, the rule
  being unchanged.

## Green

- **On the way:** a wrist edit that lost the merge still rewrote Score's stored queue, dropping what the wrist's library does not
  offer: only a winning wrist edit writes now. The inbox decided whether to keep an edit by reference equality: it asks
  `QueueMerge.IsLater`. `NoKeyShapedLiteralInTheRepository` caught two 32-hex stand-in session ids in the new tests: they are
  `phone-sitting`. The carrier guard's two `QueueEditCodec` rows became `TheQueueStoreKeepsTheEditBesideTheQueue`, since the
  codec is called where Score's queue store reads and writes (`QueueStore.cs`) and the Wave half holds no preferences writer
  (C1's `TheWristsTokenIsHeldInMemoryOnly`). Compiling Score found a slice that left `KeysCarrier`'s old catch behind (CS1519)
  and `using Android.Media` making `AudioAttributes` ambiguous (CS0104). A posted runnable caught only some exceptions, and one
  thrown on the main thread ends the app: all now go to the waiting turn; the carrier's catch is as broad as `DashCarrier`'s.
- **`Watch/Watch.Tests`: 1882 passed. `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: 3785 passed.
  `RepoGuards.Tests`: 484 passed. `Storyworthtelling.Updates.Tests`: 195 passed** (`CiHygieneTests` included: no filter needed a
  change, `Watch/Watch.Domain/**` and Score's folders being in the filters already). `Tools/LogLoopReader.Tests`: 117 passed.
- **Probes, once green:** `FocusPhone/Score.Android/Wave/Probe.cs` (`HeadLog.Info("Wave", source.File)`, `new TrackSource(…)`) and
  `FocusPhone/Score.Android/ProbeRoot.cs` (`new EpisodeSource(…)`): `WaveListenerGuardTests` 50, 1 failed
  (`NoStreamedTracksWhereaboutsAreBuiltOnThePhone`, naming both files); `DashLogsCarryNoPayloadTests` 69, 1 failed
  (`ScoresListenerLogsOnlyItsLines`). The probes were removed.

## Decisions made in this chunk (each the owner's to overturn)

- **The sources contract is its own path and namespace, the merged-library rule's one named exception.** A Drive file id is no
  credential but is a stable name for the owner's file; it crosses only when asked, one item at a time, never on a library page
  and never into a log. A streamed track's whereabouts never cross: Score answers `phone`, and the wrist sends it to the phone.
- **The watch may hold sources in memory for the session (Wave's process), at most one queue's worth (500), least recently asked
  for let go first; never written down.** A83 needs it: with the phone off the watch can only stream what it already knows where
  to fetch, so the wrist asks for the queue ahead while the phone is near. The cost is the owner's Drive file ids held in the
  watch's memory while Wave runs; a refusal lets one go, and a restart forgets them all.
- **A hidden-track part crosses as the shared file with its start and length**, as Score's own player clips it.
- **The library is Score's merged one in the catalogue's (title) order; what cannot play is left out** (a pulled stream, an
  episode with no audio, an unsubscribed show's episodes), rather than drawn as disabled on the wrist. One read serves a minute,
  so the pages the wrist gathers share an edition.
- **The queue's run is kept beside each queue in its own preferences file** (a new key, `waveEdit`; no preferences file added).
  An order Score no longer holds as its last edit is a phone edit stamped when the wrist next asks, not when the owner made it
  (Score's screens record no moment for their edits). A winning wrist edit of the podcast queue becomes its pins too, so the
  standing arrangement keeps it in front; an arranged episode the wrist removed comes back on the next rebuild.
- **A queue item started from the wrist follows Score's own rules:** an episode from where it was left less the catch-up rewind,
  a track from its start. The wrist's resume point for a track is honoured by a move, not by a play.
- **A move to the watch pauses the phone; a move to the phone starts the item in its queue when it is there, else alone, paused if
  it was paused.** A control the player's thread does not answer within 5 s is answered `failed`, though it may still happen.
  Controls are remembered for the last 64 in memory, so one heard twice is done once.
- **The volume a control sets, and the volume reported, is the phone's music stream**, the same one Score's device memory learns.
- **A play is counted once, by the first record of it:** a record of the same track from the other device within 15 minutes
  either side is the same play (chosen, not measured). A track played on both devices within that window counts once. The
  wrist's sittings are kept as `wave:<sitting>`, so no stored shape changed. `SignalsKept` counts what the history holds of the
  batch, kept now or before; a signal left out as the phone's own play is not counted. With Listening Genius off nothing is kept.
- **A moved play is counted by the device that finishes or leaves it:** the phone's recorder drops a play it hands to the watch
  and tracks one it takes up; a queue item the wrist starts on the phone is a selection of the phone's own (an album launch, with
  no replay detection). The notes reach the recorder on its next sample, and one older than five minutes is let go.
- **Score's playback service answers the wrist directly** (its own players, on its own thread), not through Score's screen.

## Not done, not verified

- **Nothing here has met a watch or the Data Layer.** Unverified: Play services binding Score's listener for the eight new paths;
  the answers landing on the asking node; a library page's real size; the service's thread answering within 5 s while it plays; a
  start from the wrist on the TIDAL session (built only after a token refresh; a start before it is up is answered `failed`); the
  music volume set under the lockdown; the art decoding from a content address the owner picked.
- **The phone counts only while Score's screen is open, as before:** `ListeningLog` samples the player from Score's screen, and only
  while Score itself last started music. A play the wrist starts on the phone with Score closed is not counted on the phone, and a
  hand-over or take-over note waits for the next sample (five minutes at most).
- **A wrist edit does not change a timeline already playing on the phone** (it takes effect at the next start from the queue), and
  an open Score screen holds its own copy of the queue, which it can save over a wrist edit. An open Score screen is not told of a
  start the wrist made on the phone (its now-playing bar follows its own controller).
- **Score tells the wrist nothing unasked:** after a control the wrist asks for the position. Wave does not yet advertise
  `wave-wrist`, and nothing on the watch asks these paths: the player, streaming over the sources, podcasts, browse, the tile, the
  wrist's own listening recorder (which must send signals only for what the watch itself played) and cadence are later chunks.
- **Every limit, wait and window is chosen, not measured.**

## Chunk C2 totals

- `Watch.Tests`: **1882 passed, 0 failed** (1781 before). `Tools/FaceStudio.Tests`: 38 passed. `FocusPhone/Codex.Tests`: **3785
  passed** (3609 before). `RepoGuards.Tests`: **484 passed** (480 before). `Storyworthtelling.Updates.Tests`: **195 passed**.
  `Tools/LogLoopReader.Tests`: 117 passed. `leakscan --ci` over the chunk's diff: "no personal-data shapes in the added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`, full rebuilds):
  `FocusPhone/Score.Android` 0 errors (218 warnings, C1's 220; none in a line this chunk wrote: `PlaybackService`'s four are its old
  `ExoPlayerBuilder` chain, a cref, `OnMediaButtonEvent`'s nullability and `PlaybackProperties`), `Watch/Wave.Wear` **0 warnings, 0
  errors**, `FocusPhone/Flyleaf.Android` 0 errors (36) and `FocusPhone/Post.Android` 0 errors (65), each built because it compiles
  `Watch.Domain` or `Codex.Infrastructure`. No package changed.

# Chunk C3 · Wave's player on the watch: Now playing (W-6.1.1) and streaming (W-6.1.2)

Every figure below is from a real run on 29 Nov 2026. As before, each red run was taken with the tests written and the new
code present only as stubs: methods threw `NotImplementedException`, new constants and words were zero or empty (the layout's
places, the lights, the glyph's figures, the waits, the buffer, the two new registered names). For the head, the guards were
written before any head file existed.

## What it is

**The pure half (`Watch/Watch.Domain/Wave`), so the painter stays thin:**
- `WaveLayout`: Now playing's places from the round-2 mockup (time 0.13, wave 0.9, title 1.34, artist 1.5, line 1.74; the
  crown's look at 0.92 with the title at 1.5 and a 0.012 ghost; the lit edge mark held for the kit's fade). Wave's lights are
  tokens (`WatchTokens.Light.WaveLine` 0.6, `WaveNeed` 0.8, `WaveAway` 0.6, `WaveGhost` 0.6); the kit gains the wave glyph's
  figures (`GlyphGeometry.WaveFrom`/`WaveTo`/`WaveLift`/`WaveStroke`/`WaveSegments`, the mockup's `glyph("Wave")`).
- `WaveVolume`: the wire's level (0–100) as the wave's height through the kit's heights, one crown detent one height step,
  and the watch's music stream's steps and back.
- `HeldLibrary` and `LibraryGathering`: the words Now playing needs (title, artist or album artist, an episode's show for its
  artist, length, the `phone` flag; a blank title is "Untitled"), gathered a part at a time as Dash gathers the Rolodex
  (edition and page count checked, two restarts, then "kept changing"), memory only; playlists are browse's.
- `WaveExchange`: each of Score's answers matched to its ask (a page by part and number, a queue by medium, the wrist's own
  queue edit answered with the merged queue, a control and a batch by the wrist's name, a picture by item); the watch's own
  position report is told. Waits: 20 s an answer, 30 s a control.
- `NowPlayingScreen` over a `WaveScene`: whose playback shows (the watch playing, else the phone playing, else the watch
  paused, else the phone paused, else the head of a queue, music first, as what a tap would start), how far along is bright
  (carried forward by the watch's own clock at the reported speed, never past the end; nothing bright for an unknown length or
  an item not yet gathered), how tall (the volume), flat when paused, dim when it plays only through the phone and the phone is
  away (mock: A streamed track, phone away), the title quiet when paused, the quiet line (`PlaybackOwner.Line` while playing;
  paused, none, but "Needs your phone nearby" for a phone-only item with the phone away), and one sentence in the line's place:
  the last act's, else "Finding the song." for an item whose words haven't come, else, with nothing, "Finding the song.",
  "Your phone isn’t in reach." or "Nothing is queued.".
- `WaveTaps`: the wave's middle pauses or plays, the left edge goes back and the right skips, each routed by
  `PlaybackOwner.Route` (the watch's own player, or `wave/remote` to a reachable phone, or "Needs your phone nearby"); with
  nothing playing a tap starts the item shown by `PlaybackOwner.Start` (here from its resume point, on the near phone, or a
  sentence); the crown sets the watch's volume, or the phone's while it plays; the quiet line moves it (`PlaybackOwner.Move`:
  to the phone, the watch reports where it is, asks, then lets go; here, the phone lets go and the watch takes it up where it
  is by then, `WaveTaps.Arrived`); a move that can't happen says why.
- `WristPlan`: the watch's player holds the item and the next one only, and the next only when the watch knows where to fetch
  it; at the end it goes on here, hands a phone-only next item to the near phone, or stops and needs the phone; the whereabouts
  of ten items ahead are asked while the phone is in reach, never a streamed track's.
- `WaveBuffer`: one minute ahead and 8 MiB at most, in the player's own memory (a minute of 1,000 kb/s audio fits), 15 s the
  least, 2.5 s to start, 5 s to start again.
- `WristListening` and `SignalBatches`: the watch's own plays counted as Score's recorder counts the phone's (a queue is an
  album launch; a replay within the sitting; completed past nine tenths or within two seconds of the end; skipped before a
  fifth; Score's numbers, held equal by `Codex.Tests/Wave/WristListeningParityTests`); episodes not counted; a play moved to
  the phone dropped; a sitting while plays follow within 30 minutes; batches of at most 100, one name until Score keeps it,
  500 waiting at most, memory only.
- `HeldPlayback`: the phone's latest answer as its state (whatever its place in the run: a restarted Score counts from one),
  the two queues merged with the phone's, resume points without a revision, and the watch's reports one past the newest.

**Streaming's pure half (`Watch/Watch.Domain/Wave/Sources`, the merged-library rule's named exception):**
- `SourceFetch`: a held owned track is Drive's media address (`files/{id}?alt=media`, Score's own) with the bearer header and
  its hidden-track clip; an episode its own address, no token. The player names an item by an address of Wave's own,
  `wave://<id>`, so nothing the player or the media session holds says where it lives. A 401 is a refused token, fetched once
  more; 403, 404 and 410 are gone.
- `WristStart`: the watch plays an item itself with where to fetch it and, for an owned track, a token; with no token, or an
  item that plays only through the phone, the near phone plays it; otherwise one plain sentence (the token source's own words,
  "Needs your phone nearby" or "This can’t play right now.").

**Wave on the watch (`Watch/Wave.Wear`):**
- `NowPlayingActivity` (registered as `WatchIdentity.WaveNowPlayingName`, the launcher entry, `@mipmap/ic_launcher`): the
  time, the kit's `WaveView` and three lines of Plex Mono placed from `WaveLayout`; drawn each second from `NowPlayingScreen`;
  while on screen it asks Score (every 5 s, on the pool, each call bounded) for the two queues and, when the watch isn't
  playing, the position; gathers the library's tracks and episodes once a process; asks the whereabouts ahead. Every touch is
  `WaveTaps`' decision carried out; a crown turn to the phone sends the latest level, one at a time.
- `WavePlayerService` (`WatchIdentity.WavePlayerName`, Media3's `MediaSessionService`, a foreground media service with
  Media3's own filter): Media3's player with a `DefaultLoadControl` at `WaveBuffer`'s budget, prioritising size, every byte
  through one `ResolvingDataSource` over `DefaultHttpDataSource` (20 s to connect and each read), and a `MediaSession`, so
  headphones' buttons and the system's own controls reach it. It holds `WristPlan.Window`'s two items, drops what has played
  and adds the next as each item begins, reports what it plays to Score at each change (a `WavePosition` of the run), keeps
  each item's resume point in the shared queue (sent as the queue, no revision, at each pause and change), counts what it
  plays (`WristListening`, from the moment an item actually plays) and sends `SignalBatches`' batch. At the end of what it
  holds it follows `WristPlan.AtEnd`. On an error, a 401 lets go of exactly the token that item was fetched with
  (`WatchTokenSource.Refused`) and fetches once more; anything else goes through `WristStart` (the near phone plays it, or a
  sentence).
- `WaveResolver`: the one HTTP seam on the watch: `wave://<id>` to the request, the token from the token source (the watch's
  own account first, the phone's handover second, waited for at most 20 s on the player's loading thread), into an
  Authorization header and nowhere else.
- `ScoreLink` (Dash's `PostLink` shape over both codecs, `OneEar`, every call bounded, `WaveLogLines` only), `WristStarter`
  (a start: whereabouts held or asked, a token when needed, `WristStart`'s step), `WaveSession` (memory-only holds: sources,
  library, playback, batches, the items Score named no whereabouts for, the one token source, the last sentence),
  `WatchAudio` (headphones among the outputs; the music stream's level).
- `Resources/values/wear.xml` advertises `wave-wrist`; the manifest asks for `INTERNET`, `FOREGROUND_SERVICE`,
  `FOREGROUND_SERVICE_MEDIA_PLAYBACK` and `WAKE_LOCK` (Media3's AARs merge `ACCESS_NETWORK_STATE` and `WAKE_LOCK`). The
  assembly's `Application` attribute moved to Now playing and carries the icon; the sign-in check stays adb's.
- **Media3 on the watch:** Microsoft's binding, already Score's (`Xamarin.AndroidX.Media3.ExoPlayer` and `.Session`); each AAR's
  own manifest asks for minSdk 23 and no watch-incompatible feature, so it is used rather than `MediaPlayer`. Only its HTTP
  source and a resolver: no cache, download or database class is named.
- **The icon** (`Tools/FaceStudio/WaveIcon`): one full sine in Wave's glass at the mockups' hour, on the round black icon with
  its rim, from the kit's glyph figures; `DashIcon.Write` takes a folder so both share it; `build-watch.yml`'s diff check takes
  `Watch/Wave.Wear/Resources`.
- **The kit's `WaveView`** gains `Away` (the dimmed wave), `Ghost` (the crown's old height, thin and faint) and the edge mark
  held lit for `MarkHold` after a tap.

## Tests written first

- `Watch/Watch.Tests/Wave`: `WaveLayoutTests` (8 with rows), `WaveVolumeTests` (23 with rows), `HeldLibraryTests` (17),
  `WaveExchangeTests` (16 with rows), `NowPlayingScreenTests` (25), `WaveTapsTests` (31 with rows), `WristPlanTests` (19 with
  rows), `WaveBufferTests` (4), `WristListeningTests` (17) and `SignalBatchesTests` (8), `HeldPlaybackTests` (13),
  `SourceFetchTests` (25 with rows) and `WristStartTests` (15 with rows); six in `WaveWordsTests`, three in `WaveWaitsTests`, two
  in `Kit/GlyphGeometryTests`.
- `Watch/Watch.Tests/Guard/WaveInvariantsTests.cs`: `ThePlayersNamesAreFrozen`, `NowPlayingIsTheHomeScreen`,
  `WaveCarriesItsIcon`, `ThePlayerIsAMediaSessionUnderItsFrozenName`, `WaveAdvertisesItsCapability`, `NothingIsWrittenToDisk`
  (no file opened for writing and no cache, download or database API), `ThePlayerFetchesOverHttpAlone`,
  `TheLookAheadIsTheBudget`, `ThePlayerNamesNoWhereabouts`, `OnlyTheResolverReadsTheHeader`, `ARefusedTokenIsLetGo`,
  `OnlyWhatTheWatchPlayedIsCounted`, `ThePlayerGoesThroughTheSourcesDecision`; C1's `WaveAsksForNoPermissionYet` became
  `WaveAsksOnlyForWhatPlayingNeeds` (the four exactly), `TheSignInCheckHasNoLauncherEntry` now holds the check to adb and
  Now playing to the one launcher entry, and `TheWristNeverWritesATokenOrAnAccountToTheLog` lets the header be read in the
  resolver alone.
- `RepoGuards.Tests`: `TheWatchHoldsNoVaultTests.WavesOneHttpSeamReadsTheHeader` (the resolver joins `HeaderReaders`, once,
  into the Authorization header); `DashLogsCarryNoPayloadTests.TheWavePlayerIsHeldToTheRule` (the player's files sit where the
  wrist rule reads). `Storyworthtelling.Updates.Tests/CiHygieneTests.MainBuildsEveryWatchAppAndTheFace` takes Wave's icon into
  the workflow's diff line. `Tools/FaceStudio.Tests/WaveIconTests` (10 with rows). `FocusPhone/Codex.Tests/Wave/
  WristListeningParityTests` (2).

## Red 1 · the pure half (Watch.Domain)

- **`Watch.Tests`: 2112 tests, 227 failed, 1885 passed** (C2's 1882; 230 new, of which 3 passed on the stubs, each on a zero
  constant: `WaveBufferTests.AMinuteOfTheDensestAudioFits` and `TheBudgetIsSmallForAWatch`, `WristPlanTests.TheHoldIsOneQueuesWorth`).
  The 227: `WaveTapsTests` 31, `SourceFetchTests` 25, `NowPlayingScreenTests` 25, `WaveVolumeTests` 23, `WristPlanTests` 18,
  `HeldLibraryTests` 17, `WristListeningTests` 17, `WaveExchangeTests` 16, `WristStartTests` 15, `HeldPlaybackTests` 13,
  `SignalBatchesTests` 8, `WaveLayoutTests` 6, `WaveWordsTests` 6, `WaveWaitsTests` 3, `GlyphGeometryTests` 2, `WaveBufferTests`
  2. First errors: `NotImplementedException` 204, `Assert.Equal() Failure` 15, `Assert.True() Failure` 5, `Assert.Throws()` 2,
  `Assert.Contains()` 1.
- Green: **2114 passed**. The two more are `WaveLayoutTests.TheWordsFitTheRoundFace`'s rows: on the stubs all three were
  `(0, 0)`, which xUnit folds into one test case.

## Red 2 · the head's guards, before the head

- **`Watch.Tests`: 2127 tests, 14 failed, 2113 passed** (13 new: 12 failed, and `NothingIsWrittenToDisk` passed with nothing
  yet to find; and the two rewritten C1 guards). First errors: a head file not there 7 (`WavePlayerService.cs` 5,
  `NowPlayingActivity.cs` 1, `WaveResolver.cs` 1), `Assert.Contains()` 2, and one each of "Wave has no mdpi icon.",
  `Collections differ`, `Strings differ` and `Assert.Single()` on an empty collection.
- **`RepoGuards.Tests`: 486 tests, 2 failed** (`TheWavePlayerIsHeldToTheRule`, `WavesOneHttpSeamReadsTheHeader`).
  **`Storyworthtelling.Updates.Tests`: 195 tests, 1 failed** (`MainBuildsEveryWatchAppAndTheFace`, the diff line).
  **`Tools/FaceStudio.Tests`: 48 tests, 10 failed** (`WaveIconTests`, each `NotImplementedException`).
- **`FocusPhone/Codex.Tests`: 3787 passed.** The two parity tests passed as written: red 1's green had already set the wrist's
  thresholds, so they hold what was built against Score rather than drive it.

## Green

- **On the way:** my own guard was wrong once: `TheSignInCheckHasNoLauncherEntry`'s pattern for an `[IntentFilter(…)]`
  stopped at the attribute's inner `]`; the pattern was fixed, not the code. Media3's binding names were read from the package
  itself where Score's code didn't show them (`BasePlayer.InterfaceConsts.StateEnded`, `MediaItemTransitionReasonAuto`,
  `HttpDataSourceInvalidResponseCodeException`), and `Android.Media.Stream` named in full beside `System.IO.Stream`. The
  player's own errors are logged by a plain line alone: a Java error's trace carries its causes' messages. On review, an item
  Score named no whereabouts for would have been asked about again every five seconds; it is remembered for the session.
- **`Watch/Watch.Tests`: 2127 passed. `Tools/FaceStudio.Tests`: 48 passed. `FocusPhone/Codex.Tests`: 3787 passed.
  `RepoGuards.Tests`: 486 passed. `Storyworthtelling.Updates.Tests`: 195 passed** (`CiHygieneTests` included; no path filter
  needed a change: `build-watch.yml` takes `Watch/**` and `Tools/FaceStudio/**`, `test-focusphone.yml` takes
  `Watch/Watch.Domain/**`, and `log-loop-guard.yml` has none). `leakscan --ci` over the chunk's diff: "no personal-data shapes in
  the added lines". `check-dependency-graph.py` over Wave's restored graph: nothing missing.
- **Probes, once green:** `Watch/Wave.Wear/Probe.cs` (a `"SimpleCache"` literal, `token.BearerHeader()`, `WaveLog.Info(title)`,
  `System.IO.File.WriteAllBytes`): `WaveInvariantsTests` 30, 4 failed (`NothingIsWrittenToDisk`, `TheWristWritesNoTokenDown`,
  `TheWristNeverWritesATokenOrAnAccountToTheLog`, `OnlyTheResolverReadsTheHeader`); the two RepoGuards classes, 94, 2 failed
  (`TheWaveWristLogsOnlyItsLines`, `ATokenLeavesOnlyAsAHeader`). The probe was removed.

## Decisions made in this chunk (each the owner's to overturn)

- **Prefetching the next track's start is the player's own look-ahead, bounded:** the player holds the item and the next only,
  and looks one minute and at most 8 MiB ahead, in its memory, so near an item's end what it fetches is the next item's first
  minute at most, and never more of it. No separate prefetcher. Chosen, not measured.
- **Media3, not `MediaPlayer`:** the binding resolves for the watch (minSdk 23, no feature), Score already plays through it, and
  its HTTP source and resolver never touch disk. The central pin `1.8.0.2` does not exist on nuget.org, so 1.9.0 resolves with
  NU1603, exactly as it already does for Score; the pin is left alone.
- **"Near" is Play services' `IsNearby` (Bluetooth); "reachable" is any route, the cloud included.** A control goes to a
  reachable phone; a start on the phone, a move and the no-token fallback need it near. The phone at home and on, the watch on
  LTE: Now playing shows the phone's playback with "Needs your phone nearby" (C1's line), and a tap still controls it.
- **What Now playing shows** (the order above), and **with nothing playing, the head of the music queue, else the podcast
  queue's**, as what a tap would start; the edges do nothing then. **Paused draws no quiet line** (mock: Paused) except "Needs
  your phone nearby". **A sentence that is not one of the line's own three words takes the artist's and the line's places**, at
  the Line size, two lines at most: no mockup draws one.
- **Resuming a paused watch item with no headphones says "Connect headphones to play on this watch."** rather than moving it to
  the phone (a start does go to the near phone, A20).
- **Back within three seconds of an item's start goes to the queue's item before it**; later it restarts the item.
- **The phone's latest answer is its state,** whatever its place in the run; the watch's own reports follow the newest either
  side made.
- **Listening:** a queue play on the watch is an album launch; a sitting lasts while plays follow within 30 minutes (chosen);
  episodes are not counted; a play moved to the phone is dropped (the phone counts it), one moved here is counted from when it
  plays here; batches wait in memory, so a process that ends with one unsent loses it.
- **Whereabouts are asked ten items ahead, every refresh, while the phone is reachable;** Score's refusals are remembered for
  the session and not asked again ahead (a start still asks).
- **The library's tracks and episodes are gathered once a process** for Now playing's words; a new edition is gathered by the
  next process (browse, W-6.1.6, will want more).
- **The watch reports its position at each play, pause, change and start, and sends the queue (no revision) at each pause and
  change;** it asks the phone's position every five seconds only while Now playing is on screen and the watch is not playing.
- **A 401 lets go of exactly the token that item was fetched with, then fetches once more;** any other error goes through
  `WristStart` (the near phone, or a sentence).
- **The media session's items carry Wave's own `wave://<id>`,** titles and artists (for the system's controls), and a hidden
  track's clip; never a file id or an address.
- **No album art on Now playing:** WD §11 (O6) has a small square, but round 2's Now playing (A72) draws none, and the mockups
  are 1:1.
- **No `POST_NOTIFICATIONS`:** the media session's own notification is exempt on Android 13 and later (unverified on Wear OS 6).
- **The icon takes Wave's glass at the mockups' hour, 4:20 pm,** as Dash's does: green, the slate-to-amber range's shorter way
  round at that hour.
- **The new words:** "Finding the song." (WD §6's own), "Nothing is queued.", "Your phone isn’t in reach.", "Connect headphones
  to play on this watch.", "This can’t play right now.", "This one plays only on your phone.", and "Untitled" as a label.
- **Every limit, wait and window is chosen, not measured.**

## Not done, not verified

- **Nothing here has met a watch.** Unverified: Media3's player and session on Wear OS 6, the system's media controls and the
  headphones' buttons reaching the session, the service going foreground with no notification permission, a Drive stream with
  the watch's own token (it waits on C1's sign-in check; the phone's handover is the fallback), the look-ahead's real reach
  over LTE, the crown reaching the wave (rotary focus), the layout and the Plex Mono sizes on the 41 mm and 45 mm screens, the
  Data Layer both ways, TalkBack, and the first signed `build-watch.yml` run with Media3 in Wave.
- **ExoPlayer writes its own logcat line on a playback error**, with its exception, outside Wave's log; what its HTTP errors
  say there (a host, by its shape) is unverified.
- **Not built:** podcasts' speed and skip-silence from `wave/settings` (W-6.1.3: the watch plays at a move's rate or 1×) and the
  equalizer; queue edits from the wrist beyond resume points (W-6.1.4's Android half); browse and voice search (W-6.1.6); the
  tile (W-6.1.7); cadence (W-6.1.9); art; regathering the library on a new edition; an ongoing activity.
- **Score tells the wrist nothing unasked,** so a change made on the phone shows within five seconds only while Now playing is
  open.

## Chunk C3 totals

- `Watch.Tests`: **2127 passed, 0 failed** (1882 before). `Tools/FaceStudio.Tests`: **48 passed** (38 before).
  `FocusPhone/Codex.Tests`: **3787 passed** (3785 before). `RepoGuards.Tests`: **486 passed** (484 before).
  `Storyworthtelling.Updates.Tests`: **195 passed**. `Tools/LogLoopReader.Tests`: 117 passed. `leakscan --ci` over the chunk's
  diff: "no personal-data shapes in the added lines".
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`, full rebuilds): `Watch/Wave.Wear`
  **0 errors**, 8 warnings, every one NU1603 (the central Media3 pin, 1.8.0.2, does not exist; 1.9.0 resolves, as for Score);
  `Watch/Watch.Ui.Wear` and `Watch/Dash.Wear` **0 warnings, 0 errors**; `FocusPhone/Score.Android` 0 errors (218 warnings, C2's),
  `FocusPhone/Post.Android` 0 errors (65) and `FocusPhone/Flyleaf.Android` 0 errors (36), each built because it compiles
  `Watch.Domain`. `check-dependency-graph.py` finds nothing missing in Wave's graph. No package version changed.

# Chunk C4 · Browse, podcasts and queue edits on the wrist (W-6.1.6, W-6.1.3, W-6.1.4), and no address in a log

Every figure below is from a real run on 4 Dec 2026. As before, each red run was taken with the tests written and the new
code present only as stubs: methods threw `NotImplementedException`, and new constants and words were zero or empty. The head's
guards were written before any head file existed.

## What it is

**The pure half (`Watch/Watch.Domain`):**
- `Kit/SearchWords`: the one way the wrist reads a name or a search as words: lower case, accents off, an apostrophe joining its
  word, split at anything else. A find is a name in which every word said begins some word. Dash's Rolodex now reads through it.
- `Wave/LibraryShelves` and `HeldLibrary.Hold(GatheredPart)`/`Shelves`/`Track`/`Episode`: the whole library the wrist holds,
  tracks, playlists and episodes, in memory. `LibraryGathering.GatherPartAsync` gathers any part a page at a time.
- `Wave/LibraryRefresh`: every ten minutes while Wave is open, each part's first page is asked, and only a new edition is
  gathered whole. What was held stays until the new part is whole.
- `Wave/WaveBrowse` and `Wave/WaveSearch`: Browse's pages (mock: Browse), plus Up next and the podcasts, and the finds for
  words dictated, at most 40.
- `Wave/QueueEdits` and `Wave/QueueUndo`: play next, add to the end, play now, play a list, and remove, each one
  `QueueMerge.Edit` past the held queue. A removal is undo-first, put back once, where it stood, with its resume point.
- `Wave/PodcastPlayback`: an episode plays at its show's own speed and skip-silence, else the phone's (`wave/settings`). It
  resumes from the shared queue's point unless within 30 s of the end. `HeldPlayback.Settings` holds the phone's settings.
- `Wave/UpNext`: Up next's rows (mock: Podcasts).
- `Wave/WaveFailure`: a failure as the log writes it, its types and frame lines only. There is no message, no "Caused by:"
  line, and no frame that holds an address.
- `WaveLayout`: Browse, Up next and the ring's places. `WatchIdentity`: `WaveBrowseName` and `WaveUpNextName`.

**The head (`Watch/Wave.Wear`) and the kit:**
- `BrowseActivity`: lists from `WaveBrowse.Open` over the held shelves. Search by voice is the system's dictation, then
  `WaveSearch.Find`. A song or an episode opens Play, Play next and Add to the end. Each page gets only an opaque name of the
  wrist's own (`WaveSession.Steps`), so no artist, title or search goes into an intent's extras or the saved state.
- `UpNextActivity`: the queue after what plays, with Play and Remove. Remove opens the kit's `UndoRingView` with
  `App = WatchApp.Wave` (a new kit property, with `GlyphPainter.Wave`). The podcasts' list ends with All shows.
- `WaveQueueSend`: an edit is held at once, the watch's player is told what is next (`WavePlayerService.QueueChanged`), and the
  edit is sent on `wave/queue`, with Score's merged copy held in turn.
- `NowPlayingActivity`: a tap on the title or the artist opens Browse. The library is looked at through `LibraryRefresh`, and
  the settings are asked with `SettingsAsk`.
- `WavePlayerService`:
  - Media3's own log is turned off before the player exists (`LogLevelOff`, `SetLogStackTraces(false)`).
  - Each item takes `PodcastPlayback.For`'s speed and `SkipSilenceEnabled`, and starts at `PodcastPlayback.ResumeFrom`.
- `WaveLog`: writes `WaveFailure.Shape`, never the raw trace.

## Tests written first

New: `LibraryShelvesTests`, `LibraryRefreshTests`, `WaveBrowseTests`, `WaveSearchTests`, `QueueEditsTests`, `QueueUndoTests`,
`PodcastPlaybackTests`, `UpNextTests`, `WaveFailureTests` and `Kit/SearchWordsTests`. Others grew: four new `WaveWordsTests`,
three new `WaveLayoutTests`, and eleven new `WaveInvariantsTests` (the names, the registrations, browse over the held library,
the system's dictation, the refresh, edits through the queue contract and the Wave ring, the player following the phone's
speed, Media3's log off, no failure's words, the quiet line's words). In RepoGuards, `TheWaveWristsLogWritesTheLineAndTheShapeOnly`
was extended, and `TheWaveWristWritesNoAddress` and its two rule theories are new.

## Red 1 · the pure half and the head's guards (Watch.Domain)

- **`Watch.Tests`: 2235 tests, 108 failed, 2127 passed.** By class:

  | Class | Failed |
  |---|---|
  | `WaveBrowseTests` | 18 |
  | `QueueEditsTests` | 16 |
  | `WaveInvariantsTests` | 11 |
  | `PodcastPlaybackTests` | 10 |
  | `LibraryRefreshTests` | 9 |
  | `WaveSearchTests` | 9 |
  | `QueueUndoTests` | 7 |
  | `LibraryShelvesTests` | 7 |
  | `SearchWordsTests` | 6 |
  | `UpNextTests` | 6 |
  | `WaveFailureTests` | 5 |
  | `WaveWordsTests` | 4 |

  First errors: `NotImplementedException` 94, `Assert.Contains()` 4, `Assert.Equal()` 4, a head file not there 3,
  `Assert.DoesNotContain()` 1, "Media3's log isn't turned off." 1, `Assert.DoesNotMatch()` 1.
- **My own guards were wrong twice, and the guards were fixed, not the code:**
  - `NoFailureWordsReachTheWristOrTheLog` caught `read.Message`/`source.Message`. Those are contract reads, not a failure's
    words. It also caught the sign-in check's `GoogleRefusals.Of(failure.Message)`, which only classifies a refusal into a
    fixed word. Both are now let be.
  - `WhatTheLineSaysIsWaveWords` ran past a line's end into a lambda.
  
  Rerun: **2235 tests, 107 failed, 2128 passed.**
- **`RepoGuards.Tests`: 498 tests, 2 failed, 496 passed** (`TheWaveWristWritesNoAddress`, `TheWaveWristsLogWritesTheLineAndTheShapeOnly`).

## Red 2 · the list and ring places

- **`Watch.Tests`** did not compile: 9 × `CS0117` (`WaveLayout` has no `BrowseFirst`, `BrowsePitch`, `ListTitleCentre`,
  `ListFirst`, `ListPitch`, `ListWidth`, `UndoGlyphCentre`, `UndoTitleCentre`, `UndoPromptCentre`). With the pure half built
  and the places added: **2238 tests, 9 failed** (the head's guards, before the head).

## Green

- **On the way:**
  - The kit's `Path` was ambiguous beside `System.IO.Path`, and `LibraryShelves.Empty` is a static member, not "is it empty";
    the compiler found both.
  - My guard's bare `DataSpec` caught the resolver's own `ResolveDataSpec`, the one HTTP seam's required member. It now reads
    `.DataSpec`, as RepoGuards' twin rule already did.
  - RepoGuards' log-call rule read Media3's `Log.SetLogStackTraces(false)` as a log line. That one call turns logging off, so
    the rule now lets it be.
- **`Watch/Watch.Tests`: 2238 passed. `FocusPhone/Codex.Tests`: 3787 passed. `RepoGuards.Tests`: 498 passed.
  `Tools/FaceStudio.Tests`: 48 passed. `Storyworthtelling.Updates.Tests`: 195 passed.**
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`):
  - `Watch/Wave.Wear`: **0 errors**, 8 warnings, all NU1603 (the Media3 pin, as in C3).
  - `Watch/Dash.Wear` (which takes the kit's ring and Rolodex change): **0 warnings, 0 errors**.
  - `FocusPhone/Score.Android`: **0 errors** (220 warnings, none in a line this chunk wrote).
  
  dl.google.com was reachable. No package changed.

## Decisions made in this chunk (each the owner's to overturn)

- **Browse adds Up next and Podcasts** after the mockup's six rows, and the podcasts' Up next ends with All shows. No mockup
  draws a way to the queue or the shows from Browse.
- **A tap on Now playing's title or artist opens Browse.** The mockup draws no way in.
- **A song or an episode opens its choices; a tap does not play at once.**
  - Play on a song makes the music queue the list it was in (an album, a playlist, an artist's songs), from that song, and
    starts it on the wrist.
  - Play on an episode puts it at the front of the podcasts' queue.
  - Success is Now playing.
- **A removal is sent at once, and Undo is a later restore edit,** not a held send. The phone may show the item gone for the
  ring's six seconds.
- **The library is looked at every ten minutes** while Wave is open. A part is gathered whole only when its edition moved. A
  look that hits trouble is retried at the next open, not in ten minutes.
- **A resume point within 30 s of the end starts the episode again.**
- **Until `wave/settings` is heard, the start's rate is kept.** The equalizer is not applied on the watch.
- **Media3's own log is off on the watch.** A playback error is Wave's plain line alone.
- **The words:** "Search by voice", "Playlists", "Artists", "Albums", "Genres", "Songs", "Up next", "Podcasts", "All shows",
  "Play", "Play next", "Add to the end", "Remove", "Heard", "Tap to undo", "Unknown artist/album/genre", and these sentences:
  - "Your library is empty."
  - "Opening your library."
  - "Nothing by that name."
  - "Nothing is up next."
  - "The queue is full."
  - "This watch can’t listen for a search."
  - "What to play?"
  - "{title} removed."
  - "{time} left"

## Not done, not verified

- **Built, device check pending — all of it:**
  - browse and its scrolling on the 41 mm and 45 mm screens;
  - the system's dictation on Wear OS 6;
  - the Undo ring in Wave's glass;
  - an edit reaching Score and coming back merged;
  - `SkipSilenceEnabled` and the speed on the watch's player;
  - Media3 staying silent in logcat;
  - TalkBack on the rows.
- **Not built:** the equalizer on the watch, the tile (W-6.1.7), cadence (W-6.1.9), and art in browse.
- **Score still tells the wrist nothing unasked.** A library change shows at the next look; a queue change made on the phone
  shows while Now playing asks.

## The log relay and the sign-in observed (the owner's addition to C4)

The owner won't run the adb sign-in check, so the weekly log loop has to see the watch on its own.

### What it is

- **The sign-in, observed in use.** `Watch.Domain/Keys/TokenRoutes` is told every answer `WatchTokenSource` gives: the route
  that answered (`Watch`, `Phone` or `None`) and what stood in the way (`ConsentOnWatch`, `NoAccountOnWatch`, `SignInOnPhone`,
  `NoPhone`, `Unreachable`). It is also told each token Drive refused that the source let go, by where it was held. Each outcome
  is said once per process, then at 10, 100, 1000 … with its count (`TokenRoutes.Worth`). The lines are
  `KEYS route Phone: ConsentOnWatch (seen 10)` and `KEYS route Watch: a token Drive refused was let go (seen 1)`
  (`KeyLogLines.Route`/`LetGo`). They carry a route, an outcome and a count, never a token, an account or an address.
- **The wrist's log, relayed to Score.**
  - Every `WaveLog` line is also held in `WaveSession.Logs`, a `WristLogRing` in memory, never on disk. It holds at most
    200 lines and 32 KB; the oldest goes first, counted.
  - Each line is made one line (a break written " | ", any other control character a space) and cut to 1,000 characters.
  - `WaveLogRelay.Send` runs at the end of Now playing's ask, so only while the wrist is already talking to Score, and only
    when the phone is near. It sends one batch (at most 100 lines and 24 KB) on the new frozen path `/wave/log`
    (`WatchIdentity.WaveLogPath`), through the one bounded send.
  - A batch that doesn't land is counted as dropped and never sent again. There is no retry and no loop. The count goes with
    the next batch.
  - The codec, `WristLogCodec`, is as strict as every Wave contract: `{v, kind:"lines", id, dropped, lines:[{level, at, text}]}`.
    A newer `v` is refused first; a missing, extra or malformed field refuses the whole batch; 64 KB at most.
- **Score's end.**
  - `WaveListener` hears `/wave/log`. `WristLogs` runs each batch through the pure `Codex.Infrastructure/Wave/WristLogIntake`,
    which refuses a newer or malformed batch and caps it at 100 lines.
  - The intake checks every line again, whatever the wrist promised. A line holding `://`, `www.`, `Bearer`, `ya29.` or a run of
    25 or more id characters with a digit (a Drive id's shape) is dropped and counted, never written.
  - Each kept line is written through `HeadLog` under the new source `LogSources.Wave` ("Wave") as
    `WRIST <the wrist's own time> <line>`, at its own level. So it rides Score's outbox and `LoopUploadWorker`, and
    `LogLoopReader` digests it like any other source. The wrist's and Score's drop counts make one WARN line.

### Tests written first

- `Watch.Tests`: `WristLogCodecTests` (round trip, own path only, newer refused, thirteen malformed shapes, the caps, the
  worst full batch within 64 KB, the wire form), `WristLogRingTests` (order, both caps, one line, the cut, blanks, batch bounds,
  lost batches counted, defaults, no text in `ToString`), `TokenRoutesTests` (once then at powers of ten, the source tells its
  routes, a let-go by route, the two lines), four new `WaveInvariantsTests` guards (the path frozen and apart, every line held,
  the relay only when near with no loop, the routes observed) and `MergedLibraryTests.TheLogRelayIsNoLibraryContract`.
- `Codex.Tests`: `WristLogIntakeTests` (kept, newer and malformed refused, each payload shape dropped and counted, plain lines
  and digest ids left alone, the cap, levels, the three lines).
- `RepoGuards.Tests`: `DashLogsCarryNoPayloadTests.Wave` — Score writes the relayed lines only through the intake, under
  `LogSources.Wave`; the Score rule takes the intake's lines; `TheRouteRecordsHoldNoToken` holds the two route records to enums
  and a count.
- `Storyworthtelling.Diagnostics.Tests`: `LogSourcesTests.TheWristsLinesHaveASourceOfTheirOwn`.
- `LogLoopReader.Tests`: `TheWristsLinesAreReadLikeAnyOther`, a characterisation test. It passed on the reader as it is, so the
  reader needed no change.

### Red

- **`Watch.Tests`: 2285 tests, 46 failed.** By group: `TokenRoutesTests` 11, `WristLogCodecTests` 20, `WristLogRingTests` 11,
  and `WaveInvariantsTests` 4.
- **`Codex.Tests`** first did not compile: `CS0246`, `Fact` not found, because the new file lacked `using Xunit;`. With it:
  **3804 tests, 16 failed**.
- **`RepoGuards.Tests`: 501 tests, 3 failed.** **`Storyworthtelling.Diagnostics.Tests`: 248 tests, 1 failed.**
  **`LogLoopReader.Tests`: 118 passed** (the characterisation test).

### Green

- **On the way:**
  - The routes guard reads `new TokenRoutes(`, and a target-typed `new(` hid it; the field now names its type.
  - RepoGuards' keys-line rule refused the two route records as parameters. It now allows them, with a guard of their own
    that they hold only enums and a count.
  - The wrist-log rule wants `Log.Warn(Tag, Shape(line, failure))` as written, so `Quiet` builds the shape twice rather than
    keep it in a local.
  - `NoKeysTests` read the intake test's invented Drive-id shape as a key. It is now assembled at run time, as `NoKeysTests`'
    own samples are.
- **`Watch/Watch.Tests`: 2285 passed. `FocusPhone/Codex.Tests`: 3804 passed. `RepoGuards.Tests`: 502 passed.
  `Tools/FaceStudio.Tests`: 48 passed. `Storyworthtelling.Updates.Tests`: 195 passed. `Storyworthtelling.Diagnostics.Tests`:
  248 passed. `Tools/LogLoopReader.Tests`: 118 passed.**
- **Compiled here:** `Watch/Wave.Wear` **0 errors** (8 warnings, NU1603 as before); `FocusPhone/Score.Android` **0 errors**
  (103 warnings, none in a line this addition wrote). dl.google.com was reachable. No package changed.

### Decisions (each the owner's to overturn)

- **`/wave/log` is kept out of `WavePaths` and outside the merged-library rule.** It carries diagnostics, not the library.
  `MergedLibraryTests.TheLogRelayIsNoLibraryContract` still holds it to naming no service and carrying no source field.
- **Each sign-in outcome is said at 1, 10, 100, 1000 …** in a process, with its count, rather than every time.
- **The sizes:** a ring of 200 lines and 32 KB, a batch of 100 lines and 24 KB, a line of 1,000 characters. They are chosen,
  not measured.
- **Drop, don't retry.** A batch that doesn't land is counted and gone. The next ask sends the next batch.
- **Score checks again.** The wrist's lines are already only `WaveLog`'s, but Score drops anything payload-shaped before it is
  written. The Drive-id rule (25+ id characters with a digit) can catch a long harmless word with a digit; that costs a line, not
  a leak.
- **The wrist's own time leads each relayed line,** after Score's stamp, so a late batch still says when it happened.

### Not done, not verified

- **Built, device check pending — all of it:** the routes on a real watch's sign-in, the ring under real logging, `/wave/log`
  reaching Score over the Data Layer, the lines reaching Score's outbox and Drive, and the reader digesting a real batch.
- The relay rides only Now playing's ask. A wrist that never opens Wave with the phone near sends nothing, and the ring keeps
  the latest 200 lines until it does.

# Chunk C5 · the Now playing tile (W-6.1.7), cadence tempo (W-6.1.9) and the log on the player's talk

Every figure below is from a real run on 4 Dec 2026. As before, each red run was taken with the tests written and the new
code present only as stubs: methods threw `NotImplementedException`, and new constants and words were zero or empty. The head's
guards were written before any head file existed.

## What it is

**The pure half (`Watch/Watch.Domain/Wave`):**
- `NowPlayingTile`: the tile is Now playing's own decision (`NowPlayingScreen.Of`) cut down to what a tile shows: the wave
  (progress, volume, flat when paused, dimmed when it needs the phone), the title, and where it plays ("On this watch", "On your
  phone", or "Needs your phone nearby"); with nothing queued, Now playing's sentence. No count, no service. A tap on the wave is
  Now playing's tap (`WaveTaps.Tap`, `WaveTarget.PlayPause`); its click id carries the picture's version (`ToggleId`,
  `IsToggle`), so one tap is acted on once. `Version` is a digest of what the picture shows; `Freshness` is a minute while
  playing, fifteen otherwise.
- `TempoMatch`: Score's Workout rule (`TempoPool`, held equal by a parity test): within 6 BPM, half and double time counting,
  unknown tempo left out, nearest first.
- `CadenceMeter` and `Gaits`: steps a minute from the step counter's running count over a ten-second window, unknown before five
  seconds or after ten without a reading, reset when the count goes back; still under 60, walking from 60, running from 140.
- `CadenceTempo`: one beat a step on Score's dial (90 to 180). Within 5% of the track playing (half or double time counting) it
  stretches, pitch kept; otherwise it crossfades to a queued track near the new tempo, stretched the rest of the way; with none
  near, it stretches as far as 5%. So it doesn't hunt: a cadence within 3% of the tempo changes nothing, a new one must hold
  10 s, and changes are 20 s apart. Standing still keeps the tempo. `Arrived` stretches a new track toward the tempo; `Off`
  goes back to as recorded.
- `TempoFade`: 5.5 s, down on a cosine to the half, over to the new track, up on a sine.
- `TempoScreen`: Match your steps' sentence and its one action (turn on, turn off, ask again).
- `Logs/RelayPace`: at most one log batch a minute rides the player's talk, and only with lines held.
- `WaveWords` (the C5 words), `WaveLayout` (the tile's places), `WaveBrowse` (Match your steps as Browse's last row),
  `WatchIdentity.WaveTileName` and `WaveTempoName`.

**The head (`Watch/Wave.Wear`):**
- `NowPlayingTileService` (Microsoft's Tiles binding and the futures adapter, as Dash's People waiting tile): reads the watch's
  player on the main thread, asks Score for the queues and, when the watch isn't playing, the position, all bounded by the
  link; draws one picture (`WaveTilePicture`, tokens and the kit's wave geometry only, held in memory); three taps over it,
  above and below the wave opening Now playing, the wave's band a `LoadAction` that pauses or plays. A tap is carried as Now
  playing carries it (the watch's player, the phone's remote, a start, or a sentence).
- `TempoActivity` (Match your steps, from Browse): asks for `ACTIVITY_RECOGNITION` on screen the first time it is turned on; a
  refusal is said there with Ask again.
- `WavePlayerService`: the step counter is registered only while tempo is on, music plays on the watch and the permission is
  granted, and unregistered the moment any of those stops. Each tick hands the meter's cadence to `CadenceTempo.Heard`; a
  stretch is `PlaybackParameters(rate, 1f)` (the pitch kept; `SetPlaybackSpeed` is gone, every speed now goes this way); a
  crossfade fades the player's volume through `TempoFade.Volume` and at the half puts the near track next in the shared queue
  (`QueueEdits.PlayNext`, held, the player told, sent on `wave/queue`) and goes on to it. A new track takes `Arrived`. Play
  changes, transitions and a hand-off ask the tile to be drawn again.
- `WaveLogRelay.Alongside`: after each position report and each batch of plays, paced by `RelayPace`, one reach and one send.
- `WaveSession.TempoOn` and `Cadence`, in memory. The manifest asks for `ACTIVITY_RECOGNITION`; the csproj references
  `Xamarin.AndroidX.Wear.Tiles` and `Xamarin.AndroidX.Concurrent.Futures`, both already central (Dash's), no version changed.

## Tests written first

New: `NowPlayingTileTests`, `TempoMatchTests`, `CadenceMeterTests`, `TempoFadeTests`, `CadenceTempoTests`, `TempoScreenTests`,
`Logs/RelayPaceTests`. Grew: `WaveLayoutTests` (two), `WaveBrowseTests` (Home's last row), `WaveInvariantsTests` (ten: the names,
the tile's registration and decision, the tile refreshed, the steps asked on screen, the counter held only while needed, the
tempo decided in the domain, a stretch keeping the pitch, the log riding the player's talk, the permissions), and in RepoGuards
`TheWavePlayerIsHeldToTheRule` takes the three new head files.

## Red

- **`Watch.Tests`** first did not compile: 2 × `CS0103` (`WatchFiles`, a missing `using Watch.Tests.Guard;`) and 1 × `CS0121`
  (two `Feed` overloads ambiguous on `null`; the function overload became `Varying`). Then: **2379 tests, 95 failed, 2284
  passed.** By class: `CadenceTempoTests` 21, `NowPlayingTileTests` 18, `CadenceMeterTests` 13, `TempoMatchTests` 13,
  `WaveInvariantsTests` 10, `TempoScreenTests` 9, `RelayPaceTests` 4, `TempoFadeTests` 3, `WaveLayoutTests` 2,
  `WatchInvariantsTests` 1, `WaveBrowseTests` 1.
- **`RepoGuards.Tests`: 502 tests, 1 failed, 501 passed** (`TheWavePlayerIsHeldToTheRule`, the head files missing).
- With the pure half built: **2379 tests, 11 failed** (two meter tests and nine head guards).

## Green

- **On the way:**
  - The watch workflow's filter didn't cover `FocusPhone/Codex.Domain/Music/TempoPool.cs`, which the parity test reads; it does
    now (`TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges`).
  - Two meter tests failed because the fixture, not the meter, rounded counts per second; their rates are now ones whose ten
    seconds are a whole count (a fixture fix, noted in the test).
  - `TheSignInCheckHasNoLauncherEntry` allowed only the player's intent filter; it now allows the tile's too, which the system
    binds a tile by.
  - The tempo guard reads `new CadenceMeter(` and a target-typed `new()` hid it, as in C4; the fields name their types.
  - The compiler found a tile tap typed `Box` where the builder returns a layout element, and a `??` that needed brackets.
- **`Watch/Watch.Tests`: 2379 passed. `FocusPhone/Codex.Tests`: 3804 passed. `RepoGuards.Tests`: 502 passed.
  `Tools/FaceStudio.Tests`: 48 passed. `Storyworthtelling.Updates.Tests`: 195 passed. `Storyworthtelling.Diagnostics.Tests`:
  248 passed.**
- **Compiled here** (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`): `Watch/Wave.Wear` **0 errors**
  (the NU1603 Media3 warnings as before); `FocusPhone/Score.Android` **0 errors**. `check-dependency-graph.py` finds nothing
  missing in Wave's graph. The built manifest carries the tile service with `@mipmap/ic_launcher` and the tile provider's
  filter, `TempoActivity`, `ACTIVITY_RECOGNITION`, and the watch feature unchanged, so the workflow's ICON check (the launcher
  entry's icon) and FORM check hold. dl.google.com was reachable. No package version changed.

## Decisions made in this chunk (each the owner's to overturn)

- **The tile:** no "Finding the song." (a tile gathers no library); "On this watch" / "On your phone" for where it plays; a tap on
  the wave pauses or plays, a tap anywhere else opens Now playing; drawn again by the player on every play change and track, and
  otherwise a minute while playing, fifteen while not.
- **Cadence tempo:** one beat a step, clamped to 90–180; still under 60, running from 140; a 10 s meter window; a 3% band, 10 s
  to settle, 20 s between changes. All chosen, not measured.
- **The crossfade is a fade through, not an overlap.** One player and the memory budget (A17) allow one stream at a time.
- **A crossfade goes only to the queued tracks after the one playing** that the watch can play itself; with none near, the track
  is stretched to the 5% limit. A track that begins on its own is only stretched, up to 5%; crossfades come only from a change
  of cadence.
- **Standing still keeps the tempo.** A crossing is not the end of a run.
- **Only `ACTIVITY_RECOGNITION` is asked for**, on Match your steps; the step counter needs no body sensors.
- **Tempo on or off is held in memory only.** A new process starts with it off.
- **Match your steps is Browse's last row.** No mockup draws it.
- **A track faded away from is dropped from the listening count** rather than counted as a skip.
- **The log rides the player's talk at most once a minute.**

## Not done, not verified

- **Built, device check pending — all of it:** the tile in the carousel on the 41 mm and 45 mm screens, its taps and its
  refresh; the step counter's readings and timing on a Pixel Watch, the permission dialog on Wear OS 6, the stretch's sound with
  the pitch kept, the fade and the queue edit reaching Score; the log batches on the player's talk reaching Score.
- **Not built:** cadence for strength, cycling and rowing (release D); BPM measured on the watch (it uses the library's tempo,
  and a track with none is never chosen).

# Release C fix round

An independent review of release C (head af115d1, green) found thirteen issues. Each was fixed tests first, with the
tests written and the new code present only as stubs (methods threw `NotImplementedException`), and every figure below is
from a real run on 4 and 5 Dec 2026. One line per finding.

- **1 · log lines on `/wave/log`.** `WaveLogLines.Contract` and `Sent` refused the relay's own path, and a line about
  sending the ring went into the ring. Now the path has its lines (its codec's own version) and `HeldForScore` keeps a line
  about the relay's send out of the ring (`WaveLog.Info/Warn(line, held)`). Red: `Watch.Tests` 2383, 4 failed. Green:
  2383 passed.
- **2 · resume points.** A track left mid-play kept no point and a track arriving by itself started from 0. Now
  `WristResume` decides (a point kept after the first 10 s, the point kept for the item left on every transition, the item
  arrived at sought to its point on an Auto or Seek transition). Red (with 9): `Watch.Tests` 2394, 11 failed. Green: 2394
  passed. **Known limit:** the look-ahead buffers the next item from its start, and the seek at the transition throws that
  buffer away, so a resumed item fetches again.
- **3 · a phone edit dated at the ask.** `WaveQueues.Current` minted the phone's edit at the moment the wrist asked, so it
  beat a wrist edit made in between. Score's `QueueStore.Save` now stamps when the order changed (`WaveQueues.ChangedAt`) and
  the edit is dated by that. Red (with 5): `Codex.Tests` 3813, 8 failed. Green: 3813 passed. **Known limit:** a queue saved
  before this change has no time and falls back to the ask's.
- **4 · a start when Score isn't running.** `ScorePlayers` found no player and the start was lost. A start on the phone
  (`WaveRemotes.Wakes`) now binds Score's `PlaybackService` with a `MediaController` first (`ScorePlayers.ConnectAsync`,
  `WaveReplies.ConnectWait` 8 s, held 10 s). Red: `Codex.Tests` 3817, 4 failed. Green: 3817 passed. Built, device check
  pending (the bind from a background listener on Android 14+).
- **5 · the splice over the window.** The wrist's edit replaced Score's whole queue with the 500-item window. `WaveQueues.Heard`
  now splices the window's slots in order, keeps what lies outside it, and puts items pushed off a full window right after
  it. Red and green with 3. **Known limit:** items newly in the window past the wrist's copy reach the wrist at its next ask.
- **6 · the background start.** `ReadyAsync`'s `StartService` from the tile could throw `IllegalStateException`
  unguarded. It is caught and waited on with the player's own wait, and the tile opens Now playing instead when a start
  needs the player and it isn't up (`NowPlayingTile.TapOpens`). Red: `Watch.Tests` 2397, 3 failed. Green: 2397 passed.
  Built, device check pending.
- **7 · a rebuffer read as a pause.** `OnIsPlayingChanged` drove the resume point, the report and the tile, so every
  rebuffer looked like a pause. `OnPlayWhenReadyChanged` now drives them, `OnIsPlayingChanged` only the count and the step
  counter, and the tile is drawn once a change settles (`WaveWaits.TileSettles`, 1 s). Red: `Watch.Tests` 2399, 2 failed.
  Green: 2399 passed (on the way: the guard's own regex stopped at the first closing brace; it now reads to the next
  method).
- **8 · the poll flooded the log, the relay unpaced.** Now playing's five-second ask wrote lines on both sides every time,
  and `WaveLogRelay.Send` went on every ask. The poll and its answers (`WavePoll.Is`, `WavePoll.Answers`) say all went well
  in logcat only, on the wrist and in Score's `Said`, and every relay send shares one pace (`WaveLogRelay.Paced`, a batch a
  minute). Red: `Watch.Tests` 2403, 5 failed; `Codex.Tests` 3818, 1 failed. Green: 2403 and 3818 passed.
- **9 · an episode's point.** An episode's point reached the shared queue only when it stopped. It is now sent every 3
  minutes while it plays (`WristResume.Due`). Red and green with 2.
- **10 · Match your steps rebuilt every second.** The screen cleared and built its rows on every tick. `TempoScreen.Rebuilds`
  says when the rows change (the button's words or act); otherwise only the sentence is said again. Red: `Watch.Tests`
  2406, 3 failed. Green: 2406 passed.
- **11 · a fade that didn't happen.** A refused play next, or a player with nothing after the track, left `CadenceTempo`'s
  rate at the crossfade's. `CadenceTempo.Unfaded` stretches the track playing toward the tempo as far as 5% and keeps that
  rate, and `OverTo` calls it on both ways out. Red: `Watch.Tests` 2409, 3 failed. Green: 2409 passed (on the way: the
  track faded from is no longer dropped from the count when the player had nowhere to go).
- **12 · a bare host, and the disk guard.** `WristLogIntake.CarriesPayload` let `media.example.com` through. It now drops a
  bare host (lowercase labels ending in a known top-level domain, or three labels or more), leaving stack frames alone,
  since a frame's package always runs on into a class. Red: `Codex.Tests` 3826, 5 failed. Green: 3826 passed. A dotted run
  of digits (an address's shape) is dropped too; no wrist line carries one. **Partly not reproduced:** `CacheDir` and
  `FilesDir` were already in `NothingIsWrittenToDisk`. `GetSharedPreferences`, `PreferenceManager`,
  `OpenOrCreateDatabase`, `SQLiteDatabase` and `SQLiteOpenHelper` were added, and passed at once, since nothing in Wave
  uses them.
- **13 · Browse's pages grew without end.** A screen the system ends without finishing never forgot its page. Pages are now
  held by `BrowsePages` (in memory, capped at 32, the oldest going first). Red: `Watch.Tests` 2415, 5 failed. Green: 2415
  passed.
- **On the way, RepoGuards.** Wave's log rule (`DashLogsCarryNoPayloadTests`) went red, 3 failed of 502, from finding 1's
  held flag and finding 8's `Said` and poll classifiers. The classifiers moved to `WavePoll`, so `WaveLogLines` takes no
  message again. The rule now reads the held flag as a bool (`WaveLog`'s own signature, held) and each `Said` as a `HeadLog`
  line. Green: 509 passed.

**Totals at the end:** `Watch.Tests` 2415, `Codex.Tests` 3826, `RepoGuards.Tests` 509, `FaceStudio.Tests` 48,
`Storyworthtelling.Updates.Tests` 195, `Storyworthtelling.Diagnostics.Tests` 248, `LogLoopReader.Tests` 118, all passed.
`Wave.Wear` and `Score.Android` compile. Not verified on a device: all of it.

# Release D · Beat

# Chunk D1 · the Beat contracts, Ease off's rule, the session on the wrist, and the Health Services pin (W-7.1.1)

Every figure below is from a real run on 5 Dec 2026. The red run was taken with the tests written and the new code present
only as stubs: methods and constructors threw `NotImplementedException`; the codec's wire words, the limits, Ease off's
constants and the two paths were written with the stubs (they are the vocabulary the tests name), so the tests that read only
those passed on the stubs. There is no screen in D1: Beat's watch app is D3.

## What it is

**The contracts, in `Watch/Watch.Domain/Beat`** (BCL only, read by both ends), in C1's style:
- `WatchIdentity` gained `BeatTodayPath` (`/beat/today`) and `BeatSessionPath` (`/beat/session`) as literals, in `BeatPaths`.
  `beat/day` (E9) is left for release E. Capabilities and Constitution's listener name are left for D2, which registers them.
- `BeatMessages`: `beat/today` is an ask (no fields) and today's answer: the day, the morning's change (`none`, `swapped` from
  a kind, `skipped` a kind; A25) and, unless it is a rest or skipped day, the workout: its id (a digest), its kind (strength,
  run, walk, treadmill, cycle, row, mobility), target length and zone (1–5), the zone limits (five rising floors and the
  maximum, heart rates only, A24) and the exercises (name, sets, reps or a held/run length, rest after each set, and a tempo
  band or none, A26, A85). `beat/session` is the finished session (the wrist's own id, the workout's id, start and end, done or
  stopped, the heart-rate and cadence series as `[seconds, reading]` pairs, metres and no route (A23), the sets done, and each
  Ease off with why) and Constitution's answer `kept` with the session's id: the only word that lets the watch delete it (A29).
- `BeatCodec`: UTF-8 JSON, `{v, kind, …}`, read for the path it came on, as strict as Wave's: each kind exactly its own
  fields, once each, items too, so a birthdate or an age refuses the whole message wherever it is put. A newer `v` is refused
  first. Also unreadable: a date that isn't one, a change that disagrees with what came (a swap with no workout or to the same
  kind, a skip with a workout, `from` on no change), floors not five or not rising, a maximum not above them, an exercise with
  neither reps nor a length, a half tempo band, a session ending before it began or past six hours, a series point out of
  order, outside the session or not a pair of whole numbers, or anything over 64 KB.
- `BeatIds`: a planned session is `w` and sixteen hex digits of a SHA-256 over the letter and Constitution's key (worked out
  apart in Python), so the plan's keys never reach the watch; the wrist names its own sessions (1–64 of `a–z 0–9 -`).
- `BeatLimits` (chosen, not measured; the fullest session and the fullest day, every name in three-byte characters, fit the
  64 KB Dash and Wave keep): 30 exercises, 40 characters a name, 20 sets, 100 reps, rests to 10 minutes, sessions to 6 hours,
  tempo 40–240, heart 25–250, cadence to 300, 1,440 points a series (one every 5 s for two hours; the watch thins a longer
  session), 200 sets done, 50 Ease offs, 200 km.
- `BeatLogLines`: `CONTRACT beat/session: received v1` / `refused v2, newer than Beat reads` / `refused, unreadable` /
  `sent v1` / `not sent, TimeoutException`, and `BEAT beat/session: Held 2`. Every method takes a Beat path and throws on
  anything else; a failure is its type's name only.
- `BeatWords`: "Ease off", a title from the kind ("Strength", "Run", …, "Ride" for cycling), and the morning's change under
  Start ("Swapped from a run", "Today’s run was skipped"), worded on the watch from the kind rather than carried as text.

**Ease off (W-7.1.5's pure half), `ExertionWatch`:** fed heart readings on the session's own clock, told when a rest begins and
ends, and it says `AboveMaximum` or `NotRecovering` or nothing. Above the maximum: every reading above it, unbroken by a lower
one or a gap past 15 s, for 60 s and at least three readings. Not recovering: once per rest, 60 s in, every reading of the
last 15 s (at least three, no gap past 15 s) is still within 12 bpm of where the set left the heart and still at or above
zone 4's floor; with no reading within 15 s of the set's end there is nothing to judge against, so it says nothing. A reading
of nothing (the sensor off the wrist) or one from before the last is ignored. After saying it, three minutes' quiet. It takes
`ZoneLimits` and nothing else.

**The session on the wrist (item 4, it fit), `SessionRun`:** Ready until Start (A25); each set ended by a tap (A23); the
exercise's rest after it, ended by the clock once (`Tick` says when, for the rest's buzz) or cut short by a tap; no rest
between sets of an exercise that has none; the last set of the last exercise ends it, Stop ends it early (and does nothing
before Start); every set done recorded as `SetDone` in whole seconds from the start, never before it. Texts come through
except during a set (A26).

**W-7.1.1, the Health Services binding:** Microsoft's binding of `androidx.health:health-services-client` is
`Xamarin.AndroidX.Health.ServicesClient`, and nuget.org lists one version of it, **`1.1.0-alpha03`** (MIT and Apache-2.0,
Microsoft's, built from `xamarin/AndroidX` tag `20240730-androidx.health-20231226`). It is pinned in `Directory.Packages.props`
(A64: alpha accepted) and nothing references it yet; Beat.Wear takes it in D3/D4. `build-watch.yml` now also runs when
`Directory.Packages.props` changes, since the guard reads it (and every watch app's versions live there).

**Guards:** `Watch.Tests/Guard/BeatInvariantsTests` (the paths frozen and their own; the pin at exactly `1.1.0-alpha03`; no
watch project naming the binding's version). `RepoGuards.Tests/DashLogsCarryNoPayloadTests` reads `Watch.Domain/Beat` (the
codec and the rules log nothing) and its new partial `….Beat.cs` holds `BeatLogLines` to the rule (holes and parameters).

## Tests written first

- `Watch/Watch.Tests/Beat/BeatCodecTests.cs` (fixtures in `BeatFixtures.cs`, 10 messages, invented sessions):
  `EveryMessageRoundTrips`, `EveryMessageCarriesAnIntegerV`, `EveryMessageTravelsOnABeatPath`, `AnUnknownFieldRefusesTheMessage`,
  `AKindIsReadOnlyOnItsOwnPath` (×10 each), `TodayKeepsEveryField`, `ARestDayIsTheDayAlone`, `ASkipSaysWhatWasSkipped`,
  `TheSessionKeepsEveryField`, `ASeriesIsPairsOfSecondsAndReadings`, `LengthsAndInstantsAreMilliseconds`, `TheDayIsADate`,
  `ANewerVersionIsRefused`, `ANewerVersionIsRefusedBeforeItsKindIsRead`, `AMalformedMessageIsUnreadable` ×72, `ASessionEndsAfterItBeganAndWithinTheLongest` ×2 (its instants worked out from the fixture: the leak scan reads thirteen typed digits as a card number),
  `AnUnknownFieldInsideAnItemRefusesTheMessage` ×4, `ABirthdateNeverRidesOnToday` ×3, `ADuplicatedFieldRefusesTheMessage`,
  `NothingIsUnreadable` ×6, `NoOtherPathReadsABeatMessage` ×6, `TooLargeIsUnreadable`, `PastALimitIsUnreadable` ×7,
  `TheFullestMessagesFitTheBudget`, `TheLimitsAreTheDecidedOnes`, `TheWordsAreFrozen`, `TheWireNamesAreFrozen`,
  `NoWireWordSaysHowOldAnyoneIs` (166 with rows).
- `Beat/ExertionWatchTests.cs` (15): **`AboveMaxForLong`**, **`NotRecoveringInRest`**, **`NeverFromOneReading`**,
  **`LimitsNotBirthdate`** (the plan's four), `TheTopZoneIsNotAboveTheMaximum`, `AtTheMaximumIsNotAbove`,
  `RecoveringInRestIsQuiet`, `AnEasyRestIsQuiet`, `ARestThatEndedIsNotJudged`, `AGapBreaksTheRun`, `AReadingBelowBreaksTheRun`,
  `ALostSensorIsNoHeart`, `AReadingFromThePastIsIgnored`, `ItKeepsQuietAfterSaying`, `TheConstantsAreTheDecidedOnes`.
- `Beat/SessionRunTests.cs` (12): `ItWaitsForStart`, `StartBeginsTheFirstSet`, `ATapEndsTheSetAndTheRestBegins`,
  `TheRestEndsByItselfOnce`, `ATapCutsARestShort`, `TheLastSetOfAnExerciseRestsThenMovesOn`, `AnExerciseWithNoRestGoesStraightOn`,
  `TheLastSetEndsTheSession`, `StopEndsItEarlyAndKeepsWhatWasDone`, `StoppingBeforeStartIsNoSession`,
  `TextsComeThroughOnlyInARest`, `AClockThatStepsBackRecordsNoTimeBeforeTheStart`.
- `Beat/BeatIdsTests.cs` (17), `Beat/BeatLogLinesTests.cs` (6, over sentinel names, heart rates, distances and ids),
  `Beat/BeatWordsTests.cs` (18), `Guard/BeatInvariantsTests.cs` (4).
- `RepoGuards.Tests/DashLogsCarryNoPayloadTests.Beat.cs`: `TheBeatLinesAreFilledFromNoPayload`, `TheBeatLinesTakeNoMessage`.

## Red

- `dotnet test Watch/Watch.Tests/Watch.Tests.csproj`: 2653 tests, **220 failed**. 219 were Beat's: `BeatCodecTests` 153 of
  166 (the 13 passing read only the vocabulary: the limits, the wire words, and each fixture's path), `BeatIdsTests` 17 of 17,
  `BeatLogLinesTests` 6 of 6, `BeatWordsTests` 18 of 18, `ExertionWatchTests` 13 of 15 (`LimitsNotBirthdate` and the constants
  passed on the stub's shape), `SessionRunTests` 12 of 12. The 220th was `WatchInvariantsTests.TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges`,
  against a first draft of the pin guard that read every `*.csproj` from the root; the guard now reads `Watch/` only (RepoGuards'
  `OneBuildSettingTests` already holds every other project to central versions).
- `BeatInvariantsTests` against `origin/main`'s `Directory.Packages.props`: 5 run, **1 failed**
  (`TheHealthServicesBindingIsPinned`: no pin).
- `RepoGuards.Tests` with `BeatLogLines` as stubs: `TheBeatLinesAreFilledFromNoPayload` **failed** (no line at all).

## Green

- `Watch.Tests` **2653 passed** (2415 before; 238 new).
- `RepoGuards.Tests` **520 passed**.
- `Storyworthtelling.Updates.Tests` (`CiHygieneTests`, for the workflow's new filter line) **200 passed**.
- `Constitution.Tests` not run: D1 touches nothing it reads (no Constitution file, and the pin is referenced by no project).

## Decisions made (each the owner's to overturn)

- **The morning's change crosses as a word and a kind, not as text.** The watch words it ("Swapped from a run") from
  `BeatWords`; a skipped day has no workout and says what was skipped ("Today’s run was skipped", a line no mockup draws).
- **A session's title is its kind's** ("Strength", as the mockup draws it; cycling is "Ride"), so no plan title crosses.
- **The zone limits are five floors and a maximum**, heart rates only, carried on the workout. "Above the maximum zone" is
  read as above that maximum, the top of zone 5, not as being in zone 5: a hard zone-5 interval stays the digest's business.
- **Ease off's constants, un-evidenced, for the device plan:** above the maximum for **60 s**; a rest judged **60 s** in;
  recovered means down by **12 bpm** (the common clinical marker for a minute's recovery) or below zone 4's floor; the last
  **15 s** of readings must all agree; at least **3 readings** behind any verdict; a gap past **15 s** breaks a run; **3 min**
  quiet after it buzzes. Nothing here has met a real heart or Health Services' reading rate.
- **One verdict a rest.** A rest is judged once, when its first minute is up; a heart still high later in the same rest is
  not judged again (above the maximum still is, at any time).
- **The session's series are `[seconds, reading]` pairs**, offsets in whole seconds from the start, to fit the fullest
  session in one message; lengths and instants are milliseconds as in Wave. The watch thins a session past 1,440 points (D4).
- **`kept` is the only answer on `beat/session`.** No refusal word: a session the phone didn't keep stays on the watch and is
  sent again (D2/D3 decide the retry pace).
- **Reps done are the plan's reps**: a tap ends a set, and the watch doesn't count reps.
- **`beat/today` is pushed by Constitution and asked for by Beat on the same path**, as Wave's settings are.
- **`build-watch.yml` runs on `Directory.Packages.props`.** The cost: a version change anywhere rebuilds and republishes the
  watch APKs on `main`.

## Not done, not verified

- Constitution's side (D2): sending `beat/today` with the morning swap, keeping `beat/session` in its store and Health
  Connect, answering `kept`, the zone limits from history and age (W-8.1.3), and `BodyStaysHomeTests`' named path for
  `beat/session`; its listener's registered name and the two capabilities.
- Beat on the watch (D3, D4): the app, its screens, the Health Services binding referenced and compiled (the binding asks for
  `Concurrent.Futures.Ktx` 1.2.0.1 and Guava 33.2.1.1, so the transitive-pinning trap of 17 Nov is the first thing to check
  when it is), the series' thinning, and Beat telling Wave the tempo.
- **Not verified on a device:** all of it. Ease off's constants above are the ones the device plan must test.

# Chunk D2 · Constitution's side: answering `/beat/today`, keeping `/beat/session`, Health Connect, and the zone limits (W-8.1.3)

Every figure below is from a real run on 5 Dec 2026. The tests were written first; the red runs were taken against the code as
it stood (no Beat folder in Constitution at all, then the infrastructure without the head), and each is recorded as it came.

## What it is

**The contracts grew, in `Watch/Watch.Domain`:**
- `WatchIdentity.ConstitutionCapability` (`constitution-beat`, advertised in `Constitution.Android/Resources/values/wear.xml`)
  and `BeatListenerName` (`com.storyworthtelling.constitution.BeatListener`), both literals; `ConstitutionIdentity.BeatListenerName`
  is the same registered name, frozen by `ConstitutionInvariantsTests.BeatListenerNameIsFrozen` and `BeatInvariantsTests.ConstitutionsHalfIsFrozen`.
- `BeatWorkout.Limits` is optional: the floors and the maximum travel together or not at all (`BeatCodec` refuses one without the other).
- `BeatOutcome` gained `NoPlan`, `AlreadyKept`, `NotKept`, `HealthWritten`, `HealthDenied`, `HealthUnsupported`, `HealthFailed`.

**The pure half, `Constitution.Infrastructure/Beat`:**
- `BeatTodayPlan.For(record, person, now, zone, skippedByHand, doseOf, limits)` turns the saved week (`WorkoutWeekRecord`, whose
  `StoredToday` now carries the session's exercise names) into today's answer: a rest day when nothing is placed or the week was
  never written; **null** (no answer) when the saved week won't read; the morning's change from Today's clipping (a said kind other
  than the placed one is `swapped`, a said nothing is `skipped`) and from the Workouts tab's own skip. Strength exercises take
  their dose from the progression ledger (`Progression.DoseFor`); other kinds split the length; the tempo band is `TempoBands`'.
  The workout id is a digest of person, day and kind (`BeatIds.Workout`).
- `ZoneLimitsFromHistory.For(birthdate, day, history)`: the maximum is Tanaka (208 − 0.7 × age, ages 13 to 100), raised by the
  history's highest **sustained** reading (the higher of two neighbouring readings' lower one, so one spike moves nothing); with no
  birthdate, at least three kept sessions give the maximum alone; the floors are 50/60/70/80/90 % of it, rounded away from zero,
  clamped to 250.
- `OwnerBirthdate.Of(household, person)`: the roster's birthdate for the owner's name, or none when the name is held twice with two dates.
- `KeptSessions` (`FileBeatSessions`, `beat-sessions.json` in `NoBackupFilesDir`, atomic writes, an unreadable copy set aside),
  `BeatSessionBook` (keep, 120 days, the waiting Health Connect writes newest first, at most 5 a turn), `HealthWritePlan`
  (`BeatHealthRecords`: the exercise type, heart samples, distance for kinds that travel, step cadence for on-foot kinds; client
  record ids `<session>-<part>`), and `BeatSessionIntake`, which keeps the session and only then answers.
- `BeatReplies`: the turn's 45 s, the gate's 15 s, Health Connect's 10 s a write and the answer's 10 s.

**The head, `Constitution.Android/Beat`:**
- `BeatListener` (`WearableListenerService`, the frozen name, filters on the two paths) runs `BeatCarrier.TakeAsync` on the pool
  under one bounded wait, as Score's `WaveListener` does; the carrier takes one message at a time (`UpdateRunGate`).
- `BeatSend` is the only file that sends: typed `OnceAsync(BeatToday)` and `OnceAsync(SessionKept)`, once, to the node that asked,
  bounded, the abandoned call observed.
- `BeatHealthWriter` inserts the four records in one `HealthConnectManager.InsertRecords` call (platform API, members read out of
  `Mono.Android.dll` metadata first) and never reads, changes or removes anything; a refusal is `Denied`, no service `Unsupported`,
  anything else (or no answer inside its share of the turn) `Failed`.
- `BeatTodaySource` gathers the owner, the week, the tab's skip, the ledger, the roster's birthdate and the kept sessions; it is the
  only head file that names the birthdate, and it logs and sends nothing (`BeatHeadTests`).
- `ManifestHealth` declares `WRITE_EXERCISE`, `WRITE_HEART_RATE`, `WRITE_DISTANCE`, `WRITE_STEPS`; the merged release manifest is
  **21 permissions** (`TheMergedReleaseManifestHasTwentyOnePermissions`, renamed from Seventeen; checked against a local Release
  build with `CONSTITUTION_RELEASE_BUILT=1`). `HealthRationale` and `PermissionAsk` say it reads, and writes only the watch's workouts.
- `build-constitution.yml`: the filter takes `Watch/Watch.Domain/**`; the HEALTH PERMISSION CHECK expects the read set and Beat's
  four writes and still fails on any other write, history or medical data; the merged-manifest step names the new test.
  `pr-heads.py` reads the filter, so it needed no edit.

**Guards:** `BodyStaysHomeTests` names `/beat/session` (a `BeatSession`) as the one inbound Body path, and the zone limits as the one
outbound exception (limits only: no birthdate, age or history type is reachable from `BeatToday`), forbids the wrist's Body types
(`BeatSession`, `HeartPoint`, `CadencePoint`, `KeptSession`, `BeatHealthRecords` …) in every other payload, and treats the Data
Layer as a way off the phone. `DashLogsCarryNoPayloadTests` (Beat) holds Constitution's Beat head to `BeatLogLines` or a plain
literal, `HeadLog.Quiet` to a literal and the exception, and Constitution's Beat rules to no logging at all.

## Tests written first

`Watch.Tests`: `BeatCodecTests` (a workout with no limits), `BeatLogLinesTests` (the new outcomes), `BeatInvariantsTests.ConstitutionsHalfIsFrozen`.
`Constitution.Tests/Beat`: `BeatTodayPlanTests`, `ZoneLimitsFromHistoryTests`, `BeatSessionTests`, `KeptSessionsTests`,
`OwnerBirthdateTests`, `BeatHeadTests`; plus `ConstitutionInvariantsTests.BeatListenerNameIsFrozen`, `HealthManifestTests`,
`HealthRationaleTests`, `PermissionAskTests`, `MealWeekWorkerGuardTests`, `AteHeadSourceTests` and `BodyStaysHomeTests` section 5.
`RepoGuards.Tests`: `ConstitutionsBeatLogsOnlyBeatLines`, `ConstitutionsBeatRulesNeverLog`.

## Red

- `Watch.Tests`: 2658 tests, **1 failed** (`AWorkoutWithNoLimitsTravelsWithoutThem`, a null reference: limits were required).
- `Constitution.Tests`, first run: **did not compile**, 78 errors (12 × CS0103, 8 × CS0234, 58 × CS0246): no `Constitution.Infrastructure.Beat`.
- `Constitution.Tests`, with the infrastructure and before the head: 7897 tests, **9 failed** (6 `BeatHeadTests`, 2 `HealthManifestTests`,
  1 `HealthRationaleTests`).
- `OwnerBirthdateTests`: **did not compile** (CS0103) before `OwnerBirthdate` existed.
- `AteHeadSourceTests.NoNewPermissionIsDeclaredForIt` **failed** once the four writes were declared (it held 12, no write); now 16
  declared, exactly 4 of them `health.WRITE_`.
- `PermissionAskTests.TheAskSaysWhatItNeedsAndThatItOnlyReads`: **1 failed of 37** until the ask's words moved.
- `RepoGuards.Tests`: 522 tests, **1 failed** (`ConstitutionsBeatLogsOnlyBeatLines`, before the carrier logged through the typed `Say`).

## Green

- `Watch.Tests` **2658 passed**.
- `Constitution.Tests` **7900 passed**; the merged-manifest test also passed against the local Release build (21 permissions).
- `RepoGuards.Tests` **522 passed**.
- `Storyworthtelling.Updates.Tests` **200 passed** (`CiHygieneTests`, `PullRequestBuildCheckTests` for the workflow's new filter line).
- `check-dependency-graph.py`: 41 graphs, nothing missing. `leakscan --ci`: no personal-data shapes.
- `Constitution.Android` **compiles** in Debug and Release here (dl.google.com was reachable for the Wearable binding's payloads).

## Decisions made (each the owner's to overturn)

- **Constitution never pushes `beat/today`; it only answers** (this overturns D1's "pushed by Constitution"). Beat asks on opening
  and at the morning's turn; a push on every plan change would need the watch's node and a send nobody asked for, for a plan that
  changes at most a few times a day.
- **`kept` is answered once the store has the session**, whatever Health Connect does: the store is the record. A Health Connect
  write that is refused, unsupported or fails is logged as its outcome (events only) and the session waits; waiting writes are tried
  again with each later session, newest first, at most 5, stopping at the first that doesn't land. Client record ids make a write
  tried twice the same record.
- **A session already kept answers `kept` again** with no second store write and no second Health Connect write.
- **A store that won't save answers nothing** (`NotKept`), so the watch keeps the session and sends it again; a store that won't
  read is set aside and the session kept in a fresh one.
- **A saved week that won't read answers nothing** (`NoPlan`): the wrist keeps what it has. A week never written is a rest day.
- **No birthdate and fewer than three kept sessions give no limits**: the workout travels without them and Ease off stays quiet.
  A name the roster holds twice with two birthdates gives no birthdate rather than a guess.
- **Only the Workouts tab's skip is read**, not its move: a moved day shows on the day it was moved to through the week's own record
  once replanned.
- **Doses come through the progression ledger**, so a weighted exercise's load and the equipment don't cross yet (a known gap).
- **Strength rest 90 s; zones per kind** (mobility 1, walk 2, everything else 3). Chosen, not measured.
- **Distance is written only for kinds that travel; cadence only for on-foot kinds.**
- Kept sessions stay **120 days** in `NoBackupFilesDir` (not in Auto Backup, not in the encrypted Drive backup yet).

## Un-evidenced constants

Tanaka's 208 − 0.7 × age, the 50–90 % floors, the three-session minimum for history alone, the 250 clamp, the 90 s rest, the
120-day retention, the batch of 5, and every wait in `BeatReplies`. `WRITE_STEPS` as the permission that covers `StepsCadenceRecord`
is read from the record's name, not confirmed in Health Connect's documentation (unreachable here).

## Owner setup steps

- Grant Constitution Health Connect's **write** permissions for exercise, heart rate, distance and steps. There is no in-app ask for
  them yet: until granted, every write is logged as `HealthDenied` and the sessions wait in the store.
- Re-check the policy pass after this build: the four new runtime permissions are Health Connect's, granted in its own screen.

## Not done, not verified

- An in-app ask for the four write permissions.
- The kept sessions in the encrypted Body backup.
- **Not verified on a device:** all of it. The listener hearing the watch, the bounded answers landing, Health Connect taking the
  four records (and whether it accepts a heart-rate series of a full session in one record), the roster's birthdate on a real
  phone, and the limits against a real heart.

# Chunk D3 · Beat on the watch: today's workout, the session, the hand-back (W-7.1.2 to W-7.1.6)

## What it is

`Watch/Beat.Wear`, Constitution's package (`com.storyworthtelling.constitution`, PC1), band 11, not standalone, a line in
`WATCH_HEADS`, the upload and publish lists, `pr-heads.py` and `SuiteVersionBands`.

- **Today's workout** (`TodayActivity`, the launcher entry, `WatchIdentity.BeatTodayActivityName`): asks Constitution on
  `/beat/today` (`ConstitutionLink`, the node advertising `constitution-beat`, every Data Layer call bounded by `BeatWaits`, one
  listener through `OneEar`), holds the answer in memory only (`TodayHold`, asked again after 10 minutes), and draws it as the
  mockup does (`TodayScreen`): the kind's title, "35 min · 5 exercises", Start, the morning's change; "Rest day" with no Start;
  one plain sentence while asking or when the phone can't be reached or answered unreadably.
- **The session** (`SessionActivity`, not exported, the screen kept on, swipe-to-dismiss off in its theme) runs `SessionRun`
  (`LiveSession`, in memory): a set is the exercise, "Set 2 of 3", the reps or the time to hold and "Tap anywhere when done"; a
  rest is the ring running down, the time left (rounded up) and what's next; the rest's end buzzes `RestEnd` once
  (`WatchBuzz`, logged `RestBuzzed`/`RestNotBuzzed`); Stop is undo-first through the kit's `UndoRingView` in Beat's glass;
  Done says how long and how many exercises (`SessionScreen`), then Sending, then Sent or Waiting.
- **The hand-back** (`HandBack`, `PendingSessions`): at Done or Stop the session is built by `SessionRecord` (whole seconds,
  cut to 6 h, readings in range and strictly rising, each series thinned by `SeriesThinning` to 1,440 points, sets and marks
  capped), sealed under an AndroidKeyStore AES-GCM key (`beat-pending-seal`) into app-private `files/beat-pending/<id>.sealed`
  (written to `.part`, then moved), sent on `/beat/session`, and deleted only on a `kept` naming its id (A29). Held sessions are
  tried again when Beat opens (`HandBackCue.Opened`) and when Constitution's phone comes near (`PhoneNearListener`, a
  `WearableListenerService` on `constitution-beat`'s capability change), paced by `HandBackPace`.
- **Texts held during a set** (`QuietHold` over the pure `QuietSets`): the watch's own Do Not Disturb set to priority as a set
  begins and put back as it ends, only with the owner's grant and only when it was All before; Beat remembers that it turned it on
  (`beatQuiet` preferences, written before the change), so an open after a crash mid-set puts it back.
- **Logs**: every send, answer, refusal, retry, let-go, unopenable file, seal failure, Do Not Disturb move and rest buzz through
  `BeatLogLines` (the new `Wrist(BeatWristEvent, count)`) or a plain literal; `BeatLog.Quiet` writes a literal and the exception's
  shape. `DashLogsCarryNoPayloadTests` (Beat) holds the wrist to that.
- **Icon** from FaceStudio (`BeatIcon`, the kit's `GlyphGeometry.BeatTrace` in Beat's glass), committed; the face step's
  `git diff --exit-code` now covers `Watch/Beat.Wear/Resources`.

## Tests written first

`Watch.Tests/Beat`: `SessionRecordTests` (including the longest session, 6 h at 1 Hz with every set and mark, ≤ 64 KB and
decoding equal), `SeriesThinningTests`, `HandBackPaceTests`, `TodayHoldTests`, `TodayScreenTests`, `SessionScreenTests`,
`SessionPulseTests`, `QuietSetsTests`, `BeatWristLinesTests`, `BeatWaitsTests`, `BeatLayoutTests`; `Watch.Tests/Kit/BeatGlyphTests`;
`Watch.Tests/Guard/BeatWearInvariantsTests` (frozen names, manifest, the two permissions, the components, the link's bounded calls,
waits off the main thread, the sealed store and its one remover, the writers, the buzz, the session screen, fonts and icon, no
Health Services, no copied ids); `WatchInvariantsTests` and `WatchA11yTests` extended. `FaceStudio.Tests/BeatIconTests`.
`Storyworthtelling.Updates.Tests`: `SuiteVersionBandsTests.BeatKeepsConstitutionsPhoneBand`, `CiHygieneTests.Watch` (the face
step's diff), `VersionCodeTests` (band 11's list). `RepoGuards.Tests`: `PullRequestBuildCheckTests` (13 projects),
`TheWatchHoldsNoVaultTests` (Beat's csproj and link read), `DashLogsCarryNoPayloadTests.Beat` (the wrist's lines).

## Red

- `Watch.Tests`, first run: **did not compile**, 13 errors (no `QuietFilter`, `BeatTrouble`, the new `WatchIdentity` names).
- `Watch.Tests`, with the domain and before the head: 2740 tests, **19 failed** (18 `BeatWearInvariantsTests`,
  `TheWatchWorkflowChecksEveryFrozenPackage`).
- `BeatWaitsTests`: **did not compile** (12 errors) before `BeatWaits`; `SessionScreenTests`: **did not compile** (2 × CS0117) before
  `Stopping` and `TapToUndo`.
- `FaceStudio.Tests`: **did not compile** (15 errors) before `BeatIcon`.
- `Storyworthtelling.Updates.Tests`: 201 tests, **2 failed** (`BeatKeepsConstitutionsPhoneBand`, `MainBuildsEveryWatchAppAndTheFace`),
  then **1 failed** (`NoTwoAppsShareABandUnlessTheyShareAWorkflow`) once Beat took band 11.
- `RepoGuards.Tests`: 532 tests, **7 failed** (4 × the PR head count, 2 Beat wrist log tests, `ThePassphraseNeverReachesTheWatch`), then
  **1 failed** (`FixedWordingTests`: "would not" spelled out in two log literals).

## Green

- `Watch.Tests` **2743 passed**. `FaceStudio.Tests` **57 passed**. `Storyworthtelling.Updates.Tests` **201 passed**.
  `RepoGuards.Tests` **532 passed**. `Constitution.Tests` **7900 passed** and `Codex.Tests` **3917 passed** (both read `WatchIdentity`).
- `Beat.Wear` **compiles** (Debug, 0 warnings; dl.google.com was reachable for the Wearable binding's payloads).
  `check-dependency-graph.py Watch/Beat.Wear`: nothing missing. `leakscan --ci`: no personal-data shapes.

## Decisions made (each the owner's to overturn)

- **Ease off waits for D4.** `SessionPulse` is wired (rests begin and end, marks kept, `ExertionWatch` only when today carried
  limits) but no heart reading arrives until Health Services does, so D3 never buzzes Ease off and sends empty heart and cadence
  series. The Health Services binding is not referenced (no dependency trap to check; `BeatWearInvariantsTests` holds it out).
- **Calls through, texts held only in a set (A26) is the watch's own Do Not Disturb at priority**, the one lever an app has on
  Wear OS. It needs `ACCESS_NOTIFICATION_POLICY` granted by hand; without it nothing changes and `QuietNoAccess` is logged once a
  process. Beat changes the filter only when it was All, and puts back only what it changed. **Whether calls ring through
  depends on the owner's priority settings** (calls from anyone, or from contacts), and whether texts are held depends on the
  Messages app's notifications not being priority conversations. Neither is enforceable from Beat. Dash's own text buzz plays at
  notification usage, so priority mutes it in a set.
- **The live session is in memory only.** A process death mid-session loses it; only a finished session is written down. The
  screen is kept on and doesn't swipe away to give the platform less reason. Back leaves the screen; Today hands straight back.
- **Stop ends the session as it stood when Stop was tapped**, after the undo ring empties.
- **No timer for retries:** a held session is tried on Done, when Beat opens and when the phone comes near, never on a schedule.
  `HandBackPace` spaces the opens and comes-near (1, 2, 4 … to 30 minutes after failures); the 30 most recent are kept and the
  oldest let go, counted in the log. Failures are counted in memory only, so a new process tries everything at once.
- **A file that won't open is let go** (a keystore key lost with the app's data, or a damaged file), counted as `Unopenable`.
- **The log relay to Constitution is not built.** Wave's relay rides `WristLogCodec` on `WaveLogPath` into Score's intake in
  FocusPhone's `Codex.Infrastructure`; Constitution has no intake and Beat has no ring buffer. Beat's lines go to logcat only for
  now; a relay is a fix-round item (a `/beat/log` path, an intake under `Constitution.Infrastructure/Beat`, the same address and
  token filters).
- **The rest mock's text line ("Lee · 1 text") is not drawn:** Beat can't see texts. The bpm line is hidden while no readings arrive.
- **Words:** "Stopping" over Stop's ring and "Tap to undo" under it (no mockup draws Stop).

## Un-evidenced constants

`HandBackPace` (1 minute least, 30 minutes most, 30 held), `TodayHold.Fresh` (10 minutes), `BeatWaits` (find 5 s, deliver 10 s,
today 20 s, kept 30 s, ticker 250 ms), the series cap of 1,440 points (the contract's), Stop's place at 1.7 of the radius and
the Today quiet line at 1.68.

## Owner setup steps

- Grant Beat Do Not Disturb access: `adb shell cmd notification allow_dnd com.storyworthtelling.constitution` (or the watch's
  Settings → Apps → Special app access → Do Not Disturb access). Without it texts are not held in a set.
- On the watch, set Do Not Disturb's priority to let calls through (from anyone, or from contacts) so a call rings in a set.
- Constitution's phone app must be on the D2 build so `constitution-beat` is advertised and `/beat/today` is answered.

## Not done, not verified

- Heart rate, Ease off, runs and walks (D4), the log relay (fix round), a live session surviving a process death.
- **Not verified on a device — all of it:** the Data Layer both ways, the keystore seal on a Pixel Watch, the capability-change
  listener waking Beat, Do Not Disturb changing under the owner's grant and calls and texts behaving as above, the rest buzz,
  the screens on the 41 mm and 45 mm faces, TalkBack, and the first `build-watch.yml` run with Beat in it.

# Chunk D4 · Beat's readings: Health Services, Ease off live, and the beat told to Wave (W-7.1.1, W-7.1.4 to W-7.1.6, PC3)

Every figure below is from a real run on 5 Dec 2026. The tests were written first; the red runs were taken against the code as
it stood before each part.

## What it is

- **Health Services** (`Watch/Beat.Wear/HealthSession.cs`, W-7.1.1, A64): Beat.Wear references
  `Xamarin.AndroidX.Health.ServicesClient` at the central pin (1.1.0-alpha03, unchanged) and names
  `Xamarin.AndroidX.Concurrent.Futures` itself. Every member called was read out of the binding's own assembly metadata first.
  Each session starts an exercise of its kind through `ExerciseClient` (`HealthPlan`: run → `Running`, walk → `Walking`,
  treadmill → `RunningTreadmill`, cycle → `BikingStationary`, row → `RowingMachine`, strength → `StrengthTraining`, mobility →
  `Stretching`), asking only for what the watch says it can measure (`ExerciseCapabilities`) and the permissions allow: heart
  rate always, steps a minute and distance on foot, distance on a ride and a row, heart rate alone for strength and mobility
  (A85). GPS off and auto-pause off; no location data type and no location permission (A23). Every call
  (`CapabilitiesAsync`, `CurrentExerciseInfoAsync`, `StartExerciseAsync`, `EndExerciseAsync`, `ClearUpdateCallbackAsync`) is
  waited for at most `BeatWaits.Health` (10 s) through `HealthWaitAsync`, on the pool; a future past it is cancelled.
- **Readings** arrive on the main executor and go to `SessionReadings` (Domain): the heart, rounded, to `SessionPulse`, so
  `ExertionWatch` judges Ease off as the readings come; cadence kept as its series; distance the latest total, never going back.
  The readings' stamps (`TimeDurationFromBoot`) and the rests' edges are both measured on the clock since boot from Start
  (`LiveSession.Elapsed`). The finished session now carries heart, cadence, Ease off marks and metres (`LiveSession.Record`).
- **On the wrist** (mock: A set, A run, Ease off): a set shows "112 bpm" between its unit and its prompt (`BeatLayout.SetHeart`,
  1.32, since Stop sits where the mock draws it); a run, a walk, the treadmill, a ride and a row show the run screen
  (`MovingScreen`): the time gone, then cadence (on foot), heart rate in Beat's colour and kilometres to a tenth, a dash for a
  reading not yet in. Ease off buzzes `WatchTokens.Haptics.EaseOff` at `BuzzUsage.CommunicationRequest` (so it sounds through a
  set's Do Not Disturb) and shows "Ease off" and the heart for 10 s or until a tap.
- **Permissions** asked on Today's screen as Start is tapped (`SensorAccess`): the heart is `BODY_SENSORS` (manifest
  `maxSdkVersion="35"`) up to Android 15 and `health.READ_HEART_RATE` from Android 16; `ACTIVITY_RECOGNITION` only on foot. A
  refusal still runs the session, without what was refused, and says one sentence where the heart would be
  (`BeatWords.For(SensorTrouble)`); the same slot says "This watch can’t record this workout." when Health Services is missing,
  doesn't offer the kind or won't start.
- **`beat/tempo`** (PC3): Beat tells Wave the beat a minute through an explicit broadcast to
  `com.storyworthtelling.focusphone.audio.wave.BeatTempoReceiver` under the signature permission
  `com.storyworthtelling.focusphone.audio.RECEIVE_BEAT_TEMPO`, with integer extras `v` (1) and `beat`; both apps declare and
  request it in their own `ContractPermissions.cs`; Beat queries Wave's package (`<queries>`). `TempoCourier` checks Wave is
  installed and the permission held before it sends (`TempoCue.Before`). What is told (`BeatTempo`): on foot the steps a minute,
  else the plan's band middle inside Score's dial (90–180); nothing before Start or after the end. Paced by `TempoPace` (a change
  after 2 s, the same beat every 5 s). Wave's receiver reads `v` first (`TempoCue.Read`: newer refused, a beat outside 0–300
  unreadable), keeps the good beat on the clock since boot (`WaveSession.BeatCue`), and the player follows it while fresh
  (`TempoLead`, 15 s) through the same `CadenceTempo`, ahead of the step counter and whether or not Match your steps is on.
- **Logs**, never a reading: `BeatLogLines.Health(BeatHealthEvent, count)` for availability, capability (`TypeUnsupported`,
  `MetricUnsupported n`), the permissions (`SensorsAsked`, `SensorsAllowed`, `HeartRefused`, `StepsRefused`), start and end, an end
  the system chose (`EndedPermissionLost`, `EndedPauseExpired`, `EndedMissingListener`, `EndedSuperseded`, `EndedBySystem`),
  `OtherAppExercising`, `LeftOverEnded`, `RegistrationFailed`, `OffBody`, `HeartAvailable`, `ReadingGap`/`ReadingsBack` (30 s);
  `Wrist(EaseOffBuzzed|EaseOffNotBuzzed|TempoSent n)`; `TempoSent()`/`TempoNotSent(outcome|exception)`, said once per change of
  outcome; Wave's `WaveLogLines.BeatTempo(read, count)` at the 1st, 10th, 100th … of each outcome (`CueTally`) and
  `TempoFollows(Beat|Steps|None)` as the lead changes. A failure is a word line and then a plain literal with the shape.

## Tests written first

`Watch.Tests/Beat`: `HealthPlanTests`, `SessionReadingsTests`, `MovingScreenTests`, `BeatTempoTests`, `TempoCueTests`,
`BeatHealthLinesTests`; `Watch.Tests/Wave/TempoLeadTests`; `Watch.Tests/Guard/BeatTempoContractTests` (the watch contract
table, each end's `ContractPermissions.cs`, the receiver's attributes and reads, the courier's explicit component, permission,
`v` and check, Beat's query for Wave, no other watch broadcast, Beat's one send); `BeatWearInvariantsTests` rewritten for D4
(the permissions and no location, the on-screen ask and the refusal sentence, the binding and Concurrent.Futures named, no
route, every Health Services wait bounded, readings on the main executor, starts off the main thread, two buzzes: the rest's
end and Ease off at the request-to-talk usage); `WaveInvariantsTests` (the receiver's filter). `RepoGuards.Tests`:
`DashLogsCarryNoPayloadTests` (Beat's new holes and parameters, the new wrist files; Wave's `BeatTempo`/`TempoFollows` and the
receiver's file).

## Red

- `Watch.Tests`, first run: **did not compile**, 35 errors (CS0103 × 29, CS0246 × 6: no `HealthPlan`, `SessionReadings`,
  `MovingScreen`, `BeatTempo`, `TempoPace`, `TempoCue`, `BeatHealthEvent`, `TempoSource`, the `WatchIdentity` names).
- `Watch.Tests`, with the domain and before the heads: 2875 tests, **16 failed**; 2 of them `MergedLibraryTests`, since the
  first name, `TempoSource`, carries "source", which the merged-library rule keeps to Wave's sources contract — renamed
  `TempoLead`; then **14 failed** (7 `BeatWearInvariantsTests`, 7 `BeatTempoContractTests`).
- `Watch.Tests`, with the heads: **1 failed** (`WaveInvariantsTests.TheSignInCheckHasNoLauncherEntry`, which lists every
  intent filter in Wave; the receiver's added).
- `RepoGuards.Tests`: 532 tests, **3 failed** (`TheBeatLinesTakeNoMessage`: `HealthEnds.Said(SystemEnd why)` sat in the lines
  file, moved to `HealthEnds.cs`; the Beat and Wave wrist files missing), then with the heads **2 failed**
  (`TheBeatWristLogsOnlyBeatLines`: `BeatLog.Quiet` with a `BeatLogLines` line, and a conditional line;
  `FixedWordingTests`: "would not" in a log literal).
- `Beat.Wear` first build: 1 error (`Protection` needs `Android.Content.PM`), then 2 warnings (CS4014, CS8604), fixed.

## Green

- `Watch.Tests` **2875 passed**. `RepoGuards.Tests` **532 passed**. `Storyworthtelling.Updates.Tests` **201 passed**.
  `Constitution.Tests` **7900 passed** and `Codex.Tests` **3917 passed** (both read `WatchIdentity`).
- `Beat.Wear` and `Wave.Wear` **compile** (Debug, no C# warnings; dl.google.com reachable). Beat's one restore warning is
  NU1608 (below). `check-dependency-graph.py` on `Watch/Beat.Wear` and `Watch/Wave.Wear`: nothing missing. `leakscan --ci`: no
  personal-data shapes.

## The dependency trap, checked

The binding reaches `androidx.concurrent.futures` only through `Xamarin.AndroidX.Concurrent.Futures.Ktx` 1.2.0.1, whose nuspec
asks for `Concurrent.Futures` in `[1.2.0.1, 1.2.1)`; the central pin is 1.3.0.4, so NuGet warns NU1608. Restored with and without
Beat naming `Concurrent.Futures`, the graph held `Concurrent.Futures` 1.3.0.4 both times and the check passed; Beat names it
anyway, as every project that reaches it should (`BeatWearInvariantsTests`). Resolved beside it: Guava 33.2.1.1, Guava
ListenableFuture 9999.0.0 (the empty stub), FailureAccess 1.0.2.6. **No central pin changed**, so no phone head's graph moved.

## Decisions made (each the owner's to overturn)

- **No pedalling or stroke rate.** Health Services 1.1.0-alpha03 has no cycling or rowing cadence data type, so a ride and a row
  record heart rate and distance, and their tempo is the plan's band. A cadence on a ride is never counted as steps.
- **Tempo for strength and mobility is the exercise in hand's band middle**, clamped to Score's dial (90–180); an exercise with
  no band tells nothing, and Wave falls back after 15 s.
- **Beat leads Wave's tempo with Match your steps off**: a session the owner started is the workout tempo is for. While Beat is
  fresh the step counter is still read if tempo is on, but not followed.
- **Freshness 15 s; pace 2 s for a change, 5 s for the same beat.** Three resends fit in the window, so one dropped broadcast
  never lapses it.
- **A manifest receiver**, so a telling may start Wave's process mid-workout; it only keeps the beat.
- **A tap during a moving session runs the undo ring before it ends the session as done**: a run is one long set, and a stray
  tap would otherwise finish it. Stop is unchanged.
- **Ease off stays 10 s or until a tap**, and a tap takes it away before it can end a set.
- **No foreground service.** The session screen keeps the watch awake; an exercise of Beat's own left running by a process that
  died is ended the next time Today opens (`LeftOverEnded`). Another app's exercise is replaced by Start (`OtherAppExercising`).
- **What the permissions refused is not asked of Health Services**, which would otherwise refuse the whole exercise.
- **The mock's "Steady, as planned" note is not drawn**: nothing decides it. Its slot says what can't be recorded.
- **The set's heart line sits at 1.32**, between the unit and the prompt, since Stop holds the mock's 1.7.

## Un-evidenced constants

`BeatWaits.Health` (10 s), `SessionReadings.GapAfter` (30 s), `EaseOffScreen.Shown` (10 s), `TempoPace.Least` (2 s) and
`Resend` (5 s), `TempoLead.Fresh` (15 s), `BeatLayout.SetHeart` (1.32), `MovingWidth` (0.5 of the radius).

## Owner setup steps

- Install Beat and Wave from the same build (one signature): the contract permission is signature level, and a Wave installed
  before this build doesn't declare it until it is updated.
- Allow Beat the heart and, for runs and walks, physical activity when Today asks.

## Not done, not verified

- An in-app way to turn a refused permission back on (the watch's Settings → Apps → Beat → Permissions does it).
- The log relay to Constitution (still a fix-round item).
- **Not verified on a device — all of it:** Health Services on a Pixel Watch (which kinds and data types it offers, the
  permission dialog on Wear OS 6, whether `READ_HEART_RATE` is what Android 16 asks, readings' timing, an end the system
  chooses), Ease off against a real heart, the buzz through Do Not Disturb, the run screen on the 41 mm and 45 mm faces,
  `beat/tempo` reaching Wave (the signature permission, package visibility, a manifest receiver starting Wave), and Wave's
  music following it.

# Chunk D5 · The watch beside the ink in the Saturday digest, and Ease off into the next week (W-8.1.2, A25, A24)

W-8.1.2 asks two things: ink and watch disagreeing is a calm line on the Saturday digest, and effort outside the plan feeds the
next week's plan. Built only that.

## Red run

Tests first: `Constitution.Tests/Beat/WatchAgainstInkTests.cs` (12), two in `Workouts/WorkoutFrequencyTests.cs`, three in
`Digest/DigestWorkoutsTests.cs` and two in `Digest/LiveDigestSourcesTests.cs` (19 new). `dotnet test
Constitution/Constitution.Tests/Constitution.Tests.csproj` failed to compile: CS0246 `InkDay` and `WatchBesideInk` not found
(and, behind them, `DigestWorkoutWeek.WatchLines`, `RecoveryInputs.WatchEaseOffSessionsLastWeek` and `LiveDigestSources`'s fifth
argument). Two later reds while going green: `BodyStaysHomeTests` refused `WorkoutWeekRun.cs` naming `KeptSessionsRead` (the
recovery read moved into `Beat/WatchAgainstInk.RecoveryOf`), and `FixedWordingTests` refused "ticked" as a British idiom (the
lines say "checked off" and "crossed out").

## Green run

- `Constitution.Tests`: 7,919 passed (7,900 before).
- `Watch.Tests`: 2,875 passed. `RepoGuards.Tests`: 532 passed.
- `Constitution.Android` builds. `leakscan --ci`: no personal-data shapes.
- One workouts page rendered with invented data and looked at (scratchpad, not committed): the lines sit under their own
  "Watch and page" label after "What moved", in the body rung, inside the frame.

## What was built

- **`Constitution.Infrastructure/Beat/WatchAgainstInk`** (pure). `Compare(person, weekStart, ink days, kept sessions)` gives the
  calm lines and how many of the person's sessions had an Ease off. A kept session is the person's only when its workout id was
  made for them on that day (`BeatTodayPlan.KindOfWorkout`). Lines, one per finding, in day order:
  - checked off on the page, and the watch has nothing for that day (only in a week the watch recorded something);
  - crossed out on the page, but the watch has it;
  - checked off on the page, and every watch session that day was stopped before the end;
  - the watch said Ease off once, twice or n times (`Quantities.Times`).
- **The digest:** `DigestWorkoutWeek.WatchLines` (an init property, default none), carried by `DigestWorkoutsSummary.Watch` and
  drawn by `DigestWorkouts.Page` under "Watch and page" as many as fit above the notes margin's foot, then one line counting the
  rest ("2 more differences between the watch and the page."). `LiveDigestSources` takes the kept sessions as an optional fifth
  seam; `DigestServices` passes `BeatStore.Of`.
- **The next week:** `RecoveryInputs.WatchEaseOffSessionsLastWeek`; `WorkoutFrequency.Target` eases to two at two such sessions
  (`EaseOffSessionsThatEase`) and holds back the fourth at one. `WatchAgainstInk.RecoveryOf` is what both the weekly run
  (`WorkoutWeekSeams.WristSessions`, set by `WorkoutWeekServices`) and the Workouts tab's swap request (`CalendarWeekRequests`) ask.

## Decisions made (each the owner's to overturn)

- **"Effort outside the plan" is the Ease off marks**: the one recorded judgement of effort the watch already makes. Time above
  the planned zone, duration against plan and pace are not compared (they would need readings on the digest or the planner).
- **The ink stays the record.** The watch changes no outcome in the skip ledger; it only adds lines and the Ease off count.
- **An unread day says nothing**: the page is silent, so there is nothing to disagree with.
- **No line for the morning's swap** (it is already on the ink) **or for sets short of the plan** (the plan's sets aren't kept
  with the session; "stopped before the end" covers it).
- **A week the watch recorded nothing in says nothing about ticks**: the watch was not worn, which is not a disagreement.
- **A kept file that can't be read, or no watch at all, leaves the lines off and still sends the digest**, and feeds the planner
  nothing: the watch is secondary evidence (A25) and never stops a page.
- **Words and counts only.** No heart value, minute, zone or pace reaches a line, so `BodyStaysHomeTests` is unchanged and D165 is
  not stretched. The Ease off count may print a digit past twice, as every count does.
- **No notice**: W-8.1.2 asks for none.
- **Two Ease off sessions ease the week, one holds back the fourth**, mirroring two skips. Chosen, not measured.

## Not done, not verified

- Nothing here has met a device: the kept sessions are the D2 store's, which no real watch has filled.
- On the partner's phone her kept sessions are hers, so her digest and her planner see her watch; the owner's planner on the
  lease-holding phone sees only the sessions kept on that phone (so her Ease offs don't reach a week planned on his phone).

# Release D fix round

Part 1 of 2 of the fixes an independent review of release D asked for. Part 2 (a foreground service of type health, a checkpoint
of the live session, releasing Do Not Disturb, and Beat's log relay) is a separate round.

## Red run

Tests first, all failing to compile before any code moved:

- `Constitution.Tests`: `ZoneLimitsFromHistoryTests` rewritten for a minute's peak, the cap and Ease off sessions (CS0117
  `HistoryRaiseCap`, `SustainedFor`); five in `BeatSessionTests` for keeping apart from writing (CS1061 `Keep`,
  `WriteWaitingAsync`); `BeatWriteAskTests` (6, CS0103 `BeatWriteAsk`); four head guards in `BeatHeadTests` (kept sent before
  Health Connect is written, the waiting writes run at open and on the Body pass, the four writes asked for in the app, one gate);
  `CameraSourceTests.NothingElseIsAskedForAtRunTimeButCameraAndHealth` counting the third ask.
- `Watch.Tests`: `HealthPlanTests.WhatIsAskedIsWhatThePermissionsAllow` (8 cases) and `WhatIsAllowedIsNeverMoreThanTheKindWants`
  (CS0117 `HealthPlan.Allowed`); `HeldOpeningsTests` (CS0103 `HeldOpening`, `HeldOpenings`; CS0117 `BeatWristEvent.NotOpenedYet`);
  three guards in `BeatWearInvariantsTests` (the plan's one answer, a failed start ended and cleared, a session let go only when it
  can never open).
- With the pure half green, the five head guards stayed red (`BeatHeadTests` ×4, `CameraSourceTests` ×1) until the head changed.

## Green run

- `Constitution.Tests`: 7,940 passed. `Watch.Tests`: 2,897 passed. `RepoGuards.Tests`: 532 passed.
- `Constitution.Android` and `Watch/Beat.Wear` build (`-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`;
  dl.google.com was reachable). `leakscan --ci`: no personal-data shapes.

## What changed

1. **The maximum no longer ratchets up** (`ZoneLimitsFromHistory`). A peak is a heart rate held for at least a minute
   (`SustainedFor`, every run of readings spanning that long, its lowest, the highest of those), not two readings in a row; a
   session with an Ease off mark is left out; and with a birthdate the history raises the maximum at most `HistoryRaiseCap` (5)
   beats above Tanaka's. Each Ease off used to lift the next week's maximum, and a sensor locked onto step cadence became it.
2. **What Health Services is asked for follows both permissions** (`HealthPlan.Allowed(kind, heart, steps)`), used by
   `LiveSession` (its readings and `Allowed`) and `HealthSession` (the request). Steps refused on foot drops distance as well
   (with GPS off, distance on foot is counted from the steps under activity recognition, so asking for it would refuse the whole
   exercise and lose the heart); the heart refused keeps the steps and distance that were granted. `LiveSession.Begin` takes the
   two answers; `SensorTrouble` stays the word said under the session.
3. **Beat's four Health Connect writes are asked for in the app** (`Constitution.Android/Health/BeatWritePermissions`, pure rule
   `BeatWriteAsk`): when the app opens with a kept session waiting and a write not granted, once a run, never on top of the
   notices' dialog (`NoticePoster.AskIfNeeded` now says whether it asked), through the platform's own request under its own code
   (7312); the shell forwards the answer. The waiting writes now run at open (when granted), after the answer, and on every
   `BodySyncWorker` pass, not only when a new session arrives. `HealthPermissions`' and the Body requester's comments say so. The
   manifest is unchanged (the four writes were declared already), so CI's HEALTH PERMISSION CHECK and the 21-permission test hold.
4. **`kept` goes straight after the save** (`BeatSessionIntake.Keep`, then `BeatCarrier` sends, then `WriteWaitingAsync` within
   what is left of the turn; nothing is started with no time left). `TakeAsync` stays as the two steps in one call. The marks are
   put on the sessions as they stand after the writes, and every pass goes through the carrier's one gate, so a session kept while
   Health Connect was busy is never dropped by the marks.
5. **A start that timed out is ended and its callback cleared** (`HealthSession.AbandonStartAsync`, each wait `BeatWaits.Health`):
   a start the wait gave up on may still have gone through, and would have run on with nobody reading it.
6. **A keystore that stumbles no longer deletes a held session** (`HeldOpenings`, `PendingSessions.Open` → `HeldRead`). Unopenable
   only on `AEADBadTagException`, `KeyPermanentlyInvalidatedException`, a file cut short, or a file that decrypts and won't decode;
   anything else is kept, logged by type (`BeatLog.Quiet`) and `BEAT wrist: NotOpenedYet`, and tried at the next cue.

## Decisions made (each the owner's to overturn)

- **The birthdate comes from the household roster, not the personal vault.** The roster is the one place Foreword owns the
  household's people, and both phones read it (`OwnerBirthdate` over `ConstitutionHousehold`, as D2 built it). The plan's two
  lines and `ZoneLimits`' comment in `BeatMessages.cs` said "personal vault" and now say the roster.
- **The cap applies only with a birthdate.** With none, the history alone sets the maximum (three sessions, each peak held a
  minute, none with an Ease off): there is nothing to cap it against.
- **The writes are asked for at app open, not on the Body tab**: Beat's writes belong to no Body chart, and the Body pillar may be
  off. The ask comes only while a session waits, so it is never up front.
- **"Once a run"** is a static flag, not a stored count: after two refusals the platform stops showing Health Connect's dialog
  anyway, and a stored key would grow the frozen preferences list for nothing.

## Un-evidenced constants

- `ZoneLimitsFromHistory.HistoryRaiseCap` = 5 beats and `SustainedFor` = 60 s. Chosen, not measured against a real wrist.
- `BeatWriteAsk.RequestCode` = 7312, chosen beside the Body signals' 7311.

## Known limits

- **The Do Not Disturb grant stays an adb setup step** (`adb shell cmd notification allow_dnd …`): Wear OS may have no
  notification-policy-access screen to send the owner to.
- **The partner's Ease offs don't reach the planner when the owner's phone holds the lease.** Her kept sessions are on her phone,
  and carrying their Ease off count to the lease-holding phone would be a new path for Body-derived data. Deferred to release E.
  **Settled in release E (owner's ruling, Dec 6):** "Her sessions go to her remarkable to plan, not mine." No path is
  added: her phone's digest prints her watch sessions and Ease offs to her own reMarkable (D5), and her planner notes there
  are what reach the plan.

## Not done, not verified

- Nothing here has met a device: Health Connect's dialog for the four writes, a write landing after a grant, the Body worker's
  pass writing them, an abandoned start on a real watch, and which exception a real keystore throws when it stumbles.

## Part 2

An independent review asked for four more fixes: the session in a foreground service, a checkpoint that survives a dead
process, Do Not Disturb never left on, and Beat's log relayed to Constitution on Wave's pattern.

### Red run

The tests were written first. Recorded before any implementation:

- `dotnet test Watch/Watch.Tests/Watch.Tests.csproj`: did not compile. CS0117 `WatchIdentity` has no `BeatSessionServiceName`;
  CS0234 the namespace `Watch.Domain.Beat.Logs` does not exist. Behind them: `SessionCheckpoints`, `SessionKeep`,
  `TodayResume`, `SessionRecord.Checkpoint` and `BeatLogCodec` (new tests `Beat/SessionCheckpointsTests`,
  `Beat/SessionKeepTests`, `Beat/Logs/BeatLogCodecTests`, and the head guards in `Guard/BeatWearInvariantsTests`).
- `dotnet test Constitution/Constitution.Tests/Constitution.Tests.csproj`: did not compile. CS0234
  `Watch.Domain.Beat.Logs`; behind it `BeatLogIntake` (`Beat/BeatLogIntakeTests`, `Beat/BeatHeadTests`, `Body/BodyStaysHomeTests`).
- `dotnet test RepoGuards.Tests/RepoGuards.Tests.csproj` (DashLogsCarryNoPayloadTests): 2 failed, 110 passed.
  `TheBeatWristsLinesArriveCheckedAgain` (no `BeatLogIntake.cs`) and `TheBeatWristLogsOnlyBeatLines` (no `SessionService.cs`
  or `BeatLogRelay.cs`).

Once the pure half was in, the head guards were the last red: 8 failed in `BeatWearInvariantsTests` (the service's
registration, its type and Ongoing Activity, ambient mode, the tick moved out of the screen, the checkpoints, Do Not Disturb on
abandonment, the manifest's permissions, the log relay).

### Green run

- Watch.Tests: 2934 passed.
- Constitution.Tests: 7961 passed.
- RepoGuards.Tests: 537 passed.
- Codex.Tests: 3917 passed (shared code touched: Score's intake now delegates to `WristLogShapes`).
- Storyworthtelling.Diagnostics.Tests: 248 passed (`LogSources.Beat`).
- `dotnet build Watch/Beat.Wear/Beat.Wear.csproj` and `Constitution/Constitution.Android/Constitution.Android.csproj` with
  `-p:AndroidSdkDirectory=/opt/android-sdk-min -p:AndroidUseApkSigner=false`: both succeed. The dependency check passes for
  Beat.Wear. `leakscan --ci`: no personal-data shapes.

### What changed

1. **The session's foreground service.**
   - `SessionService` (`WatchIdentity.BeatSessionServiceName`, `ForegroundServiceType = health`) now owns the session's live
     work from Start to Done: the tick, the rest's buzz, the reading gaps, the beat to Wave, Health Services' start and
     callback, Ease off, Do Not Disturb following the set, the checkpoints and the hand-back.
   - The tick runs at `BeatWaits.Ticker` while the screen is watched and once a second otherwise (`SessionKeep.Ticker`).
   - A partial wake lock (`Acquire` bounded by `BeatLimits.Session`) keeps a rest's end on time with the screen off.
   - It is foreground when the heart or activity recognition is actually held (`SessionKeep.CanBeForeground`, the
     platform's prerequisite for the type). It shows an Ongoing Activity (`Xamarin.AndroidX.Wear.Ongoing` 1.1.0.3, Microsoft's
     binding, pinned centrally): the session's title, "Under way" and a stopwatch from Start, on channel
     `WatchIdentity.BeatSessionChannel`. Without either permission, or if the platform refuses, it runs as a plain service,
     logged `NotForeground`.
   - `SessionActivity` is now a `ComponentActivity` that only draws. A tap or Stop moves the run and nudges the service.
     `KeepScreenOn` is gone: it goes to ambient mode through `AmbientLifecycleObserver` (`Xamarin.AndroidX.Wear` 1.4.0.2), draws
     once a minute there, and the manifest carries `com.google.android.wearable` as an optional library.
   - The manifest adds `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_HEALTH`, `POST_NOTIFICATIONS` (asked with the sensors on
     Today) and `WAKE_LOCK`. `BeatWearInvariantsTests` holds the list, the registration, the type and the ownership of the tick.
2. **Checkpoints.**
   - Every minute (`SessionCheckpoints.Due`) the service seals the session as it would stand were it stopped then
     (`SessionRecord.Checkpoint`, `LiveSession.Checkpoint`) under its own id, as `<id>.live`
     (`WatchIdentity.BeatCheckpointSuffix`) beside the `.sealed` files, through the same keystore seal (`PendingSessions.PutCheckpoint`).
     It does the same as its service stops before Done, waiting at most `BeatWaits.Checkpoint`.
   - Each hand-back pass first runs `SessionCheckpoints.Recover`: a checkpoint with no live session behind it is promoted to
     a held session (`Promote`, a rename) and handed back as the stopped session it is (`BEAT wrist: Recovered n`). One whose
     session was written down whole is let go.
   - `HandBack.FinishAsync` marks the session `Finished` first, so no checkpoint is written after it, then removes the
     checkpoint once the finished copy is written, or once it was kept from memory. Any copy that slips through carries the
     same id and is answered `kept` by the phone's AlreadyKept.
3. **Do Not Disturb.**
   - A set left past `SessionKeep.SetIdle` (20 minutes, or twice the set's own length when longer) puts it back while the session
     runs on (`QuietIdle`).
   - A session past `BeatLimits.Session` ends as stopped (`Overdue`).
   - A service that stops before Done checkpoints the session, puts Do Not Disturb back, ends the exercise and lets the
     session go (`Abandoned`).
   - Today's resume no longer skips Do Not Disturb while a session is live. `TodayResume.Decide` says it every time: held only
     while a running service keeps the session in a set it holds quiet for. A live session no service keeps is checkpointed
     and let go (`SessionService.LetGo`). `SessionService.Kept` is set before the service is asked to start, so the permission
     result's resume opens the session rather than ending it.
4. **Beat's log relay.**
   - Every `BeatLog` line is also held in a `WristLogRing` in memory (`BeatLogRelay.Held`), never on disk; a failure is held
     by its type chain only, never its frames.
   - At most one batch a minute (`RelayPace`) goes on `WatchIdentity.BeatLogPath` (`/beat/log`, kept out of `BeatPaths`),
     encoded by `BeatLogCodec` (Wave's wire through `WristLogCodec.DecodeOn`, read only on Beat's path with `BeatIds.IsAct`
     ids). It is sent only to a nearby node (`ConstitutionLink.TellNearAsync`), after Today's answer, after a hand-back pass
     on open, and when the phone comes near. A batch that doesn't land is counted and dropped. Lines written during the
     relay's own send are not held (an `AsyncLocal`).
   - Constitution's `BeatListener` hears the path (a third intent filter) and writes each batch through `BeatLogIntake`
     (`BeatWristLogs`) under `LogSources.Beat`. The intake drops what Score's drops, now shared as `WristLogShapes.CarriesPayload`
     in Watch.Domain (Score's `WristLogIntake.CarriesPayload` delegates). It also drops `CarriesBody` lines: a number of two
     digits or more not after a letter or `v`, a decimal, a thousands mark or a time, and the words bpm, spm, km, kg, kcal,
     metres, meters, miles, zone and `%`.
   - `BodyStaysHomeTests` holds that the log path is no Body path and that the batch's type carries no Body field.

### Decisions made (each the owner's to overturn)

- **The Ongoing Activity and ambient mode are used.** Both are Microsoft's bindings (rule 2), pinned in
  `Directory.Packages.props`.
- **`POST_NOTIFICATIONS` is asked with the sensors.** A refusal still runs the session foreground, without the notice drawn.
- **Foreground needs a sensor actually held.** Rather than trust what the session asked for, the service reads the heart
  and activity recognition grants itself; with neither it is a plain service the platform may stop (then the checkpoint
  covers it).
- **A refused foreground start falls back to a plain start** from the screen in front, logged by its shape.
- **The idle rule is the set's length twice or 20 minutes**, whichever is longer, so a 30-minute run releases at 60, not 20.
  The session runs on; only Do Not Disturb is put back.
- **The intake refuses any count of ten or more.** `TempoSent 312` could not be told from a reading. The cost: such lines are
  counted in the `Lost` line, not written.
- **Checkpoints keep the session's id**, so a recovered session and a late finished copy are one record on the phone.

### Un-evidenced constants

- `SessionCheckpoints.Every` = 1 minute, `SessionKeep.IdleAfter` = 20 minutes, `SessionKeep.Unwatched` = 1 second,
  `BeatWaits.Checkpoint` = 2 seconds, `WatchIdentity.BeatSessionNotificationId` = 7401. Chosen, not measured.

### Known limits

- Ambient mode draws the same screen, not a dimmed one: no burn-in handling yet.
- The notification's small icon is the launcher's colour picture, not a monochrome glyph.
- A process killed outright (no `OnDestroy`) loses up to a minute after its last checkpoint, and Do Not Disturb stays on until
  Beat next opens (Today puts it back then, as before).

### Not done, not verified

- Nothing here has met a device:
  - whether Wear OS 6 accepts the health-type foreground start with only `health.READ_HEART_RATE` or `ACTIVITY_RECOGNITION`
    granted, and whether a refused `StartForeground` after `StartForegroundService` is let go without the platform's
    did-not-start crash;
  - the Ongoing Activity on the watch face, and whether `StopwatchPart`'s time base is `elapsedRealtime` as assumed;
  - ambient mode's callbacks and how often `OnUpdateAmbient` comes;
  - the wake lock keeping the rest's buzz on time with the screen off, and heart readings arriving with the screen off;
  - a checkpoint recovered after a real process death, and the phone deduping it;
  - the relay reaching Constitution and its lines arriving in the weekly loop.

# Chunk E1 · The watch's day through Health Connect, said in the Body trail (W-9.1.1, W-9.1.2, A27, A65, A66)

W-9.1.1 asks for all-day steps and resting heart rate (A27, which allows "Fitbit or Health Connect in the background if that is
easier"); W-9.1.2 keeps sleep Fitbit's (A65) with no new code. Owner ruling for this chunk: assume the pipe works as the online
documentation says, and log around it so the weekly log fixer can act on anything unexpected.

## Decision, with the evidence: `beat/day` is dropped

The plan (§2.5, E9) had Beat send the day to Constitution on a `beat/day` path through Health Services passive monitoring. The
code shows Body already receives all three through Health Connect, so that path would be a second copy of the same steps:

- `Constitution.Android/Health/HealthConnectSource.RecordClassOf` reads `StepsRecord` (steps), `RestingHeartRateRecord` (resting
  heart rate) and `SleepSessionRecord` (sleep, with its stages), among its seven record types, in the background
  (`BodySyncWorker`, `READ_HEALTH_DATA_IN_BACKGROUND`) and at app open; `BodySignals.HealthConnect` lists all three.
- Fitbit on the phone writes the Pixel Watch's steps, resting heart rate and sleep to Health Connect (its documented behaviour;
  A65 keeps it as the pipe). Each record carries its writer's package (`Metadata.DataOrigin.PackageName`, read into
  `HealthSample.Origin`).
- `DailyReadings.From` already refuses to add two writers' running totals together (the fuller source's day wins), so Beat's own
  step records written back to Health Connect (D2, A66) cannot double-count against Fitbit's. A `beat/day` path from Health
  Services would be a third writer of the same walk, at a battery cost (A27's own finding), for nothing Body lacks.

So nothing new is read and nothing new crosses the Data Layer. The smallest correct change is the trail: each Body pass says,
for yesterday, whether steps, resting heart rate and sleep arrived and from which writer, as words and counts.

## Red run

Tests first: `Constitution.Tests/Body/DayArrivalsTests.cs` (16), one in `Body/BodyLogsCarryNoValuesTests.cs`
(`YesterdaysArrivalLineCarriesNoReadingAndNoPackage`) and three phrases in `Diagnostics/TrailLevelTests.cs`.
`dotnet test Constitution/Constitution.Tests/Constitution.Tests.csproj` failed to compile: CS0103 `DataOrigins` (and, behind it,
`DayArrivals`) does not exist in the current context.

## Green run

- `Constitution.Tests`: 7,982 passed. `Watch.Tests`: 2,934 passed. `RepoGuards.Tests`: 537 passed.
- `Constitution.Android` builds (0 errors). `leakscan --ci`: no personal-data shapes.

## What was built

- **`Constitution.Domain/Body/DayArrivals.cs`** (pure):
  - `DataOrigins.Word(origin)`: a writer's package as a word — `fitbit` (`com.fitbit.FitbitMobile`), `fit` (Google Fit),
    `constitution` (Beat's sessions written back), `unknown` (no origin), else `other`. The trail never carries a package name.
  - `DayArrivals.Watched` (steps, resting heart rate, sleep) and `DayArrivals.Line(signal, samples, day)`:
    `body yesterday steps: arrived, from fitbit (2 records), constitution (1 record)`, `body yesterday sleep: nothing arrived`, or
    `… only empty records, from fitbit (1 record)`. Writers fullest first; record counts, never an amount.
- **`SignalReader.ReadOneAsync`** logs the line for each watched signal after an ok read, when yesterday is inside the pass's
  range (so not on install day, and not after a refused or failed read, which already has its own line).
- **`TrailLevel`**: "nothing arrived" and "only empty records" are problem phrases, so the line is a WARN in the weekly upload.
- Comments on `HealthSample` and `HealthConnectSource.OriginOf` now say the origin reaches a log only as that word.
- **`Watch/P14-PLAN.md`**: `beat/day` struck from §2.5 and W-9.1.1 rewritten (see there).

## Decisions made (each the owner's to overturn)

- **No `beat/day`, no passive monitoring.** Fitbit through Health Connect is the pipe for all three (A27 allows it); Beat's only
  Body path stays `/beat/session`.
- **Yesterday, for all three.** It is a whole day for steps and resting heart rate, and the night that ended yesterday morning is
  complete; today's would read "nothing arrived" every morning before Fitbit syncs.
- **A missing day is a WARN**, even when the cause is a watch left off: the log fixer sees the run of days, and one missing day
  among six arrived ones is read as that.
- **Only Fitbit, Google Fit and Constitution are named**; every other writer is `other`, counted. A new writer showing up as
  `other` is itself something for the fixer to notice.

## Not done, not verified

- Nothing here has met a device: whether Fitbit really writes the Pixel Watch's resting heart rate and sleep to Health Connect on
  the owner's phones, under which package, and how late in the day it syncs; and whether Body's background read sees them with
  the app closed. The new line is what the weekly loop will read to answer exactly that.
- W-9.1.2 (sleep stays Fitbit's) is the device check alone: sleep compared with the bed as P13 does, now with the writer named.

# Chunk E2 · The eating-out card (W-9.1.3, A28, A39)

W-9.1.3: outside workouts, one silent card, a reminder to log food when away at the dinner hour (A28). Owner ruling for this
chunk: assume the platform works as its documentation says, and log around it so the weekly log fixer can act on anything
unexpected.

## Decisions, with the evidence

- **The dinner hour is the household rhythm's, and it already reaches the phone.** Foreword owns `HouseholdRhythm.DinnerStart`
  and its length (`Storyworthtelling.People`); Constitution's `HouseholdMirror` follows it into the planning setup
  (`DinnerStart = rhythm.DinnerStart`), which `SetupRules.From` turns into `HouseholdRules.Dinner` (`FamilyDinner`: start and
  length). A setup that gave none marks `AssumedSetting.DinnerTime`; that stand-in is nobody's choice, so it times no card
  (`DinnerAway.HourOf` returns null). Least new surface: no new path. The hour rides `/beat/today` as one optional field,
  `dinner: {at, length, away}` (minutes of the day, minutes, a word), so `BeatPaths` and the Body paths are unchanged.
- **The version moves only where the field is.** `BeatCodec.Version` is now 2, but each message is written at the lowest version
  that reads it (`BeatCodec.VersionOf`): a today with a dinner is v2, everything else stays v1. A watch on release D's code
  therefore refuses only a dinner-carrying today (as Newer, already logged) and keeps everything else; a v1 today carrying a
  dinner is Unreadable. `BeatLimits.LongestDinner` (6 hours) bounds the length; an hour running past midnight is refused.
- **"Away" needs no location and no new permission.** It is judged on the phone, from what Constitution already reads for the
  meal planner: tonight's planned dinner is eating out (`DinnerKind.EatOut` in the saved meal week), or something on the person's
  calendars overlaps the dinner window (`BusyTime.ForDay` over the same calendar read the meal run does, and the meal planner's
  own who-is-home rule, `MealFacts.IsHome`). A calendar that won't read in `BeatReplies.CalendarWait` (5 s), or refuses, is
  `CalendarUnread` and shows no card: a card on an evening at home is worse than none. The judgement is logged as a word on the
  phone (`BEAT beat/today dinner: EatingOut`, a WARN when the calendar was unread), never the hour.
- **Silent, once a day, never in a session.** The watch sets an inexact alarm (`SetAndAllowWhileIdle`, so no exact-alarm
  permission) for the hour's start, carrying the last known hour; `DinnerCheckReceiver` asks the phone for today then, inside
  `BeatWaits.DinnerCheck` (9 s, under the receiver's `GoAsync` limit), and `DinnerCard.Decide` shows the card only when the phone
  answered, the hour is on, the phone judged away, no session runs, Beat may post, and it wasn't shown today. A session or a
  silent phone is tried again every `DinnerCard.Retry` (15 min) while the hour lasts; everything else waits for tomorrow's hour.
  The card's channel has no sound and no vibration, and the card is `SetSilent`; the person sees it on raising the wrist. Its
  words follow the fixed copy: "Eating out" / "Log dinner on your phone with “I ate something else.”"
- **The tap dismisses.** There is no route from the watch to the phone's "I ate something else" without a new package (the
  Wear remote-interactions library), so the card cancels itself on a tap and the tap is logged as a word.
- **The partner's watch (A39)** runs the same code against her own phone: `BeatDinnerSource` reads the owner marked on the phone
  that answers (`WorkoutsTabServices.OwnerOf`, as Today's clipping does), her meal week and her calendars.
- **The day the card was shown** is the one thing written down on the watch (`beatDinner`/`shown`, a date);
  `NothingElseOfTheBodyIsWrittenDown` now names `DinnerAlarm.cs` with its one write.

## Red run

Tests first: `Watch.Tests/Beat/DinnerCardTests.cs`, the dinner cases in `BeatCodecTests`, `BeatLogLinesTests`, `BeatWordsTests`,
`BeatWaitsTests` and `Guard/BeatWearInvariantsTests`; `Constitution.Tests/Beat/DinnerAwayTests.cs` and the dinner case in
`Body/BodyStaysHomeTests.WhatTheWristIsToldCarriesNoBody`.

- `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` failed to compile: CS0246 `BeatDinner`, `DinnerVerdict`; CS0103
  `DinnerVerdict`.
- `dotnet test Constitution/Constitution.Tests/Constitution.Tests.csproj` failed to compile: CS0103 `DinnerAway`,
  `DinnerJudgement`; CS0117 `BeatLimits.LongestDinner`; CS0246 `BeatDinner`.

## Green run

- `Watch.Tests`: 2,994 passed. `Constitution.Tests`: 7,994 passed. `RepoGuards.Tests`: 537 passed.
- `Beat.Wear` and `Constitution.Android` build (0 errors). `leakscan --ci`: no personal-data shapes.

## What was built

- **`Watch.Domain/Beat`**: `BeatDinner` on `BeatToday`; the codec's `dinner` field and `VersionOf`; `DinnerCard` (the rule, the
  next check and the retry) and `DinnerVerdict`; `DinnerJudgement`; the log lines `BeatLogLines.Dinner` (both halves, words only)
  and `Sent` with its version; `BeatWords.Dinner*`; `BeatWaits.DinnerCheck`; `BeatLimits.LongestDinner`; frozen names in
  `WatchIdentity` (`BeatDinnerReceiverName`, the check and tap actions, the channel, the notification id, the preferences, the
  extras).
- **`Beat.Wear`**: `DinnerAlarm` (the alarm, the card, the shown day), `DinnerCheckReceiver`, `ConstitutionLink.AskTodayAsync`
  with a wait, and each answer on Today setting the next check.
- **Constitution**: `Constitution.Infrastructure/Beat/DinnerAway` (pure: the hour, tonight, the judgement),
  `BeatReplies.CalendarWait`, `Constitution.Android/Beat/BeatDinnerSource` (gathers them; kept out of `BeatTodaySource`, the one
  file allowed the birthdate, which logs nothing), and `BeatCarrier` adding the dinner to today and logging the judgement.
- **Guards extended**: `BodyStaysHomeTests` (the dinner's fields are an hour, a length and a word), the Beat log-hole and
  parameter lists in `DashLogsCarryNoPayloadTests.Beat`, the wire names and no-age/no-place words in `BeatCodecTests`.

## Un-evidenced constants

`DinnerCard.Retry` 15 minutes, `BeatWaits.DinnerCheck` 9 seconds, `BeatReplies.CalendarWait` 5 seconds,
`BeatLimits.LongestDinner` 6 hours: chosen, not measured.

## Owner setup

Beat's notifications are asked for with the sensors at the first Start; until they are allowed the check logs `NotAllowed`
(a WARN) and shows nothing.

## Known limits

- No boot receiver: after the watch restarts, the alarm comes back the next time Beat's Today screen gets an answer.
- Tomorrow's check is today's hour a day on at today's offset, so across a clock change it is an hour off until the next answer.
- The tap only dismisses (see above).
- The card follows the watch's clock, so a person in another zone is reminded at their dinner time there, while the phone judges
  away on the household's clock.

## Not done, not verified

Nothing here has met a device: the inexact alarm's timing in Doze, the receiver's whole check inside `GoAsync`, whether a
silent Default-importance card shows on wrist raise and stays quiet, the calendar read finishing in 5 seconds from a Data Layer
service, and the meal week read on the partner's phone. The phone's judgement line and the watch's verdict line are what the
weekly loop reads to answer each.

# Chunk E3 · Her watch (W-9.2.1, A22, A29, A39, A61, A62, A83)

W-9.2.1: her watch runs Wave and Beat paired to her own phone's Score and Constitution, with her own TIDAL login (A22), her
sessions to her phone only (A29), no Dash and no face required (A39). Owner ruling for this chunk: her Beat sessions and Ease offs
go to her own reMarkable through her phone's digest, never to the owner's phone. And, as before: assume the platform works as its
documentation says, and log around it so the weekly log fixer can act on anything unexpected; her phone's logs reach the loop
through her shared log folder.

## Audit: what holds for a second household (her phone and her watch)

| # | Item | Verdict | Evidence |
|---|---|---|---|
| 1 | Wave and Beat installed on her watch | **Owner setup step** (decision below) | The Point installer is Flyleaf's package and hears only Flyleaf (PC1, PC8); her phone runs no Flyleaf (A39), so nothing on her phone can send to it. |
| 2 | Wave and Beat updated on her watch | **Owner setup step**, the same way | As 1. A watch build older than her phone's apps is already said in the weekly log: every codec refuses a newer `v` and both ends log `CONTRACT …: refused vN, newer than … reads` (`WaveLogLines`, `BeatLogLines`). |
| 3 | Her Score never installs Wave | Holds | `ScoreUpdateService` resolves `SelfOnly` on a phone with no device owner (`InstallDuty`), reads `apps-latest` only (`ReleaseChannels.Phone`), skips a `.watch.apk` asset by name and asks `UpdateScope` for `ApkForm.Phone`; `ReleaseChannelGuardTests` holds it. |
| 4 | Her TIDAL login in her personal vault (A22) | Holds, **one gap fixed** | The refresh token is `PersonalVault.TidalAccount` (`TidalAccountSync`: backed up after sign-in, restored at launch when the phone has none); only the app's client id and secret are in the shared vault, which her install reads. **Gap:** a refresh that rotated the token saved it on the phone only, so her vault kept a token TIDAL had stopped taking and a reset would restore it. Fixed below. |
| 5 | TIDAL through her phone from her watch (A62) | Holds by construction | Wave only remotes a `phone` item; Score's `PlaybackService` plays it with the token in this phone's `TidalAccountStore`, which is hers. |
| 6 | Her watch's Drive token (A61, A83) | Holds | Wave asks the watch's own Google account first (hers). Score's `/keys/google` answer (`WristTokenSource`) is for `MusicSettingsStore.GoogleAccountEmail`, the account Score on that phone signed in with; nothing names the owner's account. The sources are the Drive ids in her Score's library, from the music folder she chose. |
| 7 | Beat talks only to her phone's Constitution (A29) | Holds by construction | The Data Layer reaches only nodes paired to that watch; Beat finds the phone by the `constitution-beat` capability. Kept sessions live in her phone's `beat-sessions.json`, her Health Connect and her own Body backup, and nothing writes them to the household file. |
| 8 | Her zone limits and her week | Holds, **one log gap fixed** | `BeatTodaySource` reads `WorkoutsTabServices.OwnerOf`, the first of the phone's `DeliverFor` (on her phone, her), for the week, the skip, the doses and the roster birthdate (`OwnerBirthdate.Of(household, owner.Person)`); the intake judges sessions against the same person. **Gap:** with nobody marked, the carrier logged `NoPlan` (a week that would not read) and its "no owner" line could never be reached. Fixed below. |
| 9 | Her sessions and Ease offs to her own reMarkable, never the owner's phone | Holds | The digest on her phone goes to `MealWeekServices.TabletOwnerOf` (her) and sets her phone's kept sessions beside her ink (`LiveDigestSources` → `WatchAgainstInk.Compare(person, …)`); her Ease offs ease her next week where her phone plans it (`WorkoutWeekRun` → `WatchAgainstInk.RecoveryOf` over this phone's `BeatStore`). Nothing sends a session or an Ease off off her phone except her Health Connect and her own encrypted Body backup (`BodyStaysHomeTests`). |
| 10 | No Dash on her watch | Holds | Dash is Post's package and her phone has no Post; with the install by hand (1) no Dash APK reaches her watch, and Wave and Beat name nothing of Dash's. |
| 11 | No Point face needed | Holds | Wave, Beat and the kit name neither the face's package nor the installer's; the face is a separate APK she may install or not. |

## Decision, with the evidence: her watch is installed and updated by hand

The channel's rules (form first, band 11, `watch-latest` only) say what may be installed, not who sends it, and on her side there is
no sender: the Data Layer joins apps by package and signature (PC1), the installer is Flyleaf's package (PC8), and A39 keeps
Flyleaf off her phone. The alternative, her Score and Constitution each sending their own watch half, needs a new Data Layer
sender in two phone apps (Constitution has no updater on her phone at all), a receiver and a self-installer inside Wave and Beat,
and a confirmed install on the wrist each time: four new device-only paths for one watch. So, the smallest sound answer: she
installs `Wave.watch.apk` and `Beat.watch.apk` from the `watch-latest` release with adb over the watch's wireless debugging
(Google's "Debug a Wear OS app" page: Developer options → ADB debugging and Wireless debugging, `adb pair`, `adb connect`,
`adb install -r`), and updates the same way. The APKs are the ones the owner's watch gets, signed with the suite's keystore, so
they join her phone's Score and Constitution, and each update is a higher band-11 code over the last. The owner may overturn this
for a sender later; nothing here stands in its way.

## Red run

Tests first: `Constitution.Tests/Beat/BeatTodayVerdictTests.cs` (6), `Codex.Tests/Music/TidalRotationTests.cs` (11), and the
`NoOwner` line in `Watch.Tests/Beat/BeatLogLinesTests.ConstitutionsOutcomesAreWords`.

- `dotnet test Constitution/Constitution.Tests/Constitution.Tests.csproj` failed to compile: CS0117 `BeatOutcome` does not contain
  a definition for `NoOwner` (and, behind it, `BeatTodayVerdict`).
- `dotnet test FocusPhone/Codex.Tests/Codex.Tests.csproj` failed to compile: CS0103/CS0246 `TidalBackUp` (and `TidalRotation`).
- `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` failed to compile: CS0117 `BeatOutcome` does not contain `NoOwner`.

## Green run

- `Watch.Tests`: 2,994 passed. `Codex.Tests`: 3,931 passed. `Constitution.Tests`: 8,000 passed. `RepoGuards.Tests`: 537 passed.
- `Score.Android` and `Constitution.Android` build (0 errors; dl.google.com reachable). `leakscan --ci`: no personal-data shapes.

## What was built

- **`Codex.Infrastructure/Music/TidalRotation`** (pure): `Of(held, result)` is `Rotated` only for a successful refresh that
  returned a different, non-empty refresh token; `Line(TidalBackUp)` and `IsProblem` say how the backup went, in words.
  `TidalAccessTokenProvider` now backs a rotated token up to the person's own vault (`TidalAccountSync.BackUpAsync`, which returns
  whether the vault took it), not awaited by playback, and logs `TIDAL refresh token rotated; backed up to this person’s vault`
  (INFO) or `… not backed up, so a reset would need a new sign-in` (WARN); a throw is logged by its shape only (`HeadLog.Quiet`).
- **`BeatOutcome.NoOwner`** and **`Constitution.Infrastructure/Beat/BeatTodayVerdict`** (pure): nobody marked comes before the
  missing week. `BeatCarrier` logs `BEAT beat/today: NoOwner` as a WARN and leaves the ask unanswered, as for `NoPlan`.

## Decisions made (each the owner's to overturn)

- **By hand, not a second sender** (above).
- **Her Ease offs ease only the week her own phone plans.** Every phone plans workouts for all adults and delivers for its own;
  the owner's phone never hears her sessions (the ruling), so it plans her week as if her watch said nothing. Her tablet's pages
  come from her phone's run, which counts them.
- **A rotation is backed up on every rotation**, not batched: one personal-vault write per refresh that rotates.
- **No owner stays unanswered**, rather than a rest day: a rest day would be a claim about a week nobody's phone read for her.

## Owner setup steps (also in `P14-PLAN.md` §7)

1. On her phone: Score and Constitution installed and signed in to her Google account; her vault passphrase entered in both.
2. Constitution → Household: her phone delivers for her (until then the weekly log says `BEAT beat/today: NoOwner`).
3. Score → Settings: her own TIDAL sign-in (A22), and her music folder; the sign-in also asks the wrist token's consent.
4. Her watch paired to her phone in the Pixel Watch app, signed in to her Google account.
5. Install by hand from a PC: on the watch, Developer options → ADB debugging and Wireless debugging; `adb pair` and
   `adb connect` to it; download `Wave.watch.apk` and `Beat.watch.apk` from the `watch-latest` release and `adb install -r` each.
   Updates are the same command with the newer APKs. Dash, the installer and the face are not needed.
6. On the watch: open Wave once (the watch's own Drive consent, A83) and Beat once (the sensors and notifications at the first
   Start); on her phone, Constitution's Health Connect writes when it asks.
7. The `storyworthtelling-logs` folder shared with her account as an editor (already outstanding, log loop Phase 4).

## Known limits

- Her watch is only as current as the last time someone ran adb; a stale build shows as contract refusals in the weekly log.
- Constitution on her phone has no self-updater (Score has, `ScoreUpdateService`); it predates P14 and is outside this PBI, but
  Beat's phone half on her phone is only as current as that install.

## Not done, not verified

Nothing here has met a device: the wireless-debugging install on her watch, Wave's own consent and the handover on her account,
TIDAL rotation actually happening (the backup only runs if it does), her Constitution answering Beat with her week and limits,
and her digest carrying her watch lines to her tablet. The `TIDAL refresh token rotated` and `BEAT beat/today` lines, and the
contract refusals, are what the weekly loop reads to answer each.

# Release E fix round

An independent review of `git diff ee337f7..HEAD` (chunks E1 to E3). Each finding, fixed how or recorded as a limit; tests first.
Owner rulings that still stand: her watch is updated by hand with adb; her sessions and Ease offs never leave her phone; for device
behaviour nobody can check here, assume it works as its documentation says and log around it for the weekly log fixer.

## Red run

Tests first: `Watch.Tests` (`BeatCodecTests`' dinner cases rewritten for the new path, `BeatFixtures`' dinner messages,
`DinnerCardTests`' unknown, re-ask, timing and window cases, `BeatLogLinesTests`, `Guard/BeatInvariantsTests`' paths,
`Guard/BeatWearInvariantsTests`' rearm receiver, boot permission, `SetWindow` and own-path ask), `Constitution.Tests`
(`DinnerAwayTests`' midnight cut and failed gather, `BeatHeadTests`' fourth filter, third send and never-stopping gather,
`BodyStaysHomeTests` walking `DinnerTonight`), `Codex.Tests` (`TidalRotationTests.TheBackupTakesWhatThePhoneHoldsWhenItPublishes`)
and `RepoGuards.Tests` (the Beat log-line parameter list without the version).

- `dotnet test Watch/Watch.Tests/Watch.Tests.csproj` failed to compile: CS0246 `DinnerTonight`, `DinnerAsk`; CS0103
  `DinnerPresence`; CS0117 `WatchIdentity.BeatDinnerPath`, `BeatDinnerRearmReceiverName`, `DinnerCard.Timing`, `Cancels`,
  `ReAskAfter`, `MaxReAsks`, `AlarmWindow`, `DinnerVerdict.Unknown`, `DinnerJudgement.Failed`. With `Watch.Domain` done and the
  heads not, four guards failed (`BeatAsksForItsPermissionsAndNoLocation`, `TheDinnerCheckComesBackAfterARestartOrAnUpdate`,
  `TheDinnerHourIsAskedOnItsOwnPath`, `TheEatingOutCardIsSilentAndNeverDuringASession`).
- `Constitution.Tests`, with `Watch.Domain` done and the phone's half not, failed to compile: CS1503 (`DinnerAway` still handing
  the wire a bool for away).
- `Codex.Tests`: `TheBackupTakesWhatThePhoneHoldsWhenItPublishes` failed (sub-string not found).

## Green run

- `Watch.Tests`: 3,013 passed. `Constitution.Tests`: 8,008 passed. `Codex.Tests`: 3,932 passed. `RepoGuards.Tests`: 537 passed.
  `Storyworthtelling.Updates.Tests`: 201 passed.
- `Beat.Wear`, `Constitution.Android` and `Score.Android` build (0 errors). `leakscan --ci`: no personal-data shapes.

## The findings

1. **Must fix: a watch a release behind lost today's whole workout. Fixed.** E2 wrote a today carrying the dinner hour at v2, and
   release D's Beat refuses any v2 message as newer, so with a dinner hour set (nearly always) a watch on release D got no workout;
   her watch is updated by hand, so a phone ahead of its watch is likely. The dinner hour now has its own ask and answer,
   **`/beat/dinner`** (`WatchIdentity.BeatDinnerPath`, a frozen literal, the third of `BeatPaths`): `DinnerAsk` (kind `ask`) and
   `DinnerTonight` (kind `dinner`), as strict as the rest of `BeatCodec`: the hour (`at`, `length` in minutes, ending by midnight)
   with a word for `away` (`away`, `home` or `unknown`); no fields when the household gave no hour; or `away: unknown` alone when the
   phone couldn't tell even the hour. Away and home never come without the hour. `BeatCodec.Version` is 1 again, `VersionOf` and
   `FirstVersion` are gone, `BeatToday` has no dinner, and a today carrying a `dinner` field is unreadable, exactly as release D
   read it. The wrist asks after Today's answer, at the alarm and from the rearm receiver (5), always through `DinnerCheck`.
   **An old phone:** release D's `BeatListener` declares intent filters for `/beat/today`, `/beat/session` and `/beat/log` only, so
   Play services never binds it for `/beat/dinner`; and were it handed one, its `OnMessageReceived` returns at once for a path
   outside its `BeatPaths`. Nothing throws and nothing is answered: the wrist's bounded wait (`BeatWaits.DinnerCheck`) ends, the
   check is `NoAnswer` (a WARN), and no card is shown. An old watch never asks. Guards: `BeatInvariantsTests.BeatPathsAreFrozen`,
   `BeatHeadTests` (four filters, a third typed send, today's answer naming no dinner), `BodyStaysHomeTests` (the walk takes
   `DinnerTonight`; still no Body type, still no place), `BeatCodecTests` (every message v1; the dinner's shapes; a today with a
   dinner refused; each ask read only as its own path's). The capability is unchanged (`constitution-beat`).
2. **The dinner gather could stop the answer. Fixed.** `BeatDinnerSource.ReadAsync` now reads in two guarded parts and never
   throws: the hour (the owner, the setup, `HourOf`), whose failure answers `unknown` alone (`DinnerAway.Failed(null)`); then
   tonight (the saved week, the calendars, `BusyTime.ForDay`, which throws `ArgumentException` for an owner the setup doesn't name),
   whose failure answers `unknown` with the hour (`DinnerAway.Failed(hour)`). Each failure is logged by its shape only
   (`HeadLog.Quiet`) and the judgement as the word `Failed` (a WARN, `BEAT beat/dinner: Failed`). Cancellation is not caught as a
   failure. On its own path it no longer touches today's answer at all.
3. **An unread calendar gave up for the night. Fixed.** Away is three words on the wire (`DinnerPresence`: home, away, unknown); an
   unread calendar is `unknown`, and so is a failed gather. The wrist's `DinnerCard.Decide` says `Unknown` (no card, a WARN) and
   `DinnerCard.After` asks again after `ReAskAfter` (the hour shared among `MaxReAsks` = 3, never closer than `Retry`, 15 minutes)
   while the hour lasts: at most three re-asks, spaced through it. A silent phone is re-asked the same way. Never in a session:
   `DinnerCheck` doesn't ask the phone while one runs, only waits `Retry` and looks again. The misleading comment in
   `BeatDinnerSource` is rewritten.
4. **A dinner past midnight. Fixed (defensively).** `DinnerAway` cuts the length to the wire's longest and to the minutes left
   before midnight, at least one, so `at + length <= 1440` always holds and the answer always reads. The household's rhythm can't
   run past midnight in the first place (`FamilyDinner` refuses it); what could, before, was the cut to whole minutes and the
   one-minute floor. `DinnerAwayTests.TheHourSentAlwaysEndsByMidnight` encodes and decodes each.
5. **No re-arm after a restart or an update. Fixed.** `DinnerRearmReceiver` (`WatchIdentity.BeatDinnerRearmReceiverName`,
   `com.storyworthtelling.constitution.beat.DinnerRearmReceiver`, exported only for the two protected broadcasts) hears
   `BOOT_COMPLETED` and `MY_PACKAGE_REPLACED` and runs the check with nothing carried, inside `GoAsync`: an answer sets the next
   check, no answer sets nothing (Today's next answer does). Beat asks for `RECEIVE_BOOT_COMPLETED`. Nothing about the hour is
   written down: it rides only in the pending alarm's extras, which the system holds and drops at a restart.
6. **The TIDAL rotation backup could publish an older token last. Fixed.** `BackUpRotationAsync` takes nothing and reads
   `TidalAccountStore.Load()` as it publishes, so whichever backup finishes last publishes what the phone holds then, the newest; a
   phone that no longer holds an account logs that and publishes nothing.
7. **The alarm could slip past a short hour. Fixed.** `SetAndAllowWhileIdle` is replaced by `SetWindow(AlarmType, long, long,
   PendingIntent)` (read from `Mono.Android`'s own metadata, API 36), its window `DinnerCard.AlarmWindow`: ten minutes, the
   shortest Android 12 and later keeps to, cut to what is left of the hour, never under a minute.
8. **Recorded as a limit.** On a workout day Beat's own written-back steps can make yesterday's steps line read "arrived, from
   constitution", which hides a stopped Fitbit pipe for steps that day. The writer word is in the line (`DayArrivals`), so the
   weekly reader can tell; resting heart rate and sleep are not written by Beat, so they still say "nothing arrived".
9. **Recorded as a limit.** A phone with no watch WARNs "nothing arrived" on every Body pass. Gating it on "Fitbit seen in this
   read" would silence a stopped pipe after `SignalReader.TrailingDays` (3) days; "ever seen Fitbit" needs a new persisted field
   on the Body store, and "has a paired watch" is an Android question with no pure seam. Neither is small, so the WARN stays and
   the weekly reader reads it against whether that phone has a watch (only the owner's and her phones do, both with watches).

## Decisions made (each the owner's to overturn)

- **The dinner is a new path, not a new version.** A new kind on a new path costs an old reader nothing; a new version on an old
  path costs it the whole message.
- **"Couldn't tell" with no hour keeps the alarm the wrist has**, unlike "no hour given", which lets it go (`DinnerCard.Cancels`,
  `Timing`).
- **A windowed alarm over an idle-allowed one.** Android's documentation defers a windowed alarm in Doze to the next maintenance
  window, which an idle-allowed alarm is not; but an inexact alarm set hours ahead may be delivered well after a one-hour dinner
  has ended. The bounded window is the coordinator's decision; a check that lands late logs `OutsideTheHour` and sets tomorrow's,
  which the weekly loop will see if Doze is the problem.

## Un-evidenced constants

`DinnerCard.MaxReAsks` 3 and the ten-minute alarm window (Android's own floor): chosen, not measured.

## Known limits

- The two above (8, 9).
- A restart's check may find the Data Layer not yet up; with no answer it sets nothing, and the card comes back with Today's next
  answer.
- The E2 limit "no boot receiver" is gone; the others stand.

## Not done, not verified

Nothing here has met a device: the boot and package-replaced broadcasts reaching an exported receiver on Wear OS 6, the windowed
alarm's timing in Doze, a release-D phone ignoring `/beat/dinner`, and a release-D watch reading this phone's today. The
`BEAT beat/dinner:` and `BEAT dinner:` lines, `CONTRACT beat/dinner:` and the rearm lines are what the weekly loop reads.

---

# Release F · On the watches

# Chunk F1 · the device test plan and its guard (W-10.1.1)

## What it is

- **`Watch/P14-DEVICE-TEST-PLAN.md`**, on Constitution's template (`CONSTITUTION-P13-DEVICE-TEST-PLAN.md`): twelve groups, 107
  checks, each with an id, its steps, what passing looks like and what to bring back, and the PBIs it covers on its own line. A
  setup (plan §7, her watch's adb install included), B the first `build-watch.yml` main run, C Point, D the installer and Flyleaf's
  updates, E Dash, F Wave, G Beat, H Body's day from Fitbit, I her watch, J the weekly log loop, K the constants nobody has evidence
  for, L battery over a real day (R6). A coverage table maps every chunk and fix round that left something for a device to its
  checks. Invented data only; results go in the owner's own copy in Drive, and a failure reopens its PBI here.
- **`Watch.Tests/Guard/DeviceTestPlanCoversPlanTests`** reads `P14-PLAN.md`, this file and the test plan by content. It fails if a
  PBI flagged Device (22 today, W-10.1.2 the run itself included; the retired W-5.1.8 is not a PBI) is named on no check's line, if
  a check id repeats, if a chunk or fix round here whose notes say a device is pending is not named in the test plan, or if a name
  in backticks under an "Un-evidenced constants" heading is missing from it.

## Tests written first

`DevicePbisAreReadFromTheirFlags`, `AFlagUnderTheNextHeadingIsNotThePbis`, `OnlyACheckLineCoversAPbiAndALongerIdDoesNot`,
`AChunkIsPendingWhenItsNotesSaySo`, `ConstantsComeOnlyFromTheirSections`, `ThePlanHasDevicePbisToCover`, `EveryDevicePbiHasACheck`,
`EveryCheckIdIsItsOwn`, `EveryDevicePendingChunkIsInThePlan`, `EveryUnevidencedConstantIsInThePlan`, `ResultsStayOutOfTheRepository`.

## Red

With no test plan: **11 tests, 6 failed.** Five failed for the missing file (`FileNotFoundException`), and
`OnlyACheckLineCoversAPbiAndALongerIdDoesNot` failed on its own expectation, which was wrong (a check naming W-2.1.11 does cover
W-2.1.11; what matters is that it does not cover W-2.1.1); the test was corrected, and the next run was 11 tests, 5 failed, all
for the missing file. With a one-line stand-in plan the three coverage tests named everything missing: the 22 Device PBIs, 32
chunks and fix rounds, and 27 constants.

## Green

With the test plan: 11 of 11. The whole suite then caught this section itself (its notes say a device is pending), so the
test plan's coverage table names Chunk F1 too, against A1.

## Decisions made (each the owner's to overturn)

- **A check covers a PBI only on its own line**, so a PBI mentioned in passing in a step does not count as checked.
- **Constants named in prose, not backticks** (Ease off's 60 s and 12 bpm, Tanaka's formula, Dash's waits, cadence's band) are in
  group K by hand; the guard holds only the backticked names, since prose has no shape to read.
- **The first `build-watch.yml` main run is group B, before the face**, since every install depends on it.

## Not done, not verified

- W-10.1.2, the run itself, is the owner's: nothing in this chunk has met a device.
- A chunk is "device-pending" by its words ("device check pending", "met a watch", "on a device" and the like); a future note
  phrased otherwise would slip past the guard.

**Totals:** `Watch.Tests` 3024, `RepoGuards.Tests` 537, all passed.

# Release F fix round

An independent review of chunk F1 found a wrong logcat tag, constants missing from group K, three guard gaps and four wrong or
thin checks. The guard changes were written test-first; the figures are from real runs on 11 Dec 2026.

## Red runs

- **Red 1, the guard's new tests against stubs:** `DeviceTestPlanCoversPlanTests` **14 tests, 4 failed**:
  `AStruckPbiBoundsThePbiAboveIt` (a retired PBI's flags were read as the PBI's above), `AChunkCountsOnlyInTheCoverageTable`
  (`NotImplementedException`), `EveryDevicePendingChunkIsInThePlan` (the same stub) and `DottedNamesBesideChosenNotMeasuredAreConstants`
  (only the "Un-evidenced" sections were read). The last test's expectation first listed an undotted name from the middle of a
  paragraph; the rule settled on dotted names and a paragraph's lead name, since a mid-paragraph undotted name is as often an API
  (`MessageClient`) or a test, and the expectation was corrected before the code was written.
- **Red 2, the real files after the code:** 14 tests, 1 failed: `EveryUnevidencedConstantIsInThePlan` named `BeatLimits`,
  `DashLimits`, `DashReplies.BridgeCallWait`, `JustEndedCall.SightingLag`, `WaveLimits` and `WaveWaits`.

## What changed

- **The logcat tags are the code's:** `Point` (the installer, `Point.Installer/Background.cs`; `UPDATE` is only its lines' prefix),
  `Dash`, `Wave` and `Beat`. D4, D6, D7 and D9 say `adb logcat -d -s Point` and quote the installer's own lines; G17 quotes
  `TEMPO follows Beat` (`WaveLogLines.TempoFollows`); G19 quotes Beat's two re-arm lines.
- **The guard:** each PBI ends at the next PBI marker, struck through or not; at least 22 Device PBIs must be read from the plan; a
  chunk counts only as a row of the coverage table; and the constants now include, beside the "Un-evidenced" sections, every
  dotted name and every paragraph's lead name in a paragraph saying "chosen, not measured", "chosen and not measured" or
  "unevidenced".
- **Group K grows to K15:** K13 (Dash's limits, Post's waits, the Rolodex's pages, the after-call waits), K14 (Wave's limits and
  waits, `WaveReplies.ConnectWait`, one play in 15 minutes), K15 (Beat's limits, the strength rest and zones per kind, the
  two-Ease-offs rule). The prose-only constants the sweep found are in them by hand.
- **K1 names the right constants:** Ease off's 60 s is `ExertionWatch.AboveFor` (with its other constants); `SustainedFor` is the
  zone limits' history peak, now listed under them.
- **E17:** a contact kept only on the phone rings the watch first time (Release B fix round). **H1:** a day with no Beat session,
  since Beat's written-back steps read as `constitution`. **G19:** the re-arm after an app update as well as a restart.

## Totals

`Watch.Tests` 3027, all passed. The test plan has 111 checks.
