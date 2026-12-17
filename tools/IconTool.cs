using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace TzarHD
{
    /// <summary>
    /// Build helper. "IconTool fallback &lt;out.ico&gt;" writes the EXE's fallback icon (drawn lettering only).
    /// "IconTool preview &lt;gameDir&gt; &lt;folder&gt;" writes the install-time icon (from the player's game) as PNGs to
    /// look at; nothing of it is part of the repository.
    /// </summary>
    static class IconTool
    {
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "fallback") { IconArt.Fallback(args[1]); return 0; }
            if (args.Length == 3 && args[0] == "preview")
            {
                Directory.CreateDirectory(args[2]);
                var ico = Path.Combine(args[2], IconArt.IconFile);
                if (!IconArt.CreateFromGame(args[1], ico)) { Console.Error.WriteLine("TITLE.BMP not found"); return 1; }
                IconArt.Fallback(Path.Combine(args[2], "fallback.ico"));
                using (var t = IconArt.LoadTitle(args[1]))
                using (var big = IconArt.Compose(t, 512, true))
                    big.Save(Path.Combine(args[2], "tzar-hd_512.png"), ImageFormat.Png);
                foreach (var name in new[] { IconArt.IconFile, "fallback.ico" })
                    foreach (int s in new[] { 256, 48, 32, 16 })
                        using (var ic = new Icon(Path.Combine(args[2], name), s, s))
                        using (var b = ic.ToBitmap())
                            b.Save(Path.Combine(args[2], Path.GetFileNameWithoutExtension(name) + "_" + s + ".png"), ImageFormat.Png);
                return 0;
            }
            Console.Error.WriteLine("usage: IconTool fallback <out.ico> | IconTool preview <gameDir> <folder>");
            return 1;
        }
    }
}
