using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace TzarHD
{
    /// <summary>
    /// Menu sounds in the spirit of the 2005 console "blades" dashboard: soft ticks, glassy chimes and an airy
    /// swoosh when a blade slides. Everything is synthesised at runtime (no recorded or third-party audio).
    /// </summary>
    sealed class MenuSounds : IDisposable
    {
        const int Rate = 44100;
        readonly Dictionary<string, SoundPlayer> cache = new Dictionary<string, SoundPlayer>();
        public bool Enabled = true;

        public void Play(string name)
        {
            if (!Enabled) return;
            try
            {
                SoundPlayer p;
                if (!cache.TryGetValue(name, out p))
                {
                    var data = Make(name);
                    if (data == null) return;
                    p = new SoundPlayer(new MemoryStream(ToWav(data)));
                    p.Load();
                    cache[name] = p;
                }
                p.Play();   // async; a new sound replaces the one still playing, like a menu should
            }
            catch (Exception) { }   // no audio device: stay silent
        }

        public static readonly string[] Names = { "move", "value", "toggle", "select", "page", "back", "apply", "play" };

        /// <summary>For the /sounds=&lt;folder&gt; test switch: writes every menu sound as a WAV file.</summary>
        public static void Export(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var n in Names)
                File.WriteAllBytes(Path.Combine(folder, n + ".wav"), ToWav(Make(n)));
        }

        static float[] Make(string name)
        {
            switch (name)
            {
                case "move":    // row up/down: short, soft glass tick
                {
                    var b = Buf(0.07);
                    Bell(b, 0, 2350, 0.16, 0.010, 0.18);
                    Click(b, 0, 0.004, 0.05);
                    return b;
                }
                case "value":   // value left/right
                {
                    var b = Buf(0.08);
                    Bell(b, 0, 1760, 0.15, 0.012, 0.15);
                    return b;
                }
                case "toggle":  // switch flipped: two quick rising notes
                {
                    var b = Buf(0.14);
                    Bell(b, 0.000, 1568, 0.12, 0.018, 0.2);
                    Bell(b, 0.028, 2093, 0.12, 0.022, 0.2);
                    return b;
                }
                case "select":  // A on an action: small bell chord
                {
                    var b = Buf(0.32);
                    Bell(b, 0, 1319, 0.11, 0.070, 0.25);
                    Bell(b, 0.012, 1976, 0.09, 0.060, 0.2);
                    return b;
                }
                case "page":    // blade slides: airy swoosh with a faint shimmer
                {
                    var b = Buf(0.34);
                    Swoosh(b, 0, 0.26, 500, 3200, 0.22);
                    Bell(b, 0.06, 1047, 0.045, 0.09, 0.3);
                    Bell(b, 0.07, 1568, 0.035, 0.08, 0.3);
                    return b;
                }
                case "back":    // close: falling pair
                {
                    var b = Buf(0.24);
                    Bell(b, 0.00, 1175, 0.12, 0.045, 0.2);
                    Bell(b, 0.07, 880, 0.12, 0.055, 0.2);
                    return b;
                }
                case "apply":   // settings saved: rising arpeggio
                {
                    var b = Buf(0.40);
                    Bell(b, 0.000, 1047, 0.11, 0.080, 0.22);
                    Bell(b, 0.055, 1319, 0.11, 0.080, 0.22);
                    Bell(b, 0.110, 1568, 0.11, 0.100, 0.22);
                    return b;
                }
                case "play":    // start the game: swoosh into a warm chord
                {
                    var b = Buf(0.70);
                    Swoosh(b, 0, 0.22, 300, 2400, 0.16);
                    foreach (var f in new[] { 523.25, 659.25, 783.99, 1046.5 })
                        Pad(b, 0.08, f, 0.075, 0.035, 0.30);
                    return b;
                }
            }
            return null;
        }

        static float[] Buf(double seconds) { return new float[(int)(seconds * Rate)]; }

        /// <summary>Sine with a quiet octave partial and exponential decay (glass/bell-like).</summary>
        static void Bell(float[] b, double start, double freq, double amp, double tau, double partial)
        {
            int s0 = (int)(start * Rate);
            for (int i = s0; i < b.Length; i++)
            {
                double t = (i - s0) / (double)Rate;
                double env = Math.Exp(-t / tau) * Math.Min(1.0, t / 0.002);
                if (env < 0.0005 && t > 0.01) break;
                b[i] += (float)(amp * env * (Math.Sin(2 * Math.PI * freq * t) + partial * Math.Sin(2 * Math.PI * freq * 2.01 * t)));
            }
        }

        /// <summary>Soft chord tone: slow attack, long release.</summary>
        static void Pad(float[] b, double start, double freq, double amp, double attack, double release)
        {
            int s0 = (int)(start * Rate);
            for (int i = s0; i < b.Length; i++)
            {
                double t = (i - s0) / (double)Rate;
                double env = t < attack ? t / attack : Math.Exp(-(t - attack) / release);
                b[i] += (float)(amp * env * (Math.Sin(2 * Math.PI * freq * t) + 0.12 * Math.Sin(2 * Math.PI * freq * 3 * t)));
            }
        }

        static void Click(float[] b, double start, double dur, double amp)
        {
            var rnd = new Random(7);
            int s0 = (int)(start * Rate), n = (int)(dur * Rate);
            for (int i = 0; i < n && s0 + i < b.Length; i++)
                b[s0 + i] += (float)(amp * (rnd.NextDouble() * 2 - 1) * (1 - i / (double)n));
        }

        /// <summary>Band-passed noise whose centre sweeps up: the "whoosh" of a sliding blade.</summary>
        static void Swoosh(float[] b, double start, double dur, double f0, double f1, double amp)
        {
            var rnd = new Random(11);
            int s0 = (int)(start * Rate), n = (int)(dur * Rate);
            double low = 0, band = 0;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                double x = i / (double)n;
                double fc = f0 * Math.Pow(f1 / f0, x);
                double f = 2 * Math.Sin(Math.PI * fc / Rate);
                double q = 0.35;
                double input = rnd.NextDouble() * 2 - 1;
                low += f * band;
                double high = input - low - q * band;
                band += f * high;
                double env = Math.Sin(Math.PI * Math.Min(1.0, x * 1.15)) ;
                if (x > 1 / 1.15) env = Math.Max(0, 1 - (x - 1 / 1.15) * 6.5);
                b[s0 + i] += (float)(amp * env * band * 0.6);
            }
        }

        static byte[] ToWav(float[] data)
        {
            // gentle limiter, then 16-bit PCM mono
            float peak = 0;
            foreach (var v in data) peak = Math.Max(peak, Math.Abs(v));
            float gain = peak > 0.95f ? 0.95f / peak : 1f;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int bytes = data.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes);
                w.Write(new[] { 'W', 'A', 'V', 'E' }); w.Write(new[] { 'f', 'm', 't', ' ' });
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2);
                w.Write((short)2); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
                for (int i = 0; i < data.Length; i++)
                {
                    double fade = Math.Min(1.0, (data.Length - i) / (Rate * 0.004));   // no click at the end
                    w.Write((short)Math.Max(-32767, Math.Min(32767, data[i] * gain * fade * 32767)));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            foreach (var p in cache.Values) p.Dispose();
            cache.Clear();
        }
    }
}
