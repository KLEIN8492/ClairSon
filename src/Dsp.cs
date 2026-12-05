// ClairSon — traitement du signal (portable, C# 5).
// Chaîne : pré-gain -> égaliseur 31 bandes -> compresseur (avec compensation) -> volume -> limiteur.
using System;

namespace ClairSon
{
    public static class Db
    {
        public const double Ln10Over20 = 0.11512925464970228;
        public static double ToLin(double db) { return Math.Exp(db * Ln10Over20); }
        public static double ToDb(double lin) { return lin <= 1e-10 ? -200.0 : 20.0 * Math.Log10(lin); }
        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public static double Snap(double v, double step) { return Math.Round(v / step) * step; }
    }

    /// <summary>Rampe linéaire : tout changement de gain passe par elle (exigence S2).</summary>
    public sealed class GainRamp
    {
        double cur, target, step;
        int remaining;
        public GainRamp(double initial) { cur = initial; target = initial; }
        public double Current { get { return cur; } }
        public double Target { get { return target; } }
        public bool Ramping { get { return remaining > 0; } }
        public void Jump(double v) { cur = v; target = v; remaining = 0; }
        public void SetTarget(double t, int samples)
        {
            if (samples < 1) samples = 1;
            if (t == target && (remaining > 0 || cur == t)) return;   // même cible : la rampe en cours continue
            target = t;
            if (t == cur) { remaining = 0; return; }
            step = (t - cur) / samples;
            remaining = samples;
        }
        public double Next()
        {
            if (remaining > 0)
            {
                cur += step;
                remaining--;
                if (remaining == 0) cur = target;
            }
            return cur;
        }
    }

    /// <summary>Rampe linéaire en décibels (progression régulière à l'oreille), sortie en gain linéaire.</summary>
    public sealed class DbRamp
    {
        double curDb, targetDb, step, lin;
        int remaining;
        public DbRamp(double db) { Jump(db); }
        public double CurrentDb { get { return curDb; } }
        public void Jump(double db) { curDb = db; targetDb = db; remaining = 0; lin = Db.ToLin(db); }
        public void SetTarget(double db, int samples)
        {
            if (samples < 1) samples = 1;
            if (db == targetDb && (remaining > 0 || curDb == db)) return;
            targetDb = db;
            if (db == curDb) { remaining = 0; return; }
            step = (db - curDb) / samples;
            remaining = samples;
        }
        public double Next()
        {
            if (remaining > 0)
            {
                curDb += step;
                remaining--;
                if (remaining == 0) curDb = targetDb;
                lin = Db.ToLin(curDb);
            }
            return lin;
        }
    }

    public static class Limits
    {
        public const double PreMin = -24, PreMax = 6;
        public const double VolMin = -30, VolMax = 12;
        public const double EqMin = -15, EqMax = 15;
        public const double ThrMin = -60, ThrMax = 0;
        public const double RatioMin = 1, RatioMax = 20;
        public const double AttMin = 1, AttMax = 200;
        public const double RelMin = 20, RelMax = 1000;
        public const double KneeMin = 0, KneeMax = 12;
        public const double MakeupMin = 0, MakeupMax = 24;
        public const double RampMs = 30.0;        // S2
        public const double FastMuteMs = 5.0;     // exception : sons de Windows
    }

    /// <summary>Réglages du traitement (copiés, jamais partagés entre threads).</summary>
    public sealed class ProcessingParams
    {
        public const int BandCount = 31;
        public double PreGainDb;
        public double VolumeDb;
        public double[] Eq = new double[BandCount];
        public bool CompOn;
        public double Threshold = -24, Ratio = 3, AttackMs = 10, ReleaseMs = 250, KneeDb = 6, MakeupDb = 0;

        public ProcessingParams Clone()
        {
            ProcessingParams p = (ProcessingParams)MemberwiseClone();
            p.Eq = (double[])Eq.Clone();
            return p;
        }

