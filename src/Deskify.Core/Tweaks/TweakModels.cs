using System.Globalization;

namespace Deskify.Core.Tweaks;

public enum TweakSettingKind { Toggle, Number, Choice }

public enum NumberUnit { None, Pixels, Milliseconds, Percent }

public sealed record TweakOption(string Value, string Title);

public sealed record TweakSetting(string Key, string Title, TweakSettingKind Kind, string Default, string Description = "")
{
    public int Min { get; init; }
    public int Max { get; init; } = 100;
    public int Step { get; init; } = 1;
    public NumberUnit Unit { get; init; }
    public IReadOnlyList<TweakOption> Options { get; init; } = [];

    public string? Normalize(string? value)
    {
        if (value is null) return null;
        switch (Kind)
        {
            case TweakSettingKind.Toggle:
                return bool.TryParse(value, out var b) ? (b ? "true" : "false")
                    : value == "1" ? "true" : value == "0" ? "false" : null;
            case TweakSettingKind.Number:
                return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= Min && n <= Max
                    ? n.ToString(CultureInfo.InvariantCulture) : null;
            case TweakSettingKind.Choice:
                return Options.Any(o => o.Value == value) ? value : null;
            default:
                return null;
        }
    }
}

public sealed record TweakDefinition(
    string Id,
    string Title,
    string Summary,
    string Glyph,
    string TestedVersion,
    bool Windows11Only,
    IReadOnlyList<TweakSetting> Settings)
{
    public TweakSetting? Find(string key) => Settings.FirstOrDefault(s => s.Key == key);
    public IReadOnlyDictionary<string, string> Defaults => Settings.ToDictionary(s => s.Key, s => s.Default);
}

public sealed record TweakState(bool Installed, bool Enabled, string? Version, IReadOnlyDictionary<string, string> Settings)
{
    public static TweakState Missing(TweakDefinition d) => new(false, false, null, d.Defaults);
}

public sealed record TweakChange(string TweakId, bool? Enabled, Dictionary<string, string> Settings);

public enum BackendAvailability { Ready, NotInstalled, Unsupported, Error }

public sealed record BackendStatus(BackendAvailability Availability, string? Version, bool Running, string? Location, string Message)
{
    public bool IsReady => Availability == BackendAvailability.Ready;
}

public enum ApplyOutcome { Applied, Cancelled, Failed }

public sealed record ApplyResult(ApplyOutcome Outcome, string Message, string? UndoFile = null);
