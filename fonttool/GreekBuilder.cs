// Builds Greek-capable Stardew fonts from the English ones plus hand-drawn glyphs (greek_glyphs.txt).
// Outputs: SpriteFont1/SmallFont .xnb with Greek added, and a BMFont (.fnt + page png) for SpriteText.
// C# 5 (compiled by Windows PowerShell's Add-Type).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

public class PixelGlyph {
    public char Ch; public int Top; public bool[,] Px; // [row, col]
    public int W { get { return Px.GetLength(1); } }
    public int H { get { return Px.GetLength(0); } }
}

public static class GreekBuilder {
    // ---------- glyph definitions ----------
    public static void ParseDefs(string path, Dictionary<char, char> aliases, Dictionary<char, PixelGlyph> drawn) {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        for (int i = 0; i < lines.Length; i++) {
            string l = lines[i];
            if (l.StartsWith("= ")) { aliases[l[2]] = l[4]; continue; }
            if (!l.StartsWith("@ ")) continue;
            char ch = l[2]; int top = int.Parse(l.Substring(4).Trim());
            var rows = new List<string>();
            while (i + 1 < lines.Length && lines[i + 1].Trim().Length > 0) rows.Add(lines[++i].TrimEnd());
            int w = rows.Max(r => r.Length);
            var px = new bool[rows.Count, w];
            for (int y = 0; y < rows.Count; y++) for (int x = 0; x < rows[y].Length; x++) px[y, x] = rows[y][x] == '#';
            drawn[ch] = new PixelGlyph { Ch = ch, Top = top, Px = px };
        }
    }

    // Latin glyph from an existing SpriteFont, downsampled to font pixels.
    public static PixelGlyph FromFont(FontXnb f, Glyph g, int scale) {
        int w = Math.Max(1, g.Bounds.Width / scale), h = Math.Max(1, g.Bounds.Height / scale);
        var px = new bool[h, w];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            px[y, x] = g.Bounds.Width > 0 && f.Texture.GetPixel(g.Bounds.X + x * scale + scale / 2, g.Bounds.Y + y * scale + scale / 2).A > 127;
        return new PixelGlyph { Ch = g.Ch, Top = g.Cropping.Y / scale, Px = px };
    }

    static PixelGlyph Blank(int w) { return new PixelGlyph { Top = 6, Px = new bool[1, w] }; }

    // Put a mark (rows of '#'/'.') above a base glyph, centered; topRow = grid row of the mark's first line.
    public static PixelGlyph WithMark(char ch, PixelGlyph b, string[] mark, int topRow) {
        int mw = mark.Max(r => r.Length), w = Math.Max(b.W, mw);
        int top = Math.Min(topRow, b.Top), bottom = Math.Max(topRow + mark.Length, b.Top + b.H);
        var px = new bool[bottom - top, w];
        int bx = (w - b.W) / 2, mx = (w - mw + 1) / 2;
        for (int y = 0; y < b.H; y++) for (int x = 0; x < b.W; x++) if (b.Px[y, x]) px[b.Top - top + y, bx + x] = true;
        for (int y = 0; y < mark.Length; y++) for (int x = 0; x < mark[y].Length; x++) if (mark[y][x] == '#') px[topRow - top + y, mx + x] = true;
        return new PixelGlyph { Ch = ch, Top = top, Px = px };
    }

    // Capital with tonos in front (as in Greek typography): mark column, 1 gap, letter.
    public static PixelGlyph TonosCapital(char ch, PixelGlyph b) {
        var px = new bool[b.H, b.W + 3];
        px[0, 1] = true; px[1, 0] = true;
        for (int y = 0; y < b.H; y++) for (int x = 0; x < b.W; x++) if (b.Px[y, x]) px[y, x + 3] = true;
        return new PixelGlyph { Ch = ch, Top = b.Top, Px = px };
    }

