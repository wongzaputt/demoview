namespace DemoView;

// A key combination that works anywhere in Windows, as "Ctrl+Alt+H".
public readonly record struct Chord(bool Ctrl, bool Alt, bool Shift, int Key)
{
    // The keys that can be chosen: name, virtual key code, and the same key on
    // the number pad (0 = none). Not F12: Windows keeps it for debuggers.
    public static readonly (string Name, int Code, int Twin)[] KeyNames =
    [
        .. Enumerable.Range('A', 26).Select(c => (((char)c).ToString(), c, 0)),
        .. Enumerable.Range(0, 10).Select(n => (n.ToString(), '0' + n, 0x60 + n)),
        .. Enumerable.Range(1, 11).Select(n => ("F" + n, 0x6F + n, 0)),
        ("+", 0xBB, 0x6B), ("-", 0xBD, 0x6D),
        ("Up", 0x26, 0), ("Down", 0x28, 0), ("Left", 0x25, 0), ("Right", 0x27, 0), ("PageUp", 0x21, 0), ("PageDown", 0x22, 0),
    ];

    public int Twin { get { var key = Key; return KeyNames.FirstOrDefault(k => k.Code == key).Twin; } }

    // Two of the three, Ctrl among them: a single one would take ordinary keys
    // away from every program, and Alt+Shift changes the keyboard language.
    public bool Allowed { get { var key = Key; return Ctrl && (Alt || Shift) && KeyNames.Any(k => k.Code == key) && !Reserved; } }

    // Ctrl+Alt+Q: another program of the owner, which may not be running now.
    public bool Reserved => this == new Chord(true, true, false, 'Q');

    // Shortcuts inside programs (Ctrl+Shift+S and so on). Windows cannot tell
    // who uses them, and they stop working there while this program runs.
    public bool OftenUsedInPrograms => Ctrl && Shift && !Alt;

    public override string ToString()
    {
        var key = Key;
        return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + KeyNames.FirstOrDefault(k => k.Code == key).Name;
    }

    // Null when it is not a combination that may be used.
    public static Chord? Parse(string? text)
    {
        var rest = text ?? "";
        bool Take(string name)
        {
            if (!rest.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return false;
            rest = rest[name.Length..];
            return true;
        }
        var (ctrl, alt, shift) = (Take("Ctrl+"), Take("Alt+"), Take("Shift+"));
        var key = KeyNames.FirstOrDefault(k => k.Name.Equals(rest, StringComparison.OrdinalIgnoreCase));
        var chord = new Chord(ctrl, alt, shift, key.Code);
        return key.Name != null && chord.Allowed ? chord : null;
    }
}

// What can be done with a hotkey, and which one does it.
public static class Shortcuts
{
    public const string ZoomIn = "ZoomIn", ZoomOut = "ZoomOut", ZoomReset = "ZoomReset", Hide = "Hide", Pause = "Pause", Lock = "Lock", Hold = "Hold", Break = "Break", Ring = "Ring", Record = "Record", RecordWindow = "RecordWindow", RecordPause = "RecordPause", Quit = "Quit";

    public static readonly (string Action, Chord Usual)[] All =
    [
        (Hide, Alt('H')), (Pause, Alt('P')), (Hold, Alt('F')), (Break, Alt('B')), (Lock, Alt('L')), (Ring, Alt('R')), (Record, Alt(0x78)), (RecordWindow, Alt(0x79)), (RecordPause, Alt(0x77)), // F9, F10, F8: no letter, those are used by Word and Excel
        (ZoomIn, Alt(0xBB)), (ZoomOut, Alt(0xBD)), (ZoomReset, Alt('0')), (Quit, Alt('X')),
    ];

    static Chord Alt(int key) => new(true, true, false, key);

    // changed: from the settings file, only what differs; "" = no hotkey. What
    // is unreadable there counts as unchanged. No combination is given twice:
    // a changed one goes before a usual one. Null = no hotkey.
    public static Dictionary<string, Chord?> Read(IReadOnlyDictionary<string, string>? changed)
    {
        var chords = new Dictionary<string, Chord?>();
        var used = new HashSet<Chord>();
        foreach (var (action, _) in All)
        {
            if (changed == null || !changed.TryGetValue(action, out var text)) continue;
            if (text == "") chords[action] = null;
            else if (Chord.Parse(text) is { } c && used.Add(c)) chords[action] = c;
        }
        foreach (var (action, usual) in All)
            if (!chords.ContainsKey(action)) chords[action] = used.Add(usual) ? usual : null;
        return chords;
    }

    // For the settings file. Null = everything as usual.
    public static Dictionary<string, string>? Changes(IReadOnlyDictionary<string, Chord?> chords)
    {
        var changed = All.Where(a => chords[a.Action] != a.Usual).ToDictionary(a => a.Action, a => chords[a.Action]?.ToString() ?? "");
        return changed.Count > 0 ? changed : null;
    }

    // Combinations that are given to more than one action.
    public static HashSet<Chord> Twice(IEnumerable<Chord?> chords) =>
        chords.OfType<Chord>().GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
}
