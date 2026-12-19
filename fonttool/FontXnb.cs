// Reads and writes uncompressed Stardew Valley SpriteFont .xnb files (MonoGame format), using System.Drawing for images.
// Compiled from Windows PowerShell with Add-Type (runs on .NET Framework).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public class Glyph {
    public char Ch;
    public Rectangle Bounds;   // area in the texture
    public Rectangle Cropping; // X,Y = offset; Width = advance-ish (XNA: cropping.Width is used as the glyph's width box), Height = line height
    public float Left, Width, Right; // kerning: left bearing, width, right bearing
}

public class FontXnb {
    public List<string> ReaderNames = new List<string>();
    public List<int> ReaderVersions = new List<int>();
    public int SurfaceFormat;
    public Bitmap Texture;
    public List<Glyph> Glyphs = new List<Glyph>();
    public int LineSpacing;
    public float Spacing;
    public char? DefaultChar;

    static int Read7(BinaryReader r) { int v = 0, s = 0; byte b; do { b = r.ReadByte(); v |= (b & 0x7F) << s; s += 7; } while ((b & 0x80) != 0); return v; }
    static void Write7(BinaryWriter w, int v) { uint u = (uint)v; while (u >= 0x80) { w.Write((byte)(u | 0x80)); u >>= 7; } w.Write((byte)u); }
    static Rectangle ReadRect(BinaryReader r) { return new Rectangle(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()); }
    static void WriteRect(BinaryWriter w, Rectangle x) { w.Write(x.X); w.Write(x.Y); w.Write(x.Width); w.Write(x.Height); }