    // ---------- full Greek set ----------
    public static Dictionary<char, PixelGlyph> GreekSet(FontXnb latin, int scale, string defsPath, Dictionary<char, char> aliasesOut) {
        var aliases = new Dictionary<char, char>(); var drawn = new Dictionary<char, PixelGlyph>();
        ParseDefs(defsPath, aliases, drawn);
        aliases['\u037E'] = ';';            // Greek question mark looks like ';'
        if (latin.Find('\u00B7') != null) aliases['\u0387'] = '\u00B7'; // ano teleia
        else { drawn['\u0387'] = drawn['\u00B7']; }
        foreach (var kv in aliases) aliasesOut[kv.Key] = kv.Value;

        Func<char, PixelGlyph> get = c => {
            PixelGlyph g; if (drawn.TryGetValue(c, out g)) return g;
            char a; if (aliases.TryGetValue(c, out a)) return FromFont(latin, latin.Find(a), scale);
            var lg = latin.Find(c); return lg == null ? null : FromFont(latin, lg, scale);
        };
        var result = new Dictionary<char, PixelGlyph>(drawn);
        var tonos = new[] { ".#", "#." };
        var dial = new[] { "#.#" };
        var dialTonos = new[] { "..#", "#.#" };
        var lowerAccent = new Dictionary<char, char> { { 'ά', 'α' }, { 'έ', 'ε' }, { 'ή', 'η' }, { 'ί', 'ι' }, { 'ό', 'ο' }, { 'ύ', 'υ' }, { 'ώ', 'ω' } };
        foreach (var kv in lowerAccent) result[kv.Key] = WithMark(kv.Key, get(kv.Value), tonos, 3);
        result['ϊ'] = WithMark('ϊ', get('ι'), dial, 4);
        result['ϋ'] = WithMark('ϋ', get('υ'), dial, 4);
        result['ΐ'] = WithMark('ΐ', get('ι'), dialTonos, 3);
        result['ΰ'] = WithMark('ΰ', get('υ'), dialTonos, 3);
        var capAccent = new Dictionary<char, char> { { 'Ά', 'Α' }, { 'Έ', 'Ε' }, { 'Ή', 'Η' }, { 'Ί', 'Ι' }, { 'Ό', 'Ο' }, { 'Ύ', 'Υ' }, { 'Ώ', 'Ω' } };
        foreach (var kv in capAccent) result[kv.Key] = TonosCapital(kv.Key, get(kv.Value));
        result['Ϊ'] = WithMark('Ϊ', get('Ι'), dial, 0);
        result['Ϋ'] = WithMark('Ϋ', get('Υ'), dial, 0);
        // drop drawn glyphs the Latin font already has (e.g. « » ·)
        foreach (var c in result.Keys.ToList()) if (latin.Find(c) != null) result.Remove(c);
        return result;
    }

