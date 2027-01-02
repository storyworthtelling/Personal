using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>
/// A Tuya device's numbered data points, read as a light or a plug. Plugs and older lights start at 1, and newer lights at 20,
/// where brightness runs to 1,000 and a color is written as hue, saturation and value in hex.
/// </summary>
internal static class TuyaPoints
{
    private const string Colored = "colour"; // not copy: a word on the wire
    private const int WarmestKelvin = 2700;
    private const int CoolestKelvin = 6500;

    public static ThingKind Kind(JsonObject points) =>
        points.ContainsKey("20") || (points.ContainsKey("1") && Word(points["2"]) is "white" or Colored) ? ThingKind.Light : ThingKind.Plug;

    public static ThingState? State(JsonObject points)
    {
        if (Flag(points["20"]) is { } on)
        {
            var colored = Word(points["21"]) == Colored;
            return new ThingState(
                on,
                colored ? null : Percent(points["22"], 10, 1000),
                colored ? null : Number(points["23"]) is { } warmth
                    ? WarmestKelvin + ((CoolestKelvin - WarmestKelvin) * warmth / 1000)
                    : null,
                colored ? Color(Word(points["24"])) : null);
        }

        return Flag(points["1"]) is { } plug
            ? new ThingState(plug, Kind(points) == ThingKind.Light ? Percent(points["3"], 25, 255) : null)
            : null;
    }

    /// <summary>The points that carry a change out. A plug, which has no brightness, is only switched.</summary>
    public static JsonObject Change(ThingChange change, ThingKind kind, bool older = false)
    {
        var points = new JsonObject();
        var bright = change.Brightness is { } percent ? Math.Clamp(percent, 1, 100) : (int?)null;
        if (kind != ThingKind.Light || older)
        {
            if (change.On is { } on)
            {
                points["1"] = on;
            }

            if (kind == ThingKind.Light && change.On is not false && bright is { } level)
            {
                points["3"] = 25 + (230 * level / 100);
            }

            return points;
        }

        if (change.On is false)
        {
            points["20"] = false;
            return points;
        }

        points["20"] = true;
        if (change.Color is { } color)
        {
            points["21"] = Colored;
            points["24"] = Spell(color, bright ?? 100);
        }
        else if (change.Kelvin is not null || bright is not null)
        {
            points["21"] = "white";
            if (bright is { } level)
            {
                points["22"] = Math.Max(10, level * 10);
            }

            if (change.Kelvin is { } kelvin)
            {
                points["23"] = Math.Clamp((kelvin - WarmestKelvin) * 1000 / (CoolestKelvin - WarmestKelvin), 0, 1000);
            }
        }

        return points;
    }

    private static string Spell(LightColor color, int percent)
    {
        double red = color.Red / 255.0, green = color.Green / 255.0, blue = color.Blue / 255.0;
        var most = Math.Max(red, Math.Max(green, blue));
        var spread = most - Math.Min(red, Math.Min(green, blue));
        var hue = spread == 0 ? 0
            : most == red ? 60 * (((green - blue) / spread) + 6) % 360
            : most == green ? 60 * (((blue - red) / spread) + 2)
            : 60 * (((red - green) / spread) + 4);
        var saturation = most == 0 ? 0 : spread / most * 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(hue) % 360:x4}{(int)Math.Round(saturation):x4}{percent * 10:x4}");
    }

    private static LightColor? Color(string? words)
    {
        if (words is not { Length: 12 }
            || !int.TryParse(words.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hue)
            || !int.TryParse(words.AsSpan(4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var saturation))
        {
            return null;
        }

        // At full value: how bright it is belongs to the brightness, not the color.
        byte Part(int offset)
        {
            var place = (offset + (hue / 60.0)) % 6;
            return (byte)Math.Round(255 * (1 - (saturation / 1000.0 * Math.Clamp(Math.Min(place, 4 - place), 0, 1))));
        }

        return new LightColor(Part(5), Part(3), Part(1));
    }

    private static int? Percent(JsonNode? point, int least, int most) =>
        Number(point) is { } value ? Math.Clamp((int)Math.Round(100.0 * (value - (least == 25 ? least : 0)) / (most - (least == 25 ? least : 0))), 1, 100) : null;

    private static bool? Flag(JsonNode? point) => point is JsonValue value && value.TryGetValue(out bool flag) ? flag : null;

    private static int? Number(JsonNode? point) => point is JsonValue value && value.TryGetValue(out int number) ? number : null;

    private static string? Word(JsonNode? point) =>
        point is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
