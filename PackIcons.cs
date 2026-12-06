using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal static class PackIcons
{
    internal static byte[] Load(string root, Pack pack)
    {
        Uri uri;
        if (!Uri.TryCreate(pack.IconUrl, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length!=0 || uri.Fragment.Length!=0) return null; bool cf=pack.Provider=="curseforge"; if(cf ? uri.Host!="media.forgecdn.net"||!uri.AbsolutePath.StartsWith("/avatars/",StringComparison.Ordinal) : uri.Host!="cdn.modrinth.com"||!uri.AbsolutePath.StartsWith("/data/"+pack.Id+"/",StringComparison.Ordinal))return null;
        string key;
        using (var sha = SHA256.Create()) key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(uri.AbsoluteUri))).Replace("-", "");
        var dir = Path.Combine(root, "catalog", cf?"curseforge-icons":"modrinth-icons");
        var path = Path.Combine(dir, key + ".png");
        try {
            if (File.Exists(path) && new FileInfo(path).Length <= 512 * 1024) {
                var cached = File.ReadAllBytes(path);
                using (var m = new MemoryStream(cached))
                using (var img = Image.FromStream(m, false, true))
                    if (img.Width <= 192 && img.Height <= 192) return cached;
            }
        } catch (Exception) { }
        try {
            byte[] raw = Vanilla.Fetch(uri.AbsoluteUri, new[] { uri.Host }, 4 * 1024 * 1024);
            byte[] png;
            try { png = ConvertIcon(raw); }
            catch (Exception) {
                // Some Windows installations lack the WebP codec. Try the original PNG when available.
                if (cf || !uri.AbsolutePath.EndsWith("_96.webp", StringComparison.OrdinalIgnoreCase)) return null;
                png = ConvertIcon(Vanilla.Fetch(uri.AbsoluteUri.Replace("_96.webp", ".png"), new[] { uri.Host }, 4 * 1024 * 1024));
            }
            try {
                Directory.CreateDirectory(dir);
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".part";
                try { File.WriteAllBytes(temporary, png); if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return png;
        } catch (Exception) { return null; }
    }

    internal static byte[] ConvertIcon(byte[] raw)
    {
        using (var input = new MemoryStream(raw))
        {
            // WIC understands PNG, JPEG and WebP when its Windows codec is present.
            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(input,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            if (frame.PixelWidth < 1 || frame.PixelHeight < 1 || frame.PixelWidth > 4096 || frame.PixelHeight > 4096)
                throw new InvalidDataException("Dimensões de ícone inválidas.");
            double scale = Math.Min(1.0, 192.0 / Math.Max(frame.PixelWidth, frame.PixelHeight));
            System.Windows.Media.Imaging.BitmapSource source = frame;
            if (scale < 1) source = new System.Windows.Media.Imaging.TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
            using (var output = new MemoryStream()) { encoder.Save(output); return output.ToArray(); }
        }
    }
}

internal sealed partial class Dashboard
{
    private sealed class PackLogo : Control
    {
        private readonly Image picture;

        internal PackLogo(Pack pack)
        {
            Size = new Size(88, 88);
            Margin = new Padding(0, 0, 16, 8);
            DoubleBuffered = true;
            AccessibleName = "Logo de " + pack.Title;

            if (pack.IconBytes != null)
                try { using (var stream = new MemoryStream(pack.IconBytes)) using (var img = Image.FromStream(stream)) picture = new Bitmap(img); }
                catch (ArgumentException) { } if(picture==null)picture=GrassIcon();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 12))
            {
                using (var fill = new SolidBrush(Nav)) g.FillPath(fill, shape);
                if (picture != null) {
                    var state = g.Save();
                    g.SetClip(shape);
                    float scale = Math.Min(1f, Math.Min(80f / picture.Width, 80f / picture.Height));
                    int w = Math.Max(1, (int)Math.Round(picture.Width * scale)), h = Math.Max(1, (int)Math.Round(picture.Height * scale));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(picture, new Rectangle((Width-w)/2,(Height-h)/2,w,h),0,0,picture.Width,picture.Height,GraphicsUnit.Pixel);
                    g.Restore(state);
                }
                using (var pen = new Pen(Border)) g.DrawPath(pen, shape);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing && picture != null) picture.Dispose(); base.Dispose(disposing); }
    }
}