    // ---------- SpriteFont (.xnb) ----------
    public static string BuildSpriteFont(string inXnb, string outXnb, int scale, string defsPath) {
        var f = FontXnb.Load(inXnb);
        var aliases = new Dictionary<char, char>();
        var greek = GreekSet(f, scale, defsPath, aliases);
        var a = f.Find('a');
        int cropH = a.Cropping.Height;

        // pack new glyphs in rows under the existing texture
        int pad = 2, x = pad, rowH = 0, y0 = f.Texture.Height + pad, y = y0;
        var place = new Dictionary<char, Point>();
        foreach (var g in greek.Values.OrderBy(g => g.Ch)) {
            int w = g.W * scale, h = g.H * scale;
            if (x + w + pad > f.Texture.Width) { x = pad; y += rowH + pad; rowH = 0; }
            place[g.Ch] = new Point(x, y); x += w + pad; rowH = Math.Max(rowH, h);
        }
        int newH = y + rowH + pad;
        var tex = new Bitmap(f.Texture.Width, newH, PixelFormat.Format32bppArgb);
        using (var gr = Graphics.FromImage(tex)) { gr.Clear(Color.Transparent); gr.DrawImageUnscaled(f.Texture, 0, 0); }
        foreach (var g in greek.Values) {
            var p = place[g.Ch];
            for (int ry = 0; ry < g.H; ry++) for (int rx = 0; rx < g.W; rx++) if (g.Px[ry, rx])
                for (int sy = 0; sy < scale; sy++) for (int sx = 0; sx < scale; sx++) tex.SetPixel(p.X + rx * scale + sx, p.Y + ry * scale + sy, Color.White);
            f.Glyphs.Add(new Glyph { Ch = g.Ch, Bounds = new Rectangle(p.X, p.Y, g.W * scale, g.H * scale),
                Cropping = new Rectangle(0, g.Top * scale, g.W * scale, cropH), Left = scale, Width = g.W * scale, Right = scale });
        }
        foreach (var kv in aliases) {
            if (f.Find(kv.Key) != null) continue;
            var src = f.Find(kv.Value); if (src == null) continue;
            f.Glyphs.Add(new Glyph { Ch = kv.Key, Bounds = src.Bounds, Cropping = src.Cropping, Left = src.Left, Width = src.Width, Right = src.Right });
        }
        f.Texture = tex;
        f.Save(outXnb);
        tex.Save(Path.ChangeExtension(outXnb, ".png"));
        return string.Format("{0}: {1} glyphs ({2} drawn, {3} aliases), texture {4}x{5}", Path.GetFileName(outXnb), f.Glyphs.Count, greek.Count, aliases.Count, tex.Width, tex.Height);
    }

    // ---------- BMFont (.fnt + page) for SpriteText ----------
    public static string BuildBmFont(string latinXnb, string defsPath, string outDir, string name) {
        const int scale = 3;
        var f = FontXnb.Load(latinXnb);
        var aliases = new Dictionary<char, char>();
        var greek = GreekSet(f, scale, defsPath, aliases);
        var all = new Dictionary<char, PixelGlyph>();
        foreach (var g in f.Glyphs) all[g.Ch] = FromFont(f, g, scale);
        foreach (var kv in aliases) if (!all.ContainsKey(kv.Key) && f.Find(kv.Value) != null) { var c = FromFont(f, f.Find(kv.Value), scale); c.Ch = kv.Key; all[kv.Key] = c; }
        foreach (var g in greek.Values) all[g.Ch] = g;

        int size = 256, pad = 1, x = pad, y = pad, rowH = 0;
        var page = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var sb = new StringBuilder();
        foreach (var g in all.Values.OrderBy(g => g.Ch)) {
            var src = f.Find(g.Ch);
            int adv = src != null ? (int)Math.Round((src.Left + src.Width + src.Right) / scale) : g.W + 1;
            bool empty = true; for (int yy = 0; yy < g.H; yy++) for (int xx = 0; xx < g.W; xx++) if (g.Px[yy, xx]) empty = false;
            int w = empty ? 0 : g.W, h = empty ? 0 : g.H;
            if (x + w + pad > size) { x = pad; y += rowH + pad; rowH = 0; }
            if (y + h > size) throw new Exception("page full");
            for (int yy = 0; yy < h; yy++) for (int xx = 0; xx < w; xx++) if (g.Px[yy, xx]) page.SetPixel(x + xx, y + yy, Color.White);
            int xoff = src != null ? (int)Math.Round(src.Left / scale) - 1 : 0;
            sb.AppendFormat("    <char id=\"{0}\" x=\"{1}\" y=\"{2}\" width=\"{3}\" height=\"{4}\" xoffset=\"{5}\" yoffset=\"{6}\" xadvance=\"{7}\" page=\"0\" chnl=\"15\" />\n",
                (int)g.Ch, x, y, w, h, Math.Max(0, xoff), g.Top, adv);
            x += w + pad; rowH = Math.Max(rowH, h);
        }
        string fnt = "<?xml version=\"1.0\"?>\n<font>\n" +
            "  <info face=\"StardewGreek\" size=\"15\" bold=\"0\" italic=\"0\" charset=\"\" unicode=\"1\" stretchH=\"100\" smooth=\"0\" aa=\"1\" padding=\"0,0,0,0\" spacing=\"1,1\" outline=\"0\"/>\n" +
            "  <common lineHeight=\"15\" base=\"12\" scaleW=\"256\" scaleH=\"256\" pages=\"1\" packed=\"0\" alphaChnl=\"0\" redChnl=\"4\" greenChnl=\"4\" blueChnl=\"4\"/>\n" +
            "  <pages>\n    <page id=\"0\" file=\"" + name + "_0\" />\n  </pages>\n" +
            "  <chars count=\"" + all.Count + "\">\n" + sb + "  </chars>\n</font>\n";
        File.WriteAllText(Path.Combine(outDir, name + ".fnt"), fnt, new UTF8Encoding(false));
        page.Save(Path.Combine(outDir, name + "_0.png"));
        return string.Format("{0}.fnt: {1} chars, page used to y={2}", name, all.Count, y + rowH);
    }

