using System.Text.Json;
using System.Text.Json.Serialization;

namespace Storyworthtelling.Voice.Secrets;

// The single cross-app secrets vault: every com.storyworthtelling app's keys and durable "magic strings"
// in one record, serialized to JSON, encrypted (see SecretsCrypto), and stored as ONE file in the owner's
// Google Drive (DriveSecretsVaultStore). It exists so the FocusPhone cutover's factory reset — which wipes
// every on-device store — no longer means re-entering every credential by hand: after the reset the owner
// enters one passphrase per app and each app restores its own section from Drive.
//
// Each app owns exactly one section. Publishing is a per-section merge (load the vault, replace only your
// section with `with`, save) so one app's write never clobbers another's. Reading takes only your section.
// Sections carry empty defaults so a vault that has only ever been written by one app still round-trips.
public sealed record SecretsVault
{
    public ClaudeSecrets Claude { get; init; } = new();
    public GeminiSecrets Gemini { get; init; } = new();
    public PlaidSecrets Plaid { get; init; } = new();
    public NytSecrets Nyt { get; init; } = new();
    public RemarkableSecrets Remarkable { get; init; } = new();

    // Foreword's own Anthropic key for handwriting extraction, separate from the shared Claude voice key.
    //
    // The WIRE KEY stays "DailyLoader" and always will. There is no naming policy (the only other
    // [JsonPropertyName] here is Pulp's, below), so a property name here is literally the key written to the
    // owner's Drive — renaming it would make every existing vault deserialise this section to its
    // empty default, silently, on every phone at once. The calendar mapping JSON is the reason that
    // would hurt: it lives in the vault precisely because it is tedious to reconstruct by hand.
    [JsonPropertyName("DailyLoader")]
    public ForewordSecrets Foreword { get; init; } = new();

    public GmailSecrets Gmail { get; init; } = new();

    // The FocusPhone launcher's GitHub token for the self-update channel.
    public string GitHubUpdateToken { get; init; } = string.Empty;

    public MusicSecrets Music { get; init; } = new();

    // Google Maps Platform. ONE key, because Maps Platform bills a project rather than a product:
    // routes, weather, pollen and air quality are the same credential with different APIs enabled on
    // it. Four fields would invite four places to paste the same string and three of them to go
    // stale. The house is here beside it because it is the other thing every one of those calls
    // needs — where the family's day starts, and where the weather is.
    public MapsSecrets Maps { get; init; } = new();

    // Score's TIDAL APP credentials — the registered developer app, which is one thing
    // the household owns however many people listen. The per-person half of TIDAL (the
    // refresh token that carries someone's subscription) is deliberately NOT here: see
    // PersonalVault.
    public TidalSecrets Tidal { get; init; } = new();

    // Score's MusicKit key: one Apple developer membership for the household, so one key, whoever listens. The person's own
    // half (their Apple Music sign-in) is in PersonalVault, as TIDAL's is. The WIRE KEY is this property's name, frozen.
    public AppleMusicSecrets AppleMusic { get; init; } = new();

    // Pulp's three household API keys: the streaming-availability lookups (what is on which of the
    // household's services), the rating chip, and the trailers and league highlights. Household
    // facts, not per-person ones — one key per service however many people watch — so they live
    // here rather than in PersonalVault.
    //
    // The WIRE KEY is "Pulp" and is frozen, pinned with [JsonPropertyName] for the same reason as
    // Foreword's section above: with no naming policy a property name is the key written to Drive,
    // so renaming the property would load every existing vault's section as empty, silently.
    [JsonPropertyName("Pulp")]
    public PulpSecrets Pulp { get; init; } = new();

    // Constitution's one shared fact: the household's Sleep Number login. One bed account serves both
    // adults, so it is a household fact and lives here. Per-install facts (Health Connect choices, the
    // work schedule) are NOT here — restored from the first phone onto the second they would be
    // Foreword Release I's bug again — they belong in PersonalVault.
    //
    // The WIRE KEY is "Constitution" and is frozen, pinned with [JsonPropertyName] for the same reason
    // as Foreword's and Pulp's sections above: with no naming policy a property name is the key written
    // to Drive, so a rename would load every existing vault's section as empty, silently.
    [JsonPropertyName("Constitution")]
    public ConstitutionSecrets Constitution { get; init; } = new();

    // Binding's way to the house's things: what its makers' accounts hand over once. The household's, so both phones work the
    // same house. The WIRE KEY is "Binding" and is frozen, pinned for the same reason as the sections above.
    [JsonPropertyName("Binding")]
    public BindingSecrets Binding { get; init; } = new();

    // Stable Drive file ids for the suite's well-known JSON files (voice profile/config, this vault, taste
    // profile, audio library), keyed by file name. Lets those files be MOVED in Drive without breaking the
    // apps (thread #13): the app resolves by remembered id first, falling back to a name search. Cross-app,
    // not owned by any one section.
    public IReadOnlyDictionary<string, string> DriveFileIds { get; init; } = new Dictionary<string, string>();

