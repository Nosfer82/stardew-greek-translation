using System;
using System.IO;
using System.Reflection;

// Usage: XnbDecompress <in.xnb> <out.xnb> : writes an uncompressed copy of an LZX-compressed XNB.
static class P {
    static void Main(string[] a) {
        byte[] src = File.ReadAllBytes(a[0]);
        byte flags = src[5];
        if ((flags & 0x80) == 0) { File.WriteAllBytes(a[1], src); Console.WriteLine("already uncompressed"); return; }
        int fileSize = BitConverter.ToInt32(src, 6);
        int decSize = BitConverter.ToInt32(src, 10);
        var t = typeof(Microsoft.Xna.Framework.Content.ContentManager).Assembly.GetType("MonoGame.Framework.Utilities.LzxDecoderStream");
        var ms = new MemoryStream(src, 14, src.Length - 14);
        var dec = (Stream)Activator.CreateInstance(t, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { ms, decSize, fileSize - 14 }, null);
        byte[] body = new byte[decSize]; int read = 0;
        while (read < decSize) { int n = dec.Read(body, read, decSize - read); if (n <= 0) break; read += n; }
        using var o = new BinaryWriter(File.Create(a[1]));
        o.Write(src, 0, 5); o.Write((byte)(flags & 0x7F)); o.Write(10 + decSize); o.Write(body, 0, read);
        Console.WriteLine($"{a[0]} -> {read} bytes");
    }
}



