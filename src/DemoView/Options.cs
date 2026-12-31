using System.Globalization;

namespace DemoView;

// --preview [WxH]   an ordinary window instead of the extra screen (1920x1080)
// --zoom N          starting zoom, 1 to 3, instead of the remembered one
// --pattern         a test picture instead of the main screen
public sealed record Options(Size? Preview, double? Zoom, bool Pattern)
{
    public static Options Parse(string[] args)
    {
        Size? preview = null;
        double? zoom = null;
        var pattern = false;
        for (var i = 0; i < args.Length; i++)
        {
            var next = i + 1 < args.Length ? args[i + 1] : "";
            switch (args[i])
            {
                case "--preview":
                    preview = new Size(1920, 1080);
                    var p = next.Split('x');
                    if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h) && w is >= 320 and <= 7680 && h is >= 200 and <= 4320)
                    {
                        preview = new Size(w, h);
                        i++;
                    }
                    break;
                case "--zoom":
                    if (double.TryParse(next, CultureInfo.InvariantCulture, out var z)) { zoom = Math.Clamp(z, 1, 3); i++; }
                    break;
                case "--pattern": pattern = true; break;
            }
        }
        return new Options(preview, zoom, pattern);
    }
}
