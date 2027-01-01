using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DemoView;

// What the audience sees during a break: words, or a picture such as a logo.
// As large as the picture of a view loop, so it is drawn there pixel by pixel.
public sealed record BreakCard(Size Size, uint[] Pixels)
{
    static readonly Color Back = Color.FromArgb(24, 30, 42);

    // picture: a file, null = the words. One that cannot be read: the words.
    public static BreakCard Make(Size size, string text, string? picture)
    {
        using var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        using var logo = Load(picture);
        using (var g = Graphics.FromImage(bitmap)) Draw(g, size, text, logo);
        var pixels = new uint[size.Width * size.Height];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (var y = 0; y < size.Height; y++)
                unsafe { new ReadOnlySpan<uint>((byte*)data.Scan0 + y * data.Stride, size.Width).CopyTo(pixels.AsSpan(y * size.Width)); }
        }
        finally { bitmap.UnlockBits(data); }
        return new BreakCard(size, pixels);
    }

    public static void Draw(Graphics g, Size size, string text, Image? logo)
    {
        g.Clear(Back);
        if (logo != null)
        {
            var scale = Math.Min((double)size.Width / logo.Width, (double)size.Height / logo.Height);
            int w = (int)Math.Round(logo.Width * scale), h = (int)Math.Round(logo.Height * scale);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half; // else the edges are half transparent
            g.DrawImage(logo, new Rectangle((size.Width - w) / 2, (size.Height - h) / 2, w, h));
            return;
        }
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var room = new SizeF(size.Width * 0.86f, size.Height * 0.86f);
        // As large as fits, from a ninth of the height down.
        for (var height = size.Height / 9f; ; height *= 0.9f)
        {
            using var font = new Font("Leelawadee UI", Math.Max(4, height), FontStyle.Bold, GraphicsUnit.Pixel);
            var needs = g.MeasureString(text, font, new SizeF(room.Width, 1e6f), middle);
            if (needs.Height > room.Height && height > 4) continue;
            g.DrawString(text, font, Brushes.White, new RectangleF((size.Width - room.Width) / 2, (size.Height - room.Height) / 2, room.Width, room.Height), middle);
            return;
        }
    }

    // Null when there is none or it cannot be read. The file is free afterwards.
    // Its name is not logged.
    public static Bitmap? Load(string? file)
    {
        if (file == null) return null;
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(file));
            using var image = Image.FromStream(stream);
            // Photos of a telephone lie on their side and say so.
            const int orientation = 0x112;
            if (image.PropertyIdList.Contains(orientation))
                image.RotateFlip(image.GetPropertyItem(orientation)?.Value?[0] switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone });
            return new Bitmap(image);
        }
        // OutOfMemoryException: also how GDI+ says "not a picture".
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OutOfMemoryException or ExternalException)
        {
            Log.Write("The picture for the break cannot be read: " + e.GetType().Name);
            return null;
        }
    }
}
