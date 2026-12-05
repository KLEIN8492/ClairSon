// ClairSon — tests sans matériel audio (§6). Exécutés sur le Mac (dotnet) et à l'installation sur le PC.
// Aucun test n'ouvre de périphérique audio : rien ne peut sortir sur les haut-parleurs.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace ClairSon
{
    public static class SelfTest
    {
        static int failures, checks;
        static Action<string> log;
        static string current;
        /// <summary>Dossier de travail des tests (sur le PC : dans le dossier de l'application, seul endroit autorisé en écriture).</summary>
        public static string ScratchRoot = Path.GetTempPath();

        static void Check(bool ok, string what)
        {
            checks++;
            if (!ok) { failures++; log("  ÉCHEC [" + current + "] " + what); }
        }

        public static int RunAll(Action<string> output, bool quick)
        {
            log = output; failures = 0; checks = 0;
            List<KeyValuePair<string, Action>> tests = new List<KeyValuePair<string, Action>>();
            tests.Add(T("égaliseur neutre", EqNeutral));
            tests.Add(T("égaliseur gain par bande", EqPerBand));
            tests.Add(T("égaliseur sinus réel", EqSine));
            tests.Add(T("égaliseur plateau", EqPlateau));
            tests.Add(T("égaliseur dépassement et adoucissement local", EqOvershoot));
            tests.Add(T("égaliseur préréglages fournis", EqPresets));
            tests.Add(T("vue 10 bandes", TenBand));
            tests.Add(T("compresseur : courbe = traitement", CompCurve));
            tests.Add(T("limiteur : aucun dépassement", LimiterNoOvershoot));
            tests.Add(T("rampes de gain", Ramps));
            tests.Add(T("spectre", Spectrum));
            tests.Add(T("réglages", SettingsTests));
            tests.Add(T("préréglages", PresetTests));
            tests.Add(T("dérive d'horloge", Drift));
            tests.Add(T("veille et pause", VeilleAndPause));
            if (!quick) tests.Add(T("mise à jour", UpdateTests));
            foreach (KeyValuePair<string, Action> t in tests)
            {
                current = t.Key;
                int before = failures;
                try { t.Value(); }
                catch (Exception ex) { failures++; log("  ÉCHEC [" + current + "] exception : " + ex); }
                log((failures == before ? "ok     " : "ÉCHEC  ") + t.Key);
            }
            log(string.Format("{0} vérifications, {1} échec(s).", checks, failures));
            return failures;
        }

        static KeyValuePair<string, Action> T(string n, Action a) { return new KeyValuePair<string, Action>(n, a); }

        // ---------- outils ----------
        static float[] Sine(double fs, double f, double amp, int frames)
        {
            float[] b = new float[frames * 2];
            for (int i = 0; i < frames; i++) { float v = (float)(amp * Math.Sin(2 * Math.PI * f * i / fs)); b[2 * i] = v; b[2 * i + 1] = v; }
            return b;
        }

        static float[] Noise(int frames, double amp, int seed)
        {
            Random r = new Random(seed);
            float[] b = new float[frames * 2];
            for (int i = 0; i < b.Length; i++) b[i] = (float)(amp * (r.NextDouble() * 2 - 1));
            return b;
        }

        static double Peak(float[] b, int fromFrame, int toFrame)
        {
            double p = 0;
            for (int i = fromFrame * 2; i < toFrame * 2; i++) p = Math.Max(p, Math.Abs(b[i]));
            return p;
        }

        static Processor MakeProc(double fs, ProcessingParams p)
        {
            Processor pr = new Processor(fs);
            pr.SetParams(p, GraphicEqDesign.For(fs).Solve(p.Eq));
            return pr;
        }

        static void RunBlocks(Processor pr, float[] buf)
        {
            int frames = buf.Length / 2, block = 480;
            float[] tmp = new float[block * 2];
            for (int i = 0; i < frames; i += block)
            {
                int n = Math.Min(block, frames - i);
                Array.Copy(buf, i * 2, tmp, 0, n * 2);
                pr.Process(tmp, n);
                Array.Copy(tmp, 0, buf, i * 2, n * 2);
            }
        }

        // ---------- égaliseur ----------
        static void EqNeutral()
        {
            foreach (double fs in new double[] { 44100, 48000 })
            {
                ProcessingParams p = new ProcessingParams();
                double[] g = GraphicEqDesign.For(fs).Solve(p.Eq);
                bool allZero = true;
                foreach (double x in g) if (x != 0) allZero = false;
                Check(allZero, "tous les curseurs à 0 doivent donner des filtres neutres");
                Processor pr = MakeProc(fs, p);
                float[] input = Noise(20000, 0.5, 1);
                float[] buf = (float[])input.Clone();
                RunBlocks(pr, buf);
                int lat = pr.LatencyFrames;
                double maxDiff = 0;
                for (int i = lat; i < 20000; i++)
                    for (int c = 0; c < 2; c++) maxDiff = Math.Max(maxDiff, Math.Abs(buf[2 * i + c] - input[2 * (i - lat) + c]));
                Check(maxDiff < 1e-6, "signal inchangé à " + fs + " Hz (écart " + maxDiff + ")");
            }
        }

        static void EqPerBand()
        {
            foreach (double fs in new double[] { 44100, 48000 })
            {
                GraphicEqDesign d = GraphicEqDesign.For(fs);
                // au-delà de fs/4 (≈ 11-12 kHz) les cloches sont comprimées par Nyquist : une coupe isolée peut déborder
                // un peu sur sa voisine pour respecter « +1 dB maximum » ; la courbe affichée reste la réponse réelle.
                // (bande 20 kHz à 44,1 kHz) la cloche est comprimée par Nyquist : courbe affichée réelle, pas d'exigence
                for (int k = 0; k < d.Active; k++)
                {
                    if (GraphicEqDesign.Centers[k] > 0.25 * fs) continue;
                    foreach (double v in new double[] { 6, -6, 15, -15 })
                    {
                        double[] s = new double[31]; s[k] = v;
                        double[] g = d.Solve(s);
                        double r = d.ResponseDb(g, GraphicEqDesign.Centers[k]);
                        bool notch = v < 0 && Math.Abs(v) > 12;   // encoche isolée très profonde : peut être adoucie
                        if (!notch) Check(Math.Abs(r - v) < 0.1, "bande " + GraphicEqDesign.Labels[k] + " à " + v + " dB → " + r.ToString("0.00"));
                        for (int j = 0; j < d.Active; j++)
                            if (j != k && !notch && GraphicEqDesign.Centers[j] <= 0.25 * fs) Check(Math.Abs(d.ResponseDb(g, GraphicEqDesign.Centers[j])) < 0.1, "bande voisine " + GraphicEqDesign.Labels[j] + " doit rester à 0");
                    }
                }
            }
        }

        static void EqSine()
        {
            double fs = 48000;
            foreach (int k in new int[] { 7, 17, 27 })
            {
                ProcessingParams p = new ProcessingParams();
                p.Eq[k] = 6; p.VolumeDb = -12;   // marge sous le plafond
                Processor pr = MakeProc(fs, p);
                double f = GraphicEqDesign.Centers[k];
                float[] buf = Sine(fs, f, 0.25, 48000);
                RunBlocks(pr, buf);
                double outDb = Db.ToDb(Peak(buf, 24000, 48000)) - Db.ToDb(0.25);
                Check(Math.Abs(outDb - (6 - 12)) < 0.15, "sinus " + Math.Round(f) + " Hz : " + outDb.ToString("0.00") + " dB attendu -6");
            }
        }

        static void EqPlateau()
        {
            foreach (double fs in new double[] { 44100, 48000 })
            {
                GraphicEqDesign d = GraphicEqDesign.For(fs);
                foreach (double v in new double[] { -6, -15, 10 })
                {
                    double[] s = new double[31];
                    for (int i = 8; i <= 15; i++) s[i] = v;
                    double[] g = d.Solve(s);
                    double mn = 1e9, mx = -1e9;
                    double f0 = GraphicEqDesign.Centers[9], f1 = GraphicEqDesign.Centers[14];
                    for (int i = 0; i <= 300; i++)
                    {
                        double r = d.ResponseDb(g, f0 * Math.Pow(f1 / f0, i / 300.0));
                        mn = Math.Min(mn, r); mx = Math.Max(mx, r);
                    }
                    Check(mx - mn < 0.2, "plateau " + v + " dB : ondulation " + (mx - mn).ToString("0.000") + " dB");
                    for (int k = 8; k <= 15; k++) Check(Math.Abs(d.ResponseDb(g, GraphicEqDesign.Centers[k]) - v) < 0.1, "plateau : centre " + GraphicEqDesign.Labels[k]);
                }
            }
        }

        static void EqOvershoot()
        {
            GraphicEqDesign d = GraphicEqDesign.For(48000);
            Random rnd = new Random(7);
            for (int t = 0; t < 60; t++)
            {
                double[] s = new double[31];
                for (int i = 0; i < 31; i++) s[i] = Math.Round((rnd.NextDouble() * 30 - 15) * 2) / 2;
                double max = double.MinValue; foreach (double x in s) max = Math.Max(max, x);
                double[] g = d.Solve(s);
                double worst = double.MinValue;
                for (int i = 0; i <= 1500; i++) worst = Math.Max(worst, d.ResponseDb(g, 20 * Math.Pow(1000, i / 1500.0)));
                Check(worst <= max + 1.0, "dépassement " + (worst - max).ToString("0.00") + " dB (essai " + t + ")");
            }
            // encoche irréalisable : adoucie seulement localement
            double[] n = new double[31];
            n[14] = 15; n[15] = -15; n[16] = 15; n[26] = 6;
            double[] gn = d.Solve(n);
            Check(Math.Abs(d.ResponseDb(gn, GraphicEqDesign.Centers[26]) - 6) < 0.1, "une bande éloignée de l'encoche garde sa valeur");
            Check(Math.Abs(d.ResponseDb(gn, GraphicEqDesign.Centers[5])) < 0.1, "une bande à 0 éloignée reste à 0");
        }

        static void EqPresets()
        {
            GraphicEqDesign d = GraphicEqDesign.For(48000);
            foreach (Preset p in PresetStore.MakeBuiltins())
            {
                double[] g = d.Solve(p.Params.Eq);
                for (int k = 0; k < 31; k++)
                    Check(Math.Abs(d.ResponseDb(g, GraphicEqDesign.Centers[k]) - p.Params.Eq[k]) < 0.1, p.Name + " : bande " + GraphicEqDesign.Labels[k]);
            }
        }

        static void TenBand()
        {
            double[] eq = new double[31];
            eq[4] = 3; eq[5] = 0; eq[6] = -3;
            Check(Math.Abs(GraphicEqDesign.OctaveMean(eq, 1)) < 1e-9, "moyenne de l'octave 63 Hz");
            GraphicEqDesign.SetOctave(eq, 1, 4);
            Check(Math.Abs(GraphicEqDesign.OctaveMean(eq, 1) - 4) < 1e-9, "le curseur 10 bandes donne la moyenne demandée");
            Check(Math.Abs(eq[4] - 7) < 1e-9 && Math.Abs(eq[5] - 4) < 1e-9 && Math.Abs(eq[6] - 1) < 1e-9, "les 3 bandes bougent ensemble");
            Check(eq[3] == 0 && eq[7] == 0, "les octaves voisines ne bougent pas");
            for (int o = 0; o < 10; o++)
            {
                int[] m = GraphicEqDesign.OctaveMembers(o);
                Check(Math.Abs(GraphicEqDesign.Nominal[m[1]] - GraphicEqDesign.OctaveCenters[o]) < 0.01, "octave " + GraphicEqDesign.OctaveLabels[o]);
            }
            double[] e2 = new double[31];
            GraphicEqDesign.SetOctave(e2, 9, 15); GraphicEqDesign.SetOctave(e2, 9, 20);
            foreach (double x in e2) Check(x <= 15, "bornes ±15 respectées");
        }

        // ---------- compresseur ----------
        static void CompCurve()
        {
            double fs = 48000;
            ProcessingParams p = new ProcessingParams();
            p.CompOn = true; p.Threshold = -30; p.Ratio = 4; p.KneeDb = 6; p.MakeupDb = 6; p.AttackMs = 5; p.ReleaseMs = 200; p.VolumeDb = -2;
            for (double lvl = -54; lvl <= 0; lvl += 6)
            {
                Processor pr = MakeProc(fs, p);
                double amp = Db.ToLin(lvl);
                float[] buf = Sine(fs, 1000, amp, 48000);
                RunBlocks(pr, buf);
                double measured = Db.ToDb(Peak(buf, 38400, 48000));
                double curve = CompressorCurve.ChainOutDb(lvl, p, false);
                Check(Math.Abs(measured - curve) < 0.5, "entrée " + lvl + " dB : traitement " + measured.ToString("0.00") + " / courbe " + curve.ToString("0.00"));
            }
            // genou : continuité et pente
            double a = CompressorCurve.GainDb(-33.0001, -30, 4, 6), b = CompressorCurve.GainDb(-32.9999, -30, 4, 6);
            Check(Math.Abs(a - b) < 1e-3, "courbe continue au début du genou");
            Check(Math.Abs(CompressorCurve.GainDb(-10, -30, 4, 6) - (-15)) < 1e-9, "au-dessus du genou : pente 1/taux");
        }

        static void LimiterNoOvershoot()
        {
            double fs = 48000;
            double ceil = Db.ToLin(Processor.CeilingDb);
            ProcessingParams p = new ProcessingParams();
            p.VolumeDb = 12; p.PreGainDb = 6;
            for (int i = 0; i < 31; i++) p.Eq[i] = 15;
            foreach (bool raw in new bool[] { false, true })
            {
                Processor pr = MakeProc(fs, p);
                pr.SetRaw(raw);
                float[] buf = Noise(96000, 1.0, 3);
                // salves et sauts
                for (int i = 20000; i < 20100; i++) { buf[2 * i] = 1; buf[2 * i + 1] = -1; }
                for (int i = 50000; i < 50001; i++) { buf[2 * i] = 1; }
                RunBlocks(pr, buf);
                Check(Peak(buf, 0, 96000) <= ceil + 1e-6, "crête " + Db.ToDb(Peak(buf, 0, 96000)).ToString("0.000") + " dBFS (brut=" + raw + ")");
                Check(pr.LimiterGrDb > 0.1, "l'indicateur du limiteur s'allume");
            }
            // un signal sous le plafond n'est pas touché
            Processor quiet = MakeProc(fs, new ProcessingParams());
            float[] q = Sine(fs, 440, 0.5, 9600);
            RunBlocks(quiet, q);
            Check(quiet.LimiterGrDb == 0, "pas de réduction sous le plafond");
        }

        /// <summary>Enveloppe (dB) par fenêtres de 1 ms d'un sinus 1 kHz traité.</summary>
        static double[] Envelope(float[] buf, int frames, int win)
        {
            double[] e = new double[frames / win];
            for (int w = 0; w < e.Length; w++) e[w] = Db.ToDb(Peak(buf, w * win, w * win + win));
            return e;
        }

        static void Ramps()
        {
            double fs = 48000;
            string[] names = { "volume", "pré-gain", "préréglage", "brut/traité", "compensation du compresseur", "compresseur marche" };
            for (int t = 0; t < names.Length; t++)
            {
                ProcessingParams a = new ProcessingParams(); a.VolumeDb = -12;
                if (t == 4) { a.CompOn = true; a.Threshold = -10; }
                Processor pr = MakeProc(fs, a);
                float[] warm = Sine(fs, 1000, 0.1, 9600);
                pr.Process(warm, 9600);
                ProcessingParams b = a.Clone();
                if (t == 0) b.VolumeDb = 6;
                if (t == 1) b.PreGainDb = 6;
                if (t == 2) { b = PresetStore.MakeBuiltins()[2].Params.Clone(); b.VolumeDb = -12; }
                if (t == 4) b.MakeupDb = 12;
                if (t == 5) { b.CompOn = true; b.Threshold = -50; b.Ratio = 10; b.AttackMs = 1; }
                if (t == 3) pr.SetRaw(true); else pr.SetParams(b, GraphicEqDesign.For(fs).Solve(b.Eq));
                // le sinus continue sans rupture de phase
                float[] buf = new float[9600 * 2];
                for (int i = 0; i < 9600; i++) { float v = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * (i + 9600) / fs)); buf[2 * i] = v; buf[2 * i + 1] = v; }
                pr.Process(buf, 9600);
                double[] env = Envelope(buf, 9600, 48);
                double startDb = Db.ToDb(Peak(warm, 9600 - 480, 9600)), endDb = env[env.Length - 1];
                double total = Math.Abs(endDb - startDb);
                double maxStep = Math.Abs(env[0] - startDb), maxLin = Math.Abs(Db.ToLin(env[0]) - Db.ToLin(startDb));
                for (int i = 1; i < env.Length; i++)
                {
                    maxStep = Math.Max(maxStep, Math.Abs(env[i] - env[i - 1]));
                    maxLin = Math.Max(maxLin, Math.Abs(Db.ToLin(env[i]) - Db.ToLin(env[i - 1])));
                }
                double totalLin = Math.Abs(Db.ToLin(endDb) - Db.ToLin(startDb));
                Check(total > 0.5, names[t] + " : le changement doit avoir lieu (" + total.ToString("0.0") + " dB)");
                // une rampe de 30 ms ou plus (en dB ou en amplitude) déplace au plus 1/30 du total par milliseconde (marge 1,6)
                bool okDb = maxStep <= total / 30.0 * 1.6 + 0.05;
                bool okLin = maxLin <= totalLin / 30.0 * 1.6 + 1e-4;
                Check(okDb || okLin, names[t] + " : " + maxStep.ToString("0.00") + " dB/ms pour " + total.ToString("0.0") + " dB (rampe < 30 ms)");
            }
            GainRamp r = new GainRamp(0);
            r.SetTarget(1, 1440);
            int n = 0; while (r.Current < 1) { r.Next(); n++; }
            Check(n == 1440, "la rampe atteint exactement sa cible");
            // redemander la même cible ne relance pas la rampe (le moteur la redemande à chaque cycle)
            GainRamp r2 = new GainRamp(0);
            r2.SetTarget(1, 1440);
            int n2 = 0;
            while (r2.Current < 1) { r2.Next(); n2++; if (n2 % 100 == 0) r2.SetTarget(1, 1440); }
            Check(n2 == 1440, "la même cible redemandée garde la durée de 30 ms (" + n2 + ")");
        }

        static void Spectrum()
        {
            SpectrumAnalyzer sa = new SpectrumAnalyzer();
            double fs = 48000;
            float[] s = Sine(fs, 1000, Db.ToLin(-12), 8192);
            sa.Push(s, 8192);
            double[] f = { 100, 1000, 10000 };
            double[] o = new double[3];
            sa.Compute(fs, f, o, 0);
            Check(Math.Abs(o[1] - (-12)) < 1.0, "sinus -12 dBFS lu à " + o[1].ToString("0.0"));
            Check(o[0] < -60 && o[2] < -60, "pas de fuite loin du sinus (" + o[0].ToString("0") + ", " + o[2].ToString("0") + ")");
        }

        // ---------- réglages ----------
        static string TempDir()
        {
            string d = Path.Combine(ScratchRoot, "clairson-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void SettingsTests()
        {
            string dir = TempDir();
            try
            {
                AppSettings s0 = AppSettings.Load(dir);
                Check(s0.Params.VolumeDb == 0 && s0.VeilleEnabled && s0.SystemSoundsToAids && s0.AutoRestoreSpeakers, "valeurs par défaut sans fichier");
                AppSettings s = new AppSettings();
                s.OutputId = "{0.0.0.00000000}.{abc}"; s.OutputName = "Prothèses [stéréo] = test";
                s.Params.VolumeDb = -7.5; s.Params.Eq[3] = 4.5; s.Params.CompOn = true; s.Params.Ratio = 5;
                s.View10 = true; s.WinX = 120; s.WinY = -5; s.VeilleDelay = 12; s.SystemSoundsToAids = false; s.PresetName = "Mon [son]";
                s.Save(dir);
                AppSettings r = AppSettings.Load(dir);
                Check(r.OutputId == s.OutputId && r.OutputName == s.OutputName, "sortie relue");
                Check(r.Params.VolumeDb == -7.5 && r.Params.Eq[3] == 4.5 && r.Params.CompOn && r.Params.Ratio == 5, "traitement relu");
                Check(r.View10 && r.WinX == 120 && r.WinY == -5 && r.VeilleDelay == 12 && !r.SystemSoundsToAids && r.PresetName == "Mon [son]", "options relues");
                // seconde écriture -> .bak présent ; fichier principal corrompu -> on relit la sauvegarde
                s.Params.VolumeDb = -3; s.Save(dir);
                File.WriteAllText(AppSettings.FileIn(dir), "\u0000\u0001 n'importe quoi");
                AppSettings b = AppSettings.Load(dir);
                Check(b.Params.VolumeDb == -7.5, "fichier corrompu : relu depuis la sauvegarde");
                File.WriteAllText(AppSettings.FileIn(dir) + ".bak", "abîmé");
                AppSettings z = AppSettings.Load(dir);
                Check(z.Params.VolumeDb == 0, "fichier et sauvegarde illisibles : valeurs par défaut, sans plantage");
                File.WriteAllText(AppSettings.FileIn(dir), AppSettings.Header + "\nvolume=999\negaliseur=a;b;50\nveille.delai=-4\n");
                AppSettings c = AppSettings.Load(dir);
                Check(c.Params.VolumeDb == Limits.VolMax && c.Params.Eq[2] == 15 && c.VeilleDelay == 1, "valeurs hors bornes ramenées dans les bornes");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        static void PresetTests()
        {
            string dir = TempDir();
            try
            {
                PresetStore ps = PresetStore.Load(dir);
                Check(ps.Find("Teams") != null && ps.Find("Teams").Params.CompOn && ps.Find("Teams").Params.MakeupDb == 6, "préréglage Teams fourni");
                Check(!ps.SaveUser("Plat", new ProcessingParams()), "un préréglage fourni n'est pas modifiable");
                ProcessingParams p = new ProcessingParams(); p.Eq[10] = 3;
                Check(ps.SaveUser("Bureau", p), "enregistrer");
                Check(ps.Rename("Bureau", "Bureau 2"), "renommer");
                Check(!ps.Rename("Bureau 2", "Teams"), "pas de renommage vers un nom fourni");
                ps.SaveUser("Soir", new ProcessingParams());
                ps.Save(dir);
                PresetStore r = PresetStore.Load(dir);
                Check(r.Find("Bureau 2") != null && r.Find("Bureau 2").Params.Eq[10] == 3 && r.Find("Soir") != null, "relecture des préréglages");
                Check(r.Delete("Soir") && r.Find("Soir") == null, "supprimer");
                Check(!r.Delete("Plat"), "un préréglage fourni n'est pas supprimable");
                ProcessingParams m = r.Find("Bureau 2").Params.Clone();
                Check(m.SameSoundAs(r.Find("Bureau 2").Params), "même son");
                m.VolumeDb = 5; Check(m.SameSoundAs(r.Find("Bureau 2").Params), "le volume ne rend pas un préréglage « modifié »");
                m.Eq[0] = 1; Check(!m.SameSoundAs(r.Find("Bureau 2").Params), "un curseur changé rend le préréglage « modifié »");
                File.WriteAllText(PresetStore.FileIn(dir), "illisible");
                File.Delete(PresetStore.FileIn(dir) + ".bak");
                Check(PresetStore.Load(dir).User.Count == 0, "fichier illisible : aucun préréglage personnel, sans plantage");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ---------- dérive ----------
        static void Drift()
        {
            foreach (double ppm in new double[] { 0, 150, -150, 800 })
            {
                double inRate = 48000, outRate = 48000 * (1 + ppm * 1e-6);
                ClockBridge br = new ClockBridge();
                br.Configure(48000, 48000, 25, 50);   // rapport nominal 1 : seule la dérive est inconnue
                float[] pkt = Sine(inRate, 440, 0.5, 480);
                float[] outBuf = new float[4096 * 2];
                double tIn = 0, tOut = 0, dt = 0.001;
                double outAcc = 0;
                int queued = 0; // tampon de sortie simulé
                int fills = 0;
                long jumpsAfterWarm = -1;
                double minQ = 1e9, maxQ = 0;
                // amorçage : la sortie démarre avec la cible en silence
                queued = br.TargetFrames;
                for (double t = 0; t < 120; t += dt)
                {
                    tIn += dt;
                    if (tIn >= 0.01) { tIn -= 0.01; br.Push(pkt, 480); }
                    outAcc += outRate * dt;
                    int consume = (int)outAcc; outAcc -= consume;
                    queued -= consume;
                    if (queued < 0) { fills++; queued = 0; }
                    tOut += dt;
                    if (tOut >= 0.01)
                    {
                        tOut -= 0.01;
                        int n = br.Pop(outBuf, 4096);
                        queued += n;
                        br.Observe(queued, 0.01);
                        if (t > 20) { double q = (queued + br.Count) * 1000.0 / outRate; minQ = Math.Min(minQ, q); maxQ = Math.Max(maxQ, q); }
                    }
                    if (t > 20 && jumpsAfterWarm < 0) jumpsAfterWarm = br.Jumps;
                }
                Check(br.Jumps == jumpsAfterWarm, ppm + " ppm : aucun saut après stabilisation (" + br.Jumps + ")");
                Check(fills == 0, ppm + " ppm : aucun silence comblé (" + fills + ")");
                Check(maxQ <= 50 && minQ > 5, ppm + " ppm : latence de file entre " + minQ.ToString("0") + " et " + maxQ.ToString("0") + " ms");
            }
            // saut au-delà du plafond
            ClockBridge b2 = new ClockBridge();
            b2.Configure(48000, 48000, 25, 50);
            float[] big = Sine(48000, 440, 0.5, 4800);
            b2.Push(big, 4800);
            b2.Observe(0, 0.01);
            Check(b2.Jumps == 1 && Math.Abs(b2.Count - b2.TargetFrames) < 4, "saut compté et file ramenée à la cible");
            // transparence : rapport 1 -> échantillons identiques
            ClockBridge b3 = new ClockBridge();
            b3.Configure(48000, 48000, 25, 50);
            float[] s = Noise(1000, 0.5, 9);
            b3.Push(s, 1000);
            float[] o = new float[2000];
            int got = b3.Pop(o, 1000);
            bool same = got > 900;
            for (int i = 0; i < got && same; i++) if (o[2 * i] != s[2 * (i + 1)]) same = false;
            Check(same, "rapport 1 : signal transmis sans altération");
        }

        // ---------- veille / pause / sons de Windows ----------
        static void VeilleAndPause()
        {
            StreamController c = new StreamController();
            c.Reset(0);
            double loud = 0.1, quiet = Db.ToLin(-70);
            c.Update(0.1, loud, false);
            Check(c.RenderWanted && c.Mode == AppState.Active, "actif quand le son passe");
            c.Update(2.0, quiet, false);
            Check(c.RenderWanted, "pas de veille avant 3 s");
            c.Update(3.2, quiet, false);
            Check(!c.RenderWanted && c.Mode == AppState.Veille, "veille après 3 s sous -60 dBFS");
            c.Update(3.3, Db.ToLin(-58), false);
            Check(c.RenderWanted && c.Mode == AppState.Active, "reprise dès que le son revient");
            c.Update(7, quiet, false);
            Check(c.Mode == AppState.Veille, "nouvelle veille");
            c.Update(7.1, loud, true);
            Check(c.Mode == AppState.Veille, "un son de Windows seul ne réveille pas (F28)");
            c.Update(7.2, loud, false);
            Check(c.Mode == AppState.Veille, "ni sa traîne de 0,15 s");
            c.Update(7.5, loud, false);
            Check(c.Mode == AppState.Active, "un vrai son réveille ensuite");
            c.ManualPause = true;
            c.Update(7.6, loud, false);
            Check(!c.RenderWanted && c.Mode == AppState.Pause, "la pause manuelle est prioritaire");
            c.ManualPause = false; c.Feedback = true;
            c.Update(7.7, loud, false);
            Check(!c.RenderWanted && c.Mode == AppState.Larsen, "larsen : envoi arrêté");
            c.Feedback = false;
            c.VeilleEnabled = false;
            c.Update(100, quiet, false);
            Check(c.RenderWanted, "veille désactivée : aucune coupure quand le son faiblit");
            c.SystemSoundsToAids = false;
            c.Update(100.1, loud, true);
            Check(c.GateTarget == 0 && Math.Abs(c.GateRampMs - 5) < 1e-9 && c.RenderWanted, "son de Windows : coupure en 5 ms, liaison gardée");
            c.Update(100.2, loud, false);
            Check(c.GateTarget == 0, "coupure maintenue 0,15 s après la fin");
            c.Update(100.3, loud, false);
            Check(c.GateTarget == 1 && c.GateRampMs >= 30, "réouverture en 30 ms");
            StreamController fresh = new StreamController();
            Check(!fresh.ManualPause, "pause non mémorisée : active à chaque lancement");
        }

        // ---------- mise à jour ----------
        sealed class FakeHost : IUpdateHost
        {
            public bool VerifyOk = true, QuitOk = true;
            public int LaunchFailures;
            public int QuitCalls, Launches;
            public string Fetch(string url) { return File.ReadAllText(new Uri(url).LocalPath); }
            public void Download(string url, string dest) { File.Copy(new Uri(url).LocalPath, dest, true); }
            public bool VerifyStaging(string dir, out string error) { error = VerifyOk ? null : "compilation impossible."; return VerifyOk; }
            public bool RequestAppQuit() { QuitCalls++; return QuitOk; }
            public bool LaunchApp(string appDir) { Launches++; if (LaunchFailures > 0) { LaunchFailures--; return false; } return true; }
            public void Report(string m) { }
        }

        static string MakeRelease(string root, string version, Dictionary<string, string> files, bool corruptHash)
        {
            string content = Path.Combine(root, "rel-" + version, "ClairSon");
            Directory.CreateDirectory(content);
            File.WriteAllText(Path.Combine(content, "VERSION"), version);
            foreach (KeyValuePair<string, string> f in files)
            {
                string p = Path.Combine(content, f.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllText(p, f.Value);
            }
            string zip = Path.Combine(root, "ClairSon-" + version + ".zip");
            if (File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(Path.GetDirectoryName(content), zip);
            string hash = corruptHash ? new string('0', 64) : Updater.Sha256Of(zip);
            string man = Path.Combine(root, "manifest.txt");
            File.WriteAllText(man, "version=" + version + "\nfichier=ClairSon-" + version + ".zip\nsha256=" + hash + "\n");
            return new Uri(man).AbsoluteUri;
        }

        static string MakeApp(string root, string manifestUrl)
        {
            string app = Path.Combine(root, "app");
            if (Directory.Exists(app)) Directory.Delete(app, true);
            Directory.CreateDirectory(Path.Combine(app, "src"));
            File.WriteAllText(Path.Combine(app, "VERSION"), "1.0.0");
            File.WriteAllText(Path.Combine(app, "ClairSon.ps1"), "ancien");
            File.WriteAllText(Path.Combine(app, "src", "A.cs"), "ancien A");
            File.WriteAllText(Path.Combine(app, "src", "Retire.cs"), "retiré");
            File.WriteAllText(Path.Combine(app, Updater.SourceFile), "# source\n" + manifestUrl + "\n");
            Directory.CreateDirectory(Path.Combine(app, "cache"));
            File.WriteAllText(Path.Combine(app, "cache", "x.dll"), "cache");
            return app;
        }

        static void UpdateTests()
        {
            string root = TempDir();
            string settingsDir = Path.Combine(root, "reglages");
            Directory.CreateDirectory(settingsDir);
            File.WriteAllText(Path.Combine(settingsDir, "reglages.txt"), "mes réglages");
            try
            {
                Dictionary<string, string> v2 = new Dictionary<string, string>();
                v2["ClairSon.ps1"] = "nouveau"; v2["src/A.cs"] = "nouveau A"; v2["src/B.cs"] = "nouveau B";

                // succès
                string man = MakeRelease(root, "1.1.0", v2, false);
                string app = MakeApp(root, man);
                FakeHost h = new FakeHost();
                Updater u = new Updater(h);
                UpdateResult res = u.Run(app);
                Check(res == UpdateResult.Updated, "succès : " + u.Message);
                Check(File.ReadAllText(Path.Combine(app, "VERSION")) == "1.1.0" && File.ReadAllText(Path.Combine(app, "src", "A.cs")) == "nouveau A" && File.Exists(Path.Combine(app, "src", "B.cs")), "fichiers remplacés");
                Check(!File.Exists(Path.Combine(app, "src", "Retire.cs")), "fichier retiré sorti de l'application");
                bool kept = false;
                foreach (string d in Directory.GetDirectories(Path.Combine(app, "sauvegardes"), "retires-*"))
                    if (File.Exists(Path.Combine(d, "src", "Retire.cs"))) kept = true;
                Check(kept, "fichier retiré conservé en sauvegarde");
                Check(File.Exists(Path.Combine(app, Updater.SourceFile)) && File.Exists(Path.Combine(app, "cache", "x.dll")), "source et cache non touchés");
                Check(h.QuitCalls == 1 && h.Launches == 1, "fermeture puis relance");

                // déjà à jour : rien n'est fermé
                FakeHost h2 = new FakeHost();
                Check(new Updater(h2).Run(app) == UpdateResult.UpToDate && h2.QuitCalls == 0, "déjà à jour, sans rien fermer");

                // empreinte fausse : rien n'est fermé ni modifié
                man = MakeRelease(root, "1.2.0", v2, true);
                app = MakeApp(root, man);
                FakeHost h3 = new FakeHost();
                Updater u3 = new Updater(h3);
                Check(u3.Run(app) == UpdateResult.Failed && h3.QuitCalls == 0 && File.ReadAllText(Path.Combine(app, "VERSION")) == "1.0.0", "téléchargement abîmé refusé avant fermeture");

                // vérification de la nouvelle version en échec : rien n'est fermé
                man = MakeRelease(root, "1.2.0", v2, false);
                app = MakeApp(root, man);
                FakeHost h4 = new FakeHost(); h4.VerifyOk = false;
                Check(new Updater(h4).Run(app) == UpdateResult.Failed && h4.QuitCalls == 0, "version qui ne compile pas : refusée avant fermeture");

                // la nouvelle version ne démarre pas : retour arrière
                app = MakeApp(root, man);
                FakeHost h5 = new FakeHost(); h5.LaunchFailures = 1;
                Updater u5 = new Updater(h5);
                Check(u5.Run(app) == UpdateResult.RolledBack, "retour arrière : " + u5.Message);
                Check(File.ReadAllText(Path.Combine(app, "VERSION")) == "1.0.0" && File.ReadAllText(Path.Combine(app, "src", "A.cs")) == "ancien A"
                      && File.Exists(Path.Combine(app, "src", "Retire.cs")) && !File.Exists(Path.Combine(app, "src", "B.cs")), "ancienne version restaurée à l'identique");
                Check(h5.Launches == 2, "ancienne version relancée");

                // l'application refuse de se fermer
                app = MakeApp(root, man);
                FakeHost h6 = new FakeHost(); h6.QuitOk = false;
                Check(new Updater(h6).Run(app) == UpdateResult.Failed && File.ReadAllText(Path.Combine(app, "VERSION")) == "1.0.0", "application non fermée : rien de modifié");

                Check(File.ReadAllText(Path.Combine(settingsDir, "reglages.txt")) == "mes réglages", "réglages intacts");
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }
}