    // The account that first published to this vault, and therefore the only one that
    // writes it. Stamped by VaultOwnership.Claim on the first publish; every other
    // install compares itself against this and settles for reading. Empty on a vault
    // written before ownership existed, which reads as unclaimed — the owner's phone
    // is the one that publishes most, so it takes it back on the next save.
    public string OwnerAccount { get; init; } = string.Empty;

    /// <summary>The vault layout this build writes. A file with a higher number is refused, never written over.</summary>
    /// <summary>
    /// The last verdict on each shared credential (Claude, Gemini, reMarkable), so a refusal one app saw reaches the
    /// others (audit 11 §13). Each entry names the value it was about by fingerprint; see <see cref="VaultKeyHealth"/>.
    /// </summary>
    public IReadOnlyDictionary<string, SharedKeyHealth> KeyHealth { get; init; } = new Dictionary<string, SharedKeyHealth>();

    public const int CurrentSchema = 1;

    /// <summary>The layout the file was written in; absent in files from before there was one, which read as 1.</summary>
    public int Schema { get; init; } = CurrentSchema;

    /// <summary>
    /// Whatever a newer app wrote that this build does not know, kept and written back unchanged, so an older
    /// app's save never erases another app's newer section or field (contracts H1).
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    public static SecretsVault Empty { get; } = new();
}

// The other vault: one file per PERSON, in that person's own Drive, holding the
// credentials that are theirs rather than the household's.
//
// It exists because the shared vault is exactly that — shared — and some credentials
// must not be. A TIDAL refresh token carries one member's Family entitlement; sharing
// it would put both installs on one membership and back into the single-stream problem
// Family was bought to solve, and it would mean either person's sign-out silently
// signing the other out too.
//
// Same shape and same crypto as SecretsVault, deliberately: one passphrase, one
// envelope format, one thing to understand. What differs is only where the file lives
// and who may write it — the shared vault is read-only on the second install, this one
// is not.
public sealed record PersonalVault
{
    // Whose listening account this install signs in as. The refresh token is what
    // survives a factory reset, exactly as RemarkableSecrets.DeviceToken does for the
    // tablet — without it the owner signs in again on a fresh phone, with it they do
    // not.
    public TidalAccount TidalAccount { get; init; } = new();

    // This person's Apple Music sign-in, for the same reason and with the same life. The WIRE KEY is this property's name,
    // frozen.
    public AppleMusicAccount AppleMusicAccount { get; init; } = new();

    // Which of the household's columns this install belongs to, as the word rather than the number
    // — the same lesson the calendar mapping learned, and for the same reason: a stored enum that
    // serialises as an index is one reordering away from meaning somebody else.
    //
    // It is here rather than in the shared vault because it is the one fact that MUST differ
    // between the two installs. In the shared file it would be restored from the first phone onto
    // the second, and its owner's handwriting would start filing under somebody else's name.
    public string OwnerColumn { get; init; } = string.Empty;

    // The photo mark an install once signed its documents with, as a base64 PNG. No longer written:
    // documents now carry the owner's drawn mark (Storyworthtelling.Paper.OwnersMark). Kept, like
    // OwnerColumn above (Foreword now infers that instead of storing it), so a file already in
    // somebody's Drive still round-trips.
    public string OwnerPhoto { get; init; } = string.Empty;

    // Foreword's calendar choices: the columns this account prints, which calendar feeds which, the
    // words and addresses that route to each person, and the work blocks. They are this account's
    // own — another account on the same household sets up its own — so they are kept here, in this
    // person's Drive, rather than in the shared vault, whose copy only ever held the first install's.
    // Stored as the same JSON the app keeps on the phone, so restoring is a copy, not a translation.
    public string CalendarMappingJson { get; init; } = string.Empty;

    public string WorkScheduleJson { get; init; } = string.Empty;

    /// <summary>Where this account is in its own reading of the Bible (Foreword's OwnReadingState).</summary>
    public string OwnReadingJson { get; init; } = string.Empty;

    // Constitution's Health Connect choices: which signals this person agreed to share with the app.
    // A per-install fact, so it is here and never in the shared vault — restored from the first phone
    // onto the second it would hand one adult's choices to the other. Stored as the same JSON the app
    // keeps on the phone, so restoring is a copy. The WIRE KEY is this property's name, with no naming
    // policy, so it is frozen from the day it is first written.
    public string HealthConnectChoicesJson { get; init; } = string.Empty;

    // Constitution's bed side: which side of the household's Sleep Number bed is this person's, as the
    // word "left" or "right", or "none" when they chose the bed is not theirs to read. Empty means never
    // chosen. The household shares one bed login, so the side is the one fact that must differ between
    // the two installs: here it is per person, and never in the shared vault. The WIRE KEY is this
    // property's name, with no naming policy, so it is frozen from the day it is first written.
    public string SleeperSide { get; init; } = string.Empty;

    /// <summary>The layout this build writes; a personal vault with a higher number is refused.</summary>
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;

    /// <summary>
    /// Whatever a newer app wrote that this build does not know, kept and written back unchanged, so an older
    /// app's save never erases another app's newer section or field (contracts H1).
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    public static PersonalVault Empty { get; } = new();
}

