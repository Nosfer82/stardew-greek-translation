using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

class FakeGfx : IGraphicsDeviceService, IServiceProvider {
    public GraphicsDevice GraphicsDevice => null;
    public event EventHandler<EventArgs> DeviceCreated, DeviceDisposing, DeviceReset, DeviceResetting;
    public object GetService(Type t) => t == typeof(IGraphicsDeviceService) ? this : null;
}

static class P {
    static void Main(string[] a) {
        string game = a[0], outDir = a[1];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            var f = Path.Combine(game, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        Assembly.LoadFrom(Path.Combine(game, "StardewValley.GameData.dll"));
        Assembly.LoadFrom(Path.Combine(game, "Stardew Valley.dll"));
        string root = Path.Combine(game, "Content");
        var cm = new ContentManager(new FakeGfx(), root);
        var opts = new JsonSerializerOptions { WriteIndented = true, IncludeFields = true,
            ReferenceHandler = ReferenceHandler.IgnoreCycles, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        int ok = 0, fail = 0;
        foreach (var sub in new[] { "Strings", "Characters\\Dialogue", "Data" }) {
            foreach (var f in Directory.GetFiles(Path.Combine(root, sub), "*.xnb", SearchOption.AllDirectories)) {
                string rel = Path.GetRelativePath(root, f);
                string asset = rel.Substring(0, rel.Length - 4);
                if (System.Text.RegularExpressions.Regex.IsMatch(asset, @"\.[a-z]{2}-[A-Z]{2}$")) continue;
                try {
                    object o = cm.Load<object>(asset);
                    string dest = Path.Combine(outDir, asset + ".json");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.WriteAllText(dest, JsonSerializer.Serialize(o, o.GetType(), opts));
                    ok++;
                } catch (Exception ex) { fail++; Console.WriteLine($"FAIL {asset}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}"); }
            }
        }
        Console.WriteLine($"ok={ok} fail={fail}");
    }
}
