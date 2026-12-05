// ClairSon — spectre en direct du signal envoyé (F32). Portable, C# 5.
using System;

namespace ClairSon
{
    public sealed class SpectrumAnalyzer
    {
        public const int Size = 4096;
        readonly float[] ring = new float[Size * 2];
        int wpos;
        readonly object gate = new object();
        readonly double[] window = new double[Size];
        readonly double windowSum;
        readonly double[] re = new double[Size], im = new double[Size];
        double[] smooth;

        public SpectrumAnalyzer()
        {
            double s = 0;
            for (int i = 0; i < Size; i++) { window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Size - 1)); s += window[i]; }
            windowSum = s;
        }

        /// <summary>Thread audio : ajoute des trames stéréo (moyenne L/R).</summary>
        public void Push(float[] stereo, int frames)
        {
            lock (gate)
            {
                for (int i = 0; i < frames; i++)
                {
                    ring[wpos] = 0.5f * (stereo[2 * i] + stereo[2 * i + 1]);
                    wpos++; if (wpos == ring.Length) wpos = 0;
                }
            }
        }

        public void PushSilence(int frames)
        {
            lock (gate)
            {
                for (int i = 0; i < frames; i++) { ring[wpos] = 0; wpos++; if (wpos == ring.Length) wpos = 0; }
            }
        }

        /// <summary>
        /// Niveau (dBFS, une sinusoïde pleine échelle = 0 dB) aux fréquences demandées.
        /// smoothing : 0 = aucun lissage temporel.
        /// </summary>
        public void Compute(double fs, double[] freqs, double[] outDb, double smoothing)
        {
            lock (gate)
            {
                int start = wpos - Size; if (start < 0) start += ring.Length;
                for (int i = 0; i < Size; i++)
                {
                    int j = start + i; if (j >= ring.Length) j -= ring.Length;
                    re[i] = ring[j] * window[i]; im[i] = 0;
                }
            }
            Fft(re, im);
            double binHz = fs / Size;
            double norm = 2.0 / windowSum;
            if (smooth == null || smooth.Length != freqs.Length) { smooth = new double[freqs.Length]; for (int i = 0; i < smooth.Length; i++) smooth[i] = -120; }
            for (int p = 0; p < freqs.Length; p++)
            {
                double f = freqs[p];
                double lo = f * Math.Pow(2, -1.0 / 12), hi = f * Math.Pow(2, 1.0 / 12);
                int b0 = (int)Math.Ceiling(lo / binHz), b1 = (int)Math.Floor(hi / binHz);
                double pw = 0;
                if (b1 < b0)
                {
                    int b = (int)Math.Round(f / binHz);
                    b = Math.Max(1, Math.Min(Size / 2 - 1, b));
                    pw = re[b] * re[b] + im[b] * im[b];
                }
                else
                {
                    b0 = Math.Max(1, b0); b1 = Math.Min(Size / 2 - 1, b1);
                    for (int b = b0; b <= b1; b++) { double m = re[b] * re[b] + im[b] * im[b]; if (m > pw) pw = m; }
                }
                double db = 10 * Math.Log10(pw * norm * norm + 1e-14);
                if (smoothing > 0) smooth[p] = db > smooth[p] ? db : smooth[p] * smoothing + db * (1 - smoothing);
                else smooth[p] = db;
                outDb[p] = smooth[p];
            }
        }

        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr; cr = ncr;
                    }
                }
            }
        }

        public static double[] LogFrequencies(int count, double f0, double f1)
        {
            double[] f = new double[count];
            for (int i = 0; i < count; i++) f[i] = f0 * Math.Pow(f1 / f0, i / (double)(count - 1));
            return f;
        }
    }
}
