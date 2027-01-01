using System.Drawing;
using System.Text.Json;

namespace DemoView;

// What is remembered between two runs. Paused and hidden are left out on
// purpose: the program must never start with a black or missing picture.
public sealed record Settings
{
    public double Zoom { get; init; } = 1;
    public bool LockMouse { get; init; } = true;
    public int Smooth { get; init; } = 2;          // index in Motion.Levels
    public bool QuietZone { get; init; } = true;
    public bool KeepAwake { get; init; } = true;
    public string? ExtraScreen { get; init; }      // the monitor's id; null = the first one found
    public bool Ring { get; init; } = true;        // around the mouse, for the audience
    public bool Clicks { get; init; } = true;
    public int MarkColor { get; init; }            // index in MarkStyle.Colors
    public Dictionary<string, string>? Keys { get; init; } // changed hotkeys only: see Shortcuts
    public string? Microphone { get; init; }       // its id; null = the one Windows uses, "" = no sound
    public int Video { get; init; }                // index in Recording.BitRates
    public string BreakText { get; init; } = UsualBreakText; // what the audience sees during a break
    public string? BreakPicture { get; init; }     // a file, shown in place of the words; null = none
    public bool Mirror { get; init; }
    public int MirrorOpacity { get; init; } = 100; // per cent
    public bool MirrorVideo { get; init; } = true; // while a video has a picture of its own: that one
    public int[]? MirrorBounds { get; init; }      // x, y, width, height; null = the usual place

    public const string UsualBreakText = "พักสักครู่";
    public const int LongestBreakText = 300;

    // Without words the audience would see an empty screen.
    public static string BreakTextOr(string? text) => string.IsNullOrWhiteSpace(text) ? UsualBreakText
        : text.Length > LongestBreakText ? text[..LongestBreakText] : text.Trim();

    static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    // The file may have been edited by hand: values out of range are corrected.
    // Throws JsonException when it is not readable at all.
    public static Settings FromJson(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json) ?? new Settings();
        return s with
        {
            Zoom = s.Zoom == ViewMath.Whole ? ViewMath.Whole : ViewMath.ZoomSteps.MinBy(z => Math.Abs(z - s.Zoom)),
            Smooth = Math.Clamp(s.Smooth, 0, Motion.Levels.Length - 1),
            MarkColor = s.MarkColor >= 0 && s.MarkColor < MarkStyle.Colors.Length ? s.MarkColor : 0,
            Video = s.Video >= 0 && s.Video < Recording.BitRates.Length ? s.Video : 0,
            BreakText = BreakTextOr(s.BreakText),
            BreakPicture = string.IsNullOrWhiteSpace(s.BreakPicture) ? null : s.BreakPicture,
            MirrorOpacity = (int)Math.Round(Math.Clamp(s.MirrorOpacity, 40, 100) / 10.0) * 10,
            MirrorBounds = s.MirrorBounds is [_, _, > 0, > 0] ? s.MirrorBounds : null,
        };
    }

    // Which of the extra screens: the wanted one, or the first while that one
    // is not connected. -1 = there is none.
    public static int Pick(IReadOnlyList<string?> connected, string? wanted)
    {
        if (wanted != null)
            for (var i = 0; i < connected.Count; i++) if (connected[i] == wanted) return i;
        return connected.Count > 0 ? 0 : -1;
    }

    // The same window with another height, for a picture of another shape. In
    // the lower half of the screen its lower edge stays, so that it does not
    // run off the screen.
    public static Rectangle WithHeight(Rectangle window, int height, Rectangle area)
    {
        var low = window.Y + window.Height / 2.0 > area.Y + area.Height / 2.0;
        return Inside(new Rectangle(window.X, low ? window.Bottom - height : window.Y, window.Width, height), area);
    }

    // The whole window inside the area, moved and shrunk no more than needed.
    public static Rectangle Inside(Rectangle window, Rectangle area)
    {
        var w = Math.Min(window.Width, area.Width);
        var h = Math.Min(window.Height, area.Height);
        return new Rectangle(
            (int)Math.Clamp((long)window.X, area.X, area.Right - w),
            (int)Math.Clamp((long)window.Y, area.Y, area.Bottom - h), w, h);
    }
}