    public static FontXnb Load(string path) {
        var f = new FontXnb();
        using (var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8)) {
            var magic = Encoding.ASCII.GetString(r.ReadBytes(3));
            if (magic != "XNB") throw new Exception("not an XNB");
            r.ReadByte(); r.ReadByte(); byte flags = r.ReadByte();
            if ((flags & 0xC0) != 0) throw new Exception("compressed XNB; decompress first");
            r.ReadInt32();
            int readers = Read7(r);
            for (int i = 0; i < readers; i++) { f.ReaderNames.Add(r.ReadString()); f.ReaderVersions.Add(r.ReadInt32()); }
            Read7(r); // shared resources
            Read7(r); // SpriteFont type id
            Read7(r); // Texture2D type id
            f.SurfaceFormat = r.ReadInt32();
            int w = r.ReadInt32(), h = r.ReadInt32(), levels = r.ReadInt32();
            int size = r.ReadInt32();
            byte[] px = r.ReadBytes(size);
            for (int l = 1; l < levels; l++) r.ReadBytes(r.ReadInt32());
            if (f.SurfaceFormat == 5) px = DecodeDxt3(px, w, h);
            else if (f.SurfaceFormat != 0) throw new Exception("unsupported surface format " + f.SurfaceFormat);
            f.Texture = FromRgba(px, w, h);
            Read7(r); int n = r.ReadInt32(); var bounds = new List<Rectangle>(); for (int i = 0; i < n; i++) bounds.Add(ReadRect(r));
            Read7(r); n = r.ReadInt32(); var crops = new List<Rectangle>(); for (int i = 0; i < n; i++) crops.Add(ReadRect(r));
            Read7(r); n = r.ReadInt32(); var chars = new List<char>(); for (int i = 0; i < n; i++) chars.Add(r.ReadChar());
            f.LineSpacing = r.ReadInt32();
            f.Spacing = r.ReadSingle();
            Read7(r); n = r.ReadInt32(); var kern = new List<float[]>(); for (int i = 0; i < n; i++) kern.Add(new[] { r.ReadSingle(), r.ReadSingle(), r.ReadSingle() });
            if (r.ReadBoolean()) f.DefaultChar = r.ReadChar();
            for (int i = 0; i < chars.Count; i++)
                f.Glyphs.Add(new Glyph { Ch = chars[i], Bounds = bounds[i], Cropping = crops[i], Left = kern[i][0], Width = kern[i][1], Right = kern[i][2] });
        }
        return f;
    }

    int Id(string prefix) { for (int i = 0; i < ReaderNames.Count; i++) if (ReaderNames[i].StartsWith(prefix)) return i + 1; throw new Exception("reader missing: " + prefix); }

    public void Save(string path) {
        Glyphs.Sort((a, b) => a.Ch.CompareTo(b.Ch)); // SpriteFont needs sorted characters
        using (var body = new MemoryStream())
        using (var w = new BinaryWriter(body, new UTF8Encoding(false))) {
            Write7(w, ReaderNames.Count);
            for (int i = 0; i < ReaderNames.Count; i++) { w.Write(ReaderNames[i]); w.Write(ReaderVersions[i]); }
            Write7(w, 0);
            Write7(w, Id("Microsoft.Xna.Framework.Content.SpriteFontReader"));
            Write7(w, Id("Microsoft.Xna.Framework.Content.Texture2DReader"));
            w.Write(0); w.Write(Texture.Width); w.Write(Texture.Height); w.Write(1);
            byte[] px = ToRgba(Texture); w.Write(px.Length); w.Write(px);
            int rectList = Id("Microsoft.Xna.Framework.Content.ListReader`1[[Microsoft.Xna.Framework.Rectangle");
            Write7(w, rectList); w.Write(Glyphs.Count); foreach (var g in Glyphs) WriteRect(w, g.Bounds);
            Write7(w, rectList); w.Write(Glyphs.Count); foreach (var g in Glyphs) WriteRect(w, g.Cropping);
            Write7(w, Id("Microsoft.Xna.Framework.Content.ListReader`1[[System.Char")); w.Write(Glyphs.Count); foreach (var g in Glyphs) w.Write(g.Ch);
            w.Write(LineSpacing); w.Write(Spacing);
            Write7(w, Id("Microsoft.Xna.Framework.Content.ListReader`1[[Microsoft.Xna.Framework.Vector3"));
            w.Write(Glyphs.Count); foreach (var g in Glyphs) { w.Write(g.Left); w.Write(g.Width); w.Write(g.Right); }
            w.Write(DefaultChar.HasValue); if (DefaultChar.HasValue) w.Write(DefaultChar.Value);
            w.Flush();
            using (var o = new BinaryWriter(File.Create(path))) {
                o.Write(Encoding.ASCII.GetBytes("XNBw")); o.Write((byte)5); o.Write((byte)0);
                o.Write((int)(10 + body.Length)); o.Write(body.ToArray());
            }
        }
    }

    public Glyph Find(char c) { foreach (var g in Glyphs) if (g.Ch == c) return g; return null; }

    // Downsampled view of a glyph: '#' for opaque font pixels.
    public string Ascii(char c, int scale) {
        var g = Find(c); if (g == null) return "(none)";
        var sb = new StringBuilder();
        sb.AppendFormat("'{0}' bounds={1} crop={2} kern={3},{4},{5}\n", c, g.Bounds, g.Cropping, g.Left, g.Width, g.Right);
        for (int y = 0; y < g.Bounds.Height; y += scale) {
            for (int x = 0; x < g.Bounds.Width; x += scale)
                sb.Append(Texture.GetPixel(g.Bounds.X + x + scale / 2, g.Bounds.Y + y + scale / 2).A > 127 ? '#' : '.');
            sb.Append('\n');
        }
        return sb.ToString();
    }

    // DXT3: per 4x4 block, 8 bytes of 4-bit alpha then a DXT1-style color block (always 4-color mode).
    public static byte[] DecodeDxt3(byte[] src, int w, int h) {
        byte[] dst = new byte[w * h * 4];
        int bw = (w + 3) / 4, bh = (h + 3) / 4, p = 0;
        for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++, p += 16) {
                ulong alpha = BitConverter.ToUInt64(src, p);
                ushort c0 = BitConverter.ToUInt16(src, p + 8), c1 = BitConverter.ToUInt16(src, p + 10);
                uint idx = BitConverter.ToUInt32(src, p + 12);
                int[][] pal = new int[4][];
                pal[0] = Rgb565(c0); pal[1] = Rgb565(c1);
                pal[2] = new int[3]; pal[3] = new int[3];
                for (int k = 0; k < 3; k++) { pal[2][k] = (2 * pal[0][k] + pal[1][k]) / 3; pal[3][k] = (pal[0][k] + 2 * pal[1][k]) / 3; }
                for (int i = 0; i < 16; i++) {
                    int x = bx * 4 + (i % 4), y = by * 4 + (i / 4);
                    if (x >= w || y >= h) continue;
                    int a = (int)((alpha >> (4 * i)) & 0xF) * 17;
                    int[] c = pal[(idx >> (2 * i)) & 3];
                    int o = (y * w + x) * 4;
                    dst[o] = (byte)c[0]; dst[o + 1] = (byte)c[1]; dst[o + 2] = (byte)c[2]; dst[o + 3] = (byte)a;
                }
            }
        return dst;
    }
    static int[] Rgb565(ushort c) { return new[] { ((c >> 11) & 31) * 255 / 31, ((c >> 5) & 63) * 255 / 63, (c & 31) * 255 / 31 }; }

    public static Bitmap FromRgba(byte[] px, int w, int h) {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        byte[] bgra = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) {
            byte r = px[i * 4], g = px[i * 4 + 1], b = px[i * 4 + 2], a = px[i * 4 + 3];
            // XNB colors are premultiplied; un-premultiply for a normal PNG
            if (a > 0 && a < 255) { r = (byte)Math.Min(255, r * 255 / a); g = (byte)Math.Min(255, g * 255 / a); b = (byte)Math.Min(255, b * 255 / a); }
            bgra[i * 4] = b; bgra[i * 4 + 1] = g; bgra[i * 4 + 2] = r; bgra[i * 4 + 3] = a;
        }
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, d.Scan0, bgra.Length);
        bmp.UnlockBits(d);
        return bmp;
    }

    public static byte[] ToRgba(Bitmap bmp) {
        int w = bmp.Width, h = bmp.Height;
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bgra = new byte[w * h * 4];
        System.Runtime.InteropServices.Marshal.Copy(d.Scan0, bgra, 0, bgra.Length);
        bmp.UnlockBits(d);
        byte[] px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) {
            int a = bgra[i * 4 + 3];
            px[i * 4] = (byte)(bgra[i * 4 + 2] * a / 255); px[i * 4 + 1] = (byte)(bgra[i * 4 + 1] * a / 255);
            px[i * 4 + 2] = (byte)(bgra[i * 4] * a / 255); px[i * 4 + 3] = (byte)a;
        }
        return px;
    }
}
