# Codex.Tidal.Binding

TIDAL's Player SDK, bound for Score.

## Why a binding exists at all

Playback has to go through TIDAL's own unmodified Player module — that is the only
sanctioned route, and TIDAL rejects quota requests that work around it. The module is
Kotlin, published to Maven Central as `com.tidal.sdk:player`, so reaching it from a
.NET-for-Android head means a binding project.

## What is bound, and what deliberately is not

Two entry points are meant to be bound: **`player`** (playback) and **`auth`** (sign-in).
The SDK takes in every file under `Jars/` as bound by itself, so only
`<AndroidLibrary Update="…" Bind="false" />` leaves one out of C#; the older
`Include="…" Bind="false"` lines add a second copy of the item and the module is bound
anyway (Score now uses types from some of them, such as `IEventSender`).

## What the player needs at runtime

An `.aar` lists its dependencies in its `.pom` and nothing reads that here, so a missing
library is not a build error: the player dies on the phone at the first class it can't
find. Until 26 Dec 2026 Score's APK lacked Retrofit, HLS, DASH, Media3's OkHttp source,
Kotlin's JSON and TIDAL's own `tidalapi`, so the player never constructed. What NuGet
carries is a package in `Score.Android.csproj`; the rest is in `Jars/`.
`.github/scripts/check-tidal-runtime.py <apk> FocusPhone/Codex.Tidal.Binding/Jars` proves
the set against a built APK, and both builds that make one run it.

Media3 in Score is held at 1.5, the version the player is compiled against: 1.6 dropped
a constructor it calls and 1.9 changed the DRM callback it implements.

`Transforms/Metadata.xml` removes one package, `com.tidal.sdk.player.events.model` —
TIDAL's playback telemetry. Its models are a Kotlin sealed hierarchy whose members
narrow their inherited return types, which Java's generics express and C#'s override
rules cannot; every error the first build produced was in that one package. Removing it
takes it out of the *generated C#* only. The classes remain in the packaged .aar and
the SDK reports its telemetry at runtime as its terms require — a binding decision, not
a modification of the player.

## Why the artifacts are committed

The files in `Jars/` total about 8 MB (`tidalapi` is 6 of them). They are committed rather than
restored at build time because the player modules are versioned in lockstep (all at
0.0.71) and a build that silently resolved a different version of a transitive module
would fail as a crash on the phone rather than as a red build.

## What this does not answer

The binding compiling proves the API is reachable from C#. It proves nothing about
playback. Two questions are settled — the SDK pulls in **no Play Services**, and it is
built on **Media3/ExoPlayer**, the same player Score already runs, which is what makes
one media session across a merged library plausible. What remains is whether a
developer app can actually stream, which only a real call answers.

## Upgrading

Bump the version in `Codex.Tidal.Binding.csproj`, re-download every `com.tidal.sdk`
artifact at the matching version (`tidalapi` at the one its `.pom` names), and rebuild.
Run `check-tidal-runtime.py` on the APK, and check which Media3 the new `.pom` asks for. Expect the metadata transform to need
revisiting: the removed package is where TIDAL's own model churn lands.