        public void ClampAll()
        {
            PreGainDb = Db.Snap(Db.Clamp(PreGainDb, Limits.PreMin, Limits.PreMax), 0.5);
            VolumeDb = Db.Snap(Db.Clamp(VolumeDb, Limits.VolMin, Limits.VolMax), 0.5);
            if (Eq == null || Eq.Length != BandCount) Eq = new double[BandCount];
            for (int i = 0; i < BandCount; i++)
            {
                if (double.IsNaN(Eq[i])) Eq[i] = 0;
                Eq[i] = Db.Clamp(Eq[i], Limits.EqMin, Limits.EqMax);
            }
            Threshold = Fix(Threshold, Limits.ThrMin, Limits.ThrMax, -24);
            Ratio = Fix(Ratio, Limits.RatioMin, Limits.RatioMax, 3);
            AttackMs = Fix(AttackMs, Limits.AttMin, Limits.AttMax, 10);
            ReleaseMs = Fix(ReleaseMs, Limits.RelMin, Limits.RelMax, 250);
            KneeDb = Fix(KneeDb, Limits.KneeMin, Limits.KneeMax, 6);
            MakeupDb = Fix(MakeupDb, Limits.MakeupMin, Limits.MakeupMax, 0);
        }

        static double Fix(double v, double lo, double hi, double def)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return def;
            return Db.Clamp(v, lo, hi);
        }

        /// <summary>Même son (le volume ne fait pas partie d'un préréglage).</summary>
        public bool SameSoundAs(ProcessingParams o)
        {
            if (o == null) return false;
            if (!Near(PreGainDb, o.PreGainDb) || CompOn != o.CompOn) return false;
            for (int i = 0; i < BandCount; i++) if (!Near(Eq[i], o.Eq[i])) return false;
            return Near(Threshold, o.Threshold) && Near(Ratio, o.Ratio) && Near(AttackMs, o.AttackMs)
                && Near(ReleaseMs, o.ReleaseMs) && Near(KneeDb, o.KneeDb) && Near(MakeupDb, o.MakeupDb);
        }