    // 174x78 language button: top half normal, bottom half hover.
    public static void BuildButton(string fontXnb, string text, string outPng) {
        var f = FontXnb.Load(fontXnb);
        var bmp = new Bitmap(174, 78, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) {
            g.Clear(Color.Transparent);
            for (int half = 0; half < 2; half++) {
                int oy = half * 39;
                Color border = Color.FromArgb(91, 43, 42), fill = half == 0 ? Color.FromArgb(220, 123, 5) : Color.FromArgb(249, 186, 102), shade = Color.FromArgb(177, 78, 5);
                using (var b = new SolidBrush(border)) g.FillRectangle(b, 4, oy + 2, 166, 35);
                using (var b = new SolidBrush(fill)) g.FillRectangle(b, 8, oy + 6, 158, 27);
                using (var b = new SolidBrush(shade)) g.FillRectangle(b, 8, oy + 29, 158, 4);
                // measure text
                float w = 0; foreach (char c in text) { var gl = f.Find(c); w += gl.Left + gl.Width + gl.Right + f.Spacing; }
                float pen = (174 - w) / 2; int top = oy + 19 - 15;
                foreach (char c in text) {
                    var gl = f.Find(c); pen += gl.Left;
                    for (int y = 0; y < gl.Bounds.Height; y++) for (int x = 0; x < gl.Bounds.Width; x++)
                        if (f.Texture.GetPixel(gl.Bounds.X + x, gl.Bounds.Y + y).A > 127) bmp.SetPixel((int)pen + x, top + gl.Cropping.Y + y, border);
                    pen += gl.Width + gl.Right + f.Spacing;
                }
            }
        }
        bmp.Save(outPng);
    }

    // Preview: render a text with a SpriteFont-like layout, for checking glyphs.
    public static Bitmap Preview(string fontXnb, string text, int scale) {
        var f = FontXnb.Load(fontXnb);
        var lines = text.Split('\n');
        var bmp = new Bitmap(1400, f.LineSpacing * lines.Length + 20, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) {
            g.Clear(Color.FromArgb(245, 222, 179));
            for (int li = 0; li < lines.Length; li++) {
                float pen = 10; int baseY = 10 + li * f.LineSpacing;
                foreach (char c in lines[li]) {
                    var gl = f.Find(c) ?? f.Find('*');
                    pen += gl.Left;
                    for (int y = 0; y < gl.Bounds.Height; y++) for (int x = 0; x < gl.Bounds.Width; x++) {
                        var p = f.Texture.GetPixel(gl.Bounds.X + x, gl.Bounds.Y + y);
                        if (p.A > 127 && pen + gl.Cropping.X + x < bmp.Width) bmp.SetPixel((int)pen + gl.Cropping.X + x, baseY + gl.Cropping.Y + y, Color.FromArgb(86, 22, 12));
                    }
                    pen += gl.Width + gl.Right + f.Spacing;
                }
            }
        }
        return bmp;
    }
}