// One person's TIDAL sign-in. UserId is kept beside the token because a token alone
// cannot tell you who it belongs to, and an install that cannot name its own account
// cannot say anything useful when the sign-in stops working.
public sealed record TidalAccount(string UserId = "", string RefreshToken = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// One person's Apple Music sign-in: the token Apple gave them for Score, and the country their subscription is in.
public sealed record AppleMusicAccount(string UserToken = "", string Storefront = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// The shared Claude/Anthropic key that drives the owner's-voice messaging across every app. Canonical
// source of truth once the vault is live (replaces the plaintext storyworthtelling-voice-config.json).
public sealed record ClaudeSecrets(string ApiKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record GeminiSecrets(string ApiKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Plaid's app credentials plus the per-institution access tokens, which are generated on-device by the
// Hosted-Link flow and otherwise lost on a reset (each bank would have to be re-linked by hand).
public sealed record PlaidSecrets(
    string ClientId = "",
    string Secret = "",
    string Environment = "sandbox")
{
    public IReadOnlyList<PlaidItem> Items { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// One connected Plaid Item (= one bank login): the long-lived access token, its item id, and the display
// name, mirroring the fields Ledger keeps on Ledger.Domain.Model.Institution.
public sealed record PlaidItem(string ItemId = "", string AccessToken = "", string Name = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record NytSecrets(string SessionCookie = "", string ApiKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// The Maps Platform key and the household's address. Coordinates rather than only the address
// because the weather, pollen and air-quality APIs take a point and the Routes API takes text: the
// address is what a drive is measured from, the point is what the forecast is for.
public sealed record MapsSecrets(
    string ApiKey = "",
    string HomeAddress = "",
    double HomeLatitude = 0,
    double HomeLongitude = 0)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record RemarkableSecrets(string DeviceToken = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Foreword's handwriting Anthropic key, the API.Bible key its reading plan's words come through, plus the owner-authored calendar mapping JSON (a magic string
// that is tedious to reconstruct by hand). Written to Drive under the key "DailyLoader" — see above.
public sealed record ForewordSecrets(string AnthropicApiKey = "", string CalendarMappingJson = "", string ApiBibleKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// The FocusPhone Communication head's Gmail credentials: address, the IMAP/SMTP app password, and the
// Messages-for-Web (gmbridge) session blob, which is generated by pairing and otherwise lost on a reset.
public sealed record GmailSecrets(string Address = "", string AppPassword = "", string BridgeSession = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// The FocusPhone Audio head's chosen music Drive-folder id.
public sealed record MusicSecrets(string FolderId = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Score's TIDAL app credentials: the registered developer app's id and secret. These
// identify the SOFTWARE, not a listener — TIDAL's own Credentials model draws the same
// line, carrying a clientId always and a userId only once somebody has signed in.
//
// The app is free and shared; the subscription is not. So this section holds only the
// half that is genuinely common to both installs, and the refresh token that carries a
// person's Family membership lives in their own PersonalVault.
public sealed record TidalSecrets(
    string ClientId = "",
    string ClientSecret = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Score's MusicKit key from the owner's Apple Developer membership: the team, the key's id, and the text of the .p8 file.
// Score signs its own developer token with it and never keeps it on the phone.
public sealed record AppleMusicSecrets(string TeamId = "", string KeyId = "", string PrivateKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Pulp's household API keys: the streaming-availability service and the video service for trailers
// and league highlights. OmdbKey is retired (Pulp's D374: ratings need no key now) and kept only so a
// vault written before it still round-trips; Pulp writes back whatever it holds. Written to Drive under the
// key "Pulp", with these three inner names exactly — see above.
public sealed record PulpSecrets(
    string StreamingAvailabilityKey = "",
    string OmdbKey = "",
    string YouTubeKey = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Constitution's household Sleep Number login: the account's sign-in name (an email address) and its
// password. Written to Drive under the key "Constitution", with these two inner names exactly — see above.
public sealed record ConstitutionSecrets(
    string SleepNumberLogin = "",
    string SleepNumberPassword = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

// Binding's Smart Life half: the household's own Tuya developer project, the data center it turned out to be in, and the key
// each thing answers to. The keys are kept as well as the codes, since Tuya's trial ends and the keys don't.
public sealed record BindingSecrets(string TuyaAccessId = "", string TuyaAccessSecret = "", string TuyaCenter = "")
{
    public IReadOnlyList<TuyaThingSecret> TuyaThings { get; init; } = [];

    /// <summary>When Tuya was last asked, so a phone takes the later of its own copy and this one.</summary>
    public DateTimeOffset TuyaAskedAt { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed record TuyaThingSecret(string Id = "", string Key = "", string Name = "", string Kind = "")
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

/// <summary>One shared credential's last verdict, and a fingerprint of the value it was about (never the value).</summary>
public sealed record SharedKeyHealth(
    Storyworthtelling.Voice.Health.CredentialStatus Status, string Message, DateTimeOffset CheckedAtUtc, string Fingerprint)
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}