        static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-6; }

        public bool EqFlat()
        {
            for (int i = 0; i < BandCount; i++) if (Eq[i] != 0) return false;
            return true;
        }
    }

    /// <summary>Courbe statique du compresseur (genou doux) — utilisée par le traitement ET le graphe (F35).</summary>
    public static class CompressorCurve
    {
        /// <returns>gain (dB, ≤ 0) appliqué pour un niveau d'entrée x (dBFS crête).</returns>
        public static double GainDb(double x, double threshold, double ratio, double knee)
        {
            double over = x - threshold;
            if (knee > 1e-9 && 2 * Math.Abs(over) <= knee)
            {
                double d = over + knee / 2;
                return (1.0 / ratio - 1.0) * d * d / (2 * knee);
            }
            if (over <= 0) return 0;
            return (1.0 / ratio - 1.0) * over;
        }

        /// <summary>Niveau de sortie de la chaîne (après volume et limiteur) pour un niveau x à l'entrée du compresseur.</summary>
        public static double ChainOutDb(double x, ProcessingParams p, bool raw)
        {
            if (raw) return Math.Min(x, Processor.CeilingDb);
            double y = x;
            if (p.CompOn) y += GainDb(x, p.Threshold, p.Ratio, p.KneeDb) + p.MakeupDb;
            y += p.VolumeDb;
            return Math.Min(y, Processor.CeilingDb);
        }
    }

    /// <summary>
    /// Égaliseur graphique précis : 31 filtres en cloche au tiers d'octave dont les gains sont
    /// calculés pour que la réponse réelle passe par les curseurs (matrice d'interaction + itérations de Newton).
    /// </summary>
    public sealed class GraphicEqDesign
    {
        public const int N = 31;
        public static readonly double[] Nominal = {
            20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800,
            1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000 };
        public static readonly string[] Labels = {
            "20", "25", "31,5", "40", "50", "63", "80", "100", "125", "160", "200", "250", "315", "400", "500", "630", "800",
            "1k", "1,25k", "1,6k", "2k", "2,5k", "3,15k", "4k", "5k", "6,3k", "8k", "10k", "12,5k", "16k", "20k" };
        public static readonly double[] Centers = MakeCenters();

        /// <summary>Largeur de chaque cloche, en octaves (réglée par les tests de planéité).</summary>
        public const double BwOctaves = 0.8;
        const double DesignGain = 12.0;
        public const double MaxFilterGainDb = 40.0;
        const int GridPerBand = 12;

        public readonly double Fs;
        public readonly int Active;
        readonly double[] alpha = new double[N], cos0 = new double[N];
        readonly double[] cc1 = new double[N], cc2 = new double[N];   // cos(w), cos(2w) aux centres
        readonly double[] gridF, gridC1, gridC2;
        readonly double[,] lu;
        readonly int[] piv;

        static readonly object cacheLock = new object();
        static GraphicEqDesign cached;

        static double[] MakeCenters()
        {
            double[] c = new double[N];
            for (int k = 0; k < N; k++) c[k] = 1000.0 * Math.Pow(2.0, (k - 17) / 3.0);
            return c;
        }

        public static GraphicEqDesign For(double fs)
        {
            lock (cacheLock)
            {
                if (cached == null || cached.Fs != fs) cached = new GraphicEqDesign(fs);
                return cached;
            }
        }

        public GraphicEqDesign(double fs)
        {
            Fs = fs;
            int act = 0;
            while (act < N && Centers[act] < 0.46 * fs) act++;
            Active = act;
            for (int m = 0; m < N; m++)
            {
                double w0 = 2 * Math.PI * Math.Min(Centers[m], 0.46 * fs) / fs;
                cos0[m] = Math.Cos(w0);
                alpha[m] = Math.Sin(w0) * Math.Sinh(Math.Log(2) / 2 * BwOctaves * w0 / Math.Sin(w0));
                cc1[m] = Math.Cos(w0);
                cc2[m] = Math.Cos(2 * w0);
            }
            // grille dense pour vérifier la courbe entre les centres
            double fLo = Centers[0] / Math.Pow(2, 1.0 / 6);
            double fHi = Math.Min(Centers[Math.Max(0, Active - 1)] * Math.Pow(2, 1.0 / 6), 0.47 * fs);
            int count = (int)Math.Ceiling(Math.Log(fHi / fLo, 2) * 3 * GridPerBand) + 1;
            gridF = new double[count]; gridC1 = new double[count]; gridC2 = new double[count];
            for (int i = 0; i < count; i++)
            {
                double f = fLo * Math.Pow(fHi / fLo, i / (double)(count - 1));
                double w = 2 * Math.PI * f / fs;
                gridF[i] = f; gridC1[i] = Math.Cos(w); gridC2[i] = Math.Cos(2 * w);
            }
            // matrice d'interaction (réponse en dB de la bande m au centre k, pour un gain DesignGain)
            lu = new double[Active, Active];
            double A = AFromDb(DesignGain);
            for (int k = 0; k < Active; k++)
                for (int m = 0; m < Active; m++)
                    lu[k, m] = MagDb(A, alpha[m], cos0[m], cc1[k], cc2[k]) / DesignGain;
            piv = new int[Active];
            LuDecompose(lu, piv, Active);
        }

        static double AFromDb(double g) { return Math.Exp(g * Math.Log(10) / 40.0); }

        static double MagDb(double A, double alpha, double c0, double c1, double c2)
        {
            double b0 = 1 + alpha * A, b2 = 1 - alpha * A, a0 = 1 + alpha / A, a2 = 1 - alpha / A, b1 = -2 * c0;
            double num = b0 * b0 + b1 * b1 + b2 * b2 + 2 * (b0 * b1 + b1 * b2) * c1 + 2 * b0 * b2 * c2;
            double den = a0 * a0 + b1 * b1 + a2 * a2 + 2 * (a0 * b1 + b1 * a2) * c1 + 2 * a0 * a2 * c2;
            return 10 * Math.Log10(num / den);
        }

        /// <summary>Coefficients normalisés (a0 = 1) d'une cloche.</summary>
        public void Coeffs(int m, double gainDb, out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double A = AFromDb(gainDb), al = alpha[m];
            double a0 = 1 + al / A;
            b0 = (1 + al * A) / a0;
            b1 = (-2 * cos0[m]) / a0;
            b2 = (1 - al * A) / a0;
            a1 = b1;
            a2 = (1 - al / A) / a0;
        }

        /// <summary>Réponse réelle (dB) à la fréquence f pour des gains de filtres donnés (F14).</summary>
        public double ResponseDb(double[] filterGains, double f)
        {
            double w = 2 * Math.PI * Math.Min(f, 0.4999 * Fs) / Fs;
            double c1 = Math.Cos(w), c2 = Math.Cos(2 * w);
            double s = 0;
            for (int m = 0; m < Active; m++)
                if (filterGains[m] != 0) s += MagDb(AFromDb(filterGains[m]), alpha[m], cos0[m], c1, c2);
            return s;
        }

        double[] ResponseAtCenters(double[] g)
        {
            double[] r = new double[Active];
            for (int m = 0; m < Active; m++)
            {
                if (g[m] == 0) continue;
                double A = AFromDb(g[m]);
                for (int k = 0; k < Active; k++) r[k] += MagDb(A, alpha[m], cos0[m], cc1[k], cc2[k]);
            }
            return r;
        }

        /// <summary>Calcule les gains des 31 filtres pour des valeurs de curseurs.</summary>
        public double[] Solve(double[] sliders)
        {
            double[] g = new double[N];
            double[] t = new double[Active];
            bool any = false;
            double maxT = double.MinValue;
            for (int k = 0; k < Active; k++)
            {
                t[k] = sliders[k];
                if (t[k] != 0) any = true;
                if (t[k] > maxT) maxT = t[k];
            }
            if (!any || Active == 0) return g;   // tout à 0 : signal inchangé

            double[] sol = null;
            double[] gridResp = new double[gridF.Length];
            for (int pass = 0; pass < 80; pass++)
            {
                bool[] bad = new bool[Active];
                sol = Newton(t, bad);
                bool anyBad = false;
                for (int m = 0; m < Active; m++)
                {
                    if (Math.Abs(sol[m]) > MaxFilterGainDb) bad[m] = true;
                    if (bad[m]) anyBad = true;
                }
                GridResponse(sol, gridResp);
                for (int i = 0; i < gridF.Length; i++)
                {
                    if (gridResp[i] > maxT + 0.95)
                    {
                        int below = 0;
                        while (below + 1 < Active && Centers[below + 1] <= gridF[i]) below++;
                        bad[below] = true;
                        if (below + 1 < Active) bad[below + 1] = true;
                        anyBad = true;
                    }
                }
                if (!anyBad) break;
                // adoucissement LOCAL : seules les bandes en cause se rapprochent de leurs voisines
                double[] nt = (double[])t.Clone();
                for (int k = 0; k < Active; k++)
                {
                    if (!bad[k]) continue;
                    double nb;
                    if (Active == 1) nb = 0;
                    else if (k == 0) nb = t[1];
                    else if (k == Active - 1) nb = t[k - 1];
                    else nb = 0.5 * (t[k - 1] + t[k + 1]);
                    nt[k] = t[k] + 0.35 * (nb - t[k]);
                }
                t = nt;
            }
            for (int m = 0; m < Active; m++) g[m] = Db.Clamp(sol[m], -MaxFilterGainDb, MaxFilterGainDb);
            return g;
        }

        void GridResponse(double[] g, double[] outDb)
        {
            Array.Clear(outDb, 0, outDb.Length);
            for (int m = 0; m < Active; m++)
            {
                if (g[m] == 0) continue;
                double A = AFromDb(g[m]);
                for (int i = 0; i < gridF.Length; i++) outDb[i] += MagDb(A, alpha[m], cos0[m], gridC1[i], gridC2[i]);
            }
        }

        /// <summary>Itérations de Newton ; marque dans bad les bandes qui n'atteignent pas leur cible.</summary>
        double[] Newton(double[] t, bool[] bad)
        {
            double[] g = (double[])t.Clone();
            LuSolve(lu, piv, Active, g);
            double[] lastGood = new double[Active];
            double[] e = new double[Active];
            for (int it = 0; it < 30; it++)
            {
                bool blown = false;
                for (int m = 0; m < Active; m++) if (Math.Abs(g[m]) > 60 || double.IsNaN(g[m])) { blown = true; bad[m] = true; }
                if (blown) return lastGood;
                Array.Copy(g, lastGood, Active);
                double[] r = ResponseAtCenters(g);
                double maxErr = 0;
                for (int k = 0; k < Active; k++)
                {
                    e[k] = t[k] - r[k];
                    if (Math.Abs(e[k]) > maxErr) maxErr = Math.Abs(e[k]);
                }
                if (maxErr < 0.002) return g;
                LuSolve(lu, piv, Active, e);
                for (int m = 0; m < Active; m++) g[m] += e[m];
            }
            double[] rr = ResponseAtCenters(g);
            for (int k = 0; k < Active; k++) if (Math.Abs(t[k] - rr[k]) > 0.05) bad[k] = true;
            return g;
        }

        static void LuDecompose(double[,] a, int[] p, int n)
        {
            for (int i = 0; i < n; i++) p[i] = i;
            for (int c = 0; c < n; c++)
            {
                int best = c; double bv = Math.Abs(a[c, c]);
                for (int r = c + 1; r < n; r++) if (Math.Abs(a[r, c]) > bv) { bv = Math.Abs(a[r, c]); best = r; }
                if (best != c)
                {
                    for (int j = 0; j < n; j++) { double tmp = a[c, j]; a[c, j] = a[best, j]; a[best, j] = tmp; }
                    int tp = p[c]; p[c] = p[best]; p[best] = tp;
                }
                for (int r = c + 1; r < n; r++)
                {
                    a[r, c] /= a[c, c];
                    for (int j = c + 1; j < n; j++) a[r, j] -= a[r, c] * a[c, j];
                }
            }
        }

        static void LuSolve(double[,] a, int[] p, int n, double[] b)
        {
            double[] x = new double[n];
            for (int i = 0; i < n; i++) x[i] = b[p[i]];
            for (int i = 0; i < n; i++) for (int j = 0; j < i; j++) x[i] -= a[i, j] * x[j];
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = i + 1; j < n; j++) x[i] -= a[i, j] * x[j];
                x[i] /= a[i, i];
            }
            Array.Copy(x, b, n);
        }

        /// <summary>Vue 10 bandes (F12) : bandes de chaque octave 31,5 Hz … 16 kHz.</summary>
        public static readonly double[] OctaveCenters = { 31.5, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public static readonly string[] OctaveLabels = { "31,5", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
        /// <summary>Les 3 bandes au tiers d'octave d'une octave (la bande 20 Hz suit l'octave 31,5 Hz).</summary>
        public static int[] OctaveMembers(int octave)
        {
            int c = 2 + 3 * octave;   // indice de la bande centrale
            return new int[] { c - 1, c, c + 1 };
        }

        public static double OctaveMean(double[] eq, int octave)
        {
            int[] m = OctaveMembers(octave);
            return (eq[m[0]] + eq[m[1]] + eq[m[2]]) / 3.0;
        }

        /// <summary>Déplace les 3 bandes de l'octave pour que leur moyenne vaille v.</summary>
        public static void SetOctave(double[] eq, int octave, double v)
        {
            int[] m = OctaveMembers(octave);
            double delta = v - OctaveMean(eq, octave);
            for (int i = 0; i < 3; i++) eq[m[i]] = Db.Clamp(eq[m[i]] + delta, Limits.EqMin, Limits.EqMax);
            if (octave == 0) eq[0] = Db.Clamp(eq[0] + delta, Limits.EqMin, Limits.EqMax);
        }
    }

    /// <summary>Limiteur à anticipation courte : attaque immédiate, ne dépasse jamais le plafond (S1, F16).</summary>
    public sealed class Limiter
    {
        readonly int n, win, cap;
        readonly double ceil, rel;
        readonly double[] dl, dr;
        int dpos;
        readonly double[] dqVal; readonly long[] dqIdx;
        int dqHead, dqTail, dqCount;
        readonly double[] box; int bpos; double boxSum;
        double env = 1;
        long idx;
        public double MaxGrDb;

        public Limiter(double fs, double ceilLin, double lookaheadMs, double releaseMs)
        {
            n = Math.Max(1, (int)Math.Round(lookaheadMs * 0.001 * fs));
            win = n + 1;
            cap = win + 2;
            ceil = ceilLin;
            rel = Math.Exp(-1.0 / (releaseMs * 0.001 * fs));
            dl = new double[n]; dr = new double[n];
            dqVal = new double[cap]; dqIdx = new long[cap];
            box = new double[win];
            for (int i = 0; i < win; i++) box[i] = 1.0;
            boxSum = win;
        }

        public int Latency { get { return n; } }

        public void Process(ref double l, ref double r)
        {
            double al = l < 0 ? -l : l, ar = r < 0 ? -r : r;
            double pk = al > ar ? al : ar;
            double rq = pk > ceil ? ceil / pk : 1.0;
            while (dqCount > 0)
            {
                int last = dqTail == 0 ? cap - 1 : dqTail - 1;
                if (dqVal[last] >= rq) { dqTail = last; dqCount--; } else break;
            }
            dqVal[dqTail] = rq; dqIdx[dqTail] = idx;
            dqTail++; if (dqTail == cap) dqTail = 0;
            dqCount++;
            while (dqIdx[dqHead] <= idx - win) { dqHead++; if (dqHead == cap) dqHead = 0; dqCount--; }
            double m = dqVal[dqHead];
            if (m <= env) env = m; else env = m - (m - env) * rel;
            boxSum += env - box[bpos];
            box[bpos] = env;
            bpos++;
            if (bpos == win)
            {
                bpos = 0;
                double s = 0;
                for (int i = 0; i < win; i++) s += box[i];
                boxSum = s;
            }
            double g = boxSum / win;
            if (g > 1) g = 1;
            double ol = dl[dpos], orr = dr[dpos];
            dl[dpos] = l; dr[dpos] = r;
            dpos++; if (dpos == n) dpos = 0;
            ol *= g; orr *= g;
            if (ol > ceil) ol = ceil; else if (ol < -ceil) ol = -ceil;
            if (orr > ceil) orr = ceil; else if (orr < -ceil) orr = -ceil;
            if (g < 0.98855)   // > 0,1 dB
            {
                double grdb = -20 * Math.Log10(g);
                if (grdb > MaxGrDb) MaxGrDb = grdb;
            }
            idx++;
            l = ol; r = orr;
        }
    }

    /// <summary>La chaîne complète, traitée par blocs stéréo entrelacés.</summary>
    public sealed class Processor
    {
        public const double CeilingDb = -1.0;
        public static readonly double CeilingLin = Math.Pow(10, -1.0 / 20) * 0.99999;
        const int Sub = 32;

        double fs;
        int rampN, rampSubs;
        GraphicEqDesign design;
        readonly double[] eqCur = new double[31], eqTgt = new double[31], eqStep = new double[31];
        int eqRemain;
        readonly double[] cb0 = new double[31], cb1 = new double[31], cb2 = new double[31], ca1 = new double[31], ca2 = new double[31];
        readonly double[] zl1 = new double[31], zl2 = new double[31], zr1 = new double[31], zr2 = new double[31];
        readonly int[] onIdx = new int[31];
        int nOn;
        DbRamp pre = new DbRamp(0), vol = new DbRamp(0);
        GainRamp makeup = new GainRamp(0), compAmt = new GainRamp(0), rawMix = new GainRamp(0);
        double thr = -24, ratio = 3, knee = 6, thrS, ratioS, kneeS;
        int compRemain;
        double attCoef, relCoef, gr, grHold, kneeStartLin;
        Limiter lim;
        ProcessingParams cur;
        double[] curGains;
        bool first = true, raw;

        // Mesures, accumulées jusqu'à lecture par le moteur.
        public double InPeak, CompInPeak, OutPeak, MaxCompGrDb;

        public double SampleRate { get { return fs; } }
        public int LatencyFrames { get { return lim == null ? 0 : lim.Latency; } }
        public double LimiterGrDb { get { return lim == null ? 0 : lim.MaxGrDb; } }
        public void ResetLimiterMeter() { if (lim != null) lim.MaxGrDb = 0; }
        public double[] FilterGains { get { return curGains; } }

        public Processor(double sampleRate) { Prepare(sampleRate); }

        public void Prepare(double sampleRate)
        {
            fs = sampleRate;
            design = GraphicEqDesign.For(fs);
            rampN = (int)Math.Ceiling(Limits.RampMs * 0.001 * fs) + Sub;
            rampSubs = (rampN + Sub - 1) / Sub;
            lim = new Limiter(fs, CeilingLin, 1.5, 150);
            Array.Clear(zl1, 0, 31); Array.Clear(zl2, 0, 31); Array.Clear(zr1, 0, 31); Array.Clear(zr2, 0, 31);
            gr = 0; grHold = 0;
            if (cur != null)
            {
                ProcessingParams p = cur; cur = null; first = true;
                SetParams(p, design.Solve(p.Eq));
            }
        }

        public GraphicEqDesign Design { get { return design; } }

        public void SetParams(ProcessingParams p, double[] filterGains)
        {
            cur = p.Clone();
            curGains = (double[])filterGains.Clone();
            attCoef = Math.Exp(-1.0 / (p.AttackMs * 0.001 * fs));
            relCoef = Math.Exp(-1.0 / (p.ReleaseMs * 0.001 * fs));
            if (first)
            {
                first = false;
                pre.Jump(p.PreGainDb);
                vol.Jump(p.VolumeDb);
                makeup.Jump(p.MakeupDb);
                compAmt.Jump(p.CompOn ? 1 : 0);
                thr = p.Threshold; ratio = p.Ratio; knee = p.KneeDb; compRemain = 0;
                for (int m = 0; m < 31; m++) { eqCur[m] = filterGains[m]; eqTgt[m] = filterGains[m]; }
                eqRemain = 0;
                UpdateCoeffs();
                return;
            }
            pre.SetTarget(p.PreGainDb, rampN);
            vol.SetTarget(p.VolumeDb, rampN);
            if (compAmt.Current == 0 && !compAmt.Ramping)
            {
                // compresseur inactif : ses réglages n'ont aucun effet audible, on les prend tout de suite ;
                // seule la mise en marche (dosage 0 -> 1) est progressive.
                thr = p.Threshold; ratio = p.Ratio; knee = p.KneeDb; compRemain = 0;
                makeup.Jump(p.MakeupDb);
            }
            else
            {
                makeup.SetTarget(p.MakeupDb, rampN);
                thrS = (p.Threshold - thr) / rampSubs; ratioS = (p.Ratio - ratio) / rampSubs; kneeS = (p.KneeDb - knee) / rampSubs;
                compRemain = rampSubs;
            }
            compAmt.SetTarget(p.CompOn ? 1 : 0, rampN);
            for (int m = 0; m < 31; m++)
            {
                eqTgt[m] = filterGains[m];
                eqStep[m] = (eqTgt[m] - eqCur[m]) / rampSubs;
            }
            eqRemain = rampSubs;
        }

        public void SetRaw(bool on)
        {
            raw = on;
            rawMix.SetTarget(on ? 1 : 0, rampN);
        }

        public bool Raw { get { return raw; } }

        void UpdateCoeffs()
        {
            nOn = 0;
            for (int m = 0; m < 31; m++)
            {
                if (eqCur[m] == 0 && eqTgt[m] == 0)
                {
                    // filtre neutre : on garde l'état à zéro pour une reprise propre
                    zl1[m] = zl2[m] = zr1[m] = zr2[m] = 0;
                    continue;
                }
                double b0, b1, b2, a1, a2;
                design.Coeffs(m, eqCur[m], out b0, out b1, out b2, out a1, out a2);
                cb0[m] = b0; cb1[m] = b1; cb2[m] = b2; ca1[m] = a1; ca2[m] = a2;
                onIdx[nOn++] = m;
            }
        }

        void SubBlockUpdate()
        {
            if (eqRemain > 0)
            {
                eqRemain--;
                for (int m = 0; m < 31; m++) eqCur[m] = eqRemain == 0 ? eqTgt[m] : eqCur[m] + eqStep[m];
                UpdateCoeffs();
            }
            if (compRemain > 0)
            {
                compRemain--;
                if (compRemain == 0) { thr = cur.Threshold; ratio = cur.Ratio; knee = cur.KneeDb; }
                else { thr += thrS; ratio += ratioS; knee += kneeS; }
            }
            kneeStartLin = Db.ToLin(thr - knee / 2) * 0.999;
        }

        /// <summary>Traite frames trames stéréo entrelacées (sur place).</summary>
        public void Process(float[] buf, int frames)
        {
            int i = 0;
            double inPk = InPeak, cPk = CompInPeak, oPk = OutPeak, mGr = MaxCompGrDb;
            while (i < frames)
            {
                int end = Math.Min(frames, i + Sub);
                SubBlockUpdate();
                for (int k = i; k < end; k++)
                {
                    double L = buf[2 * k], R = buf[2 * k + 1];
                    double aL = L < 0 ? -L : L, aR = R < 0 ? -R : R;
                    if (aL > inPk) inPk = aL;
                    if (aR > inPk) inPk = aR;
                    double g = pre.Next();
                    double xl = L * g, xr = R * g;
                    for (int b = 0; b < nOn; b++)
                    {
                        int m = onIdx[b];
                        double yl = cb0[m] * xl + zl1[m];
                        zl1[m] = cb1[m] * xl - ca1[m] * yl + zl2[m];
                        zl2[m] = cb2[m] * xl - ca2[m] * yl;
                        xl = yl;
                        double yr = cb0[m] * xr + zr1[m];
                        zr1[m] = cb1[m] * xr - ca1[m] * yr + zr2[m];
                        zr2[m] = cb2[m] * xr - ca2[m] * yr;
                        xr = yr;
                    }
                    double cl = xl < 0 ? -xl : xl, cr = xr < 0 ? -xr : xr;
                    if (cr > cl) cl = cr;
                    if (cl > cPk) cPk = cl;
                    double amt = compAmt.Next(), mk = makeup.Next();
                    double gDb = 0;
                    if (amt > 0)
                    {
                        double tg = 0;
                        if (cl > kneeStartLin) tg = -CompressorCurve.GainDb(20 * Math.Log10(cl), thr, ratio, knee);
                        // détecteur crête découplé : maintien avec relâchement, puis attaque
                        double held = relCoef * grHold + (1 - relCoef) * tg;
                        grHold = tg > held ? tg : held;
                        gr = attCoef * gr + (1 - attCoef) * grHold;
                        double eff = gr * amt;
                        if (eff > mGr) mGr = eff;
                        gDb = amt * (mk - gr);
                    }
                    else { gr = 0; grHold = 0; }
                    double cg = (gDb != 0 ? Math.Exp(gDb * Db.Ln10Over20) : 1.0) * vol.Next();
                    double pl = xl * cg, pr = xr * cg;
                    double rm = rawMix.Next();
                    if (rm > 0) { pl = pl * (1 - rm) + L * rm; pr = pr * (1 - rm) + R * rm; }
                    lim.Process(ref pl, ref pr);
                    float fl = (float)pl, fr = (float)pr;
                    buf[2 * k] = fl; buf[2 * k + 1] = fr;
                    double ao = pl < 0 ? -pl : pl, bo = pr < 0 ? -pr : pr;
                    if (ao > oPk) oPk = ao;
                    if (bo > oPk) oPk = bo;
                }
                i = end;
            }
            InPeak = inPk; CompInPeak = cPk; OutPeak = oPk; MaxCompGrDb = mGr;
        }

        public void ResetMeters() { InPeak = 0; CompInPeak = 0; OutPeak = 0; MaxCompGrDb = 0; }
    }
}
