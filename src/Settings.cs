// ClairSon — réglages et préréglages en fichiers texte lisibles (F18–F21). Portable, C# 5.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ClairSon
{
    /// <summary>Écriture sans risque de corruption : fichier temporaire, vidage disque, remplacement atomique.</summary>
    public static class SafeFile
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static void WriteAllText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            byte[] data = Utf8.GetBytes(text);
            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            if (File.Exists(path))
            {
                string bak = path + ".bak";
                File.Replace(tmp, path, bak, true);
            }
            else File.Move(tmp, path);
        }

        /// <summary>Lit le fichier ; s'il est absent ou rejeté par validate, essaie la copie .bak.</summary>
        public static string ReadValid(string path, Func<string, bool> validate)
        {
            string[] candidates = { path, path + ".bak" };
            foreach (string p in candidates)
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    string s = File.ReadAllText(p, Encoding.UTF8);
                    if (validate(s)) return s;
                }
                catch { }
            }
            return null;
        }
    }

    /// <summary>Lecteur/écrivain clé=valeur avec sections [Nom].</summary>
    public sealed class KvDoc
    {
        public readonly List<KeyValuePair<string, Dictionary<string, string>>> Sections = new List<KeyValuePair<string, Dictionary<string, string>>>();
        public readonly Dictionary<string, string> Root = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static KvDoc Parse(string text)
        {
            KvDoc d = new KvDoc();
            Dictionary<string, string> cur = d.Root;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    d.Sections.Add(new KeyValuePair<string, Dictionary<string, string>>(Unescape(line.Substring(1, line.Length - 2)), cur));
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) throw new FormatException("ligne illisible : " + line);
                cur[line.Substring(0, eq).Trim()] = Unescape(line.Substring(eq + 1).Trim());
            }
            return d;
        }

        public static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "").Replace("]", "\\]");
        }

        static string Unescape(string s)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    sb.Append(c == 'n' ? '\n' : c);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static string Num(double v) { return v.ToString("0.###", Inv); }

        public static double GetNum(Dictionary<string, string> d, string key, double def)
        {
            string s; double v;
            if (d.TryGetValue(key, out s) && double.TryParse(s, NumberStyles.Float, Inv, out v) && !double.IsNaN(v) && !double.IsInfinity(v)) return v;
            return def;
        }

        public static bool GetBool(Dictionary<string, string> d, string key, bool def)
        {
            string s;
            if (!d.TryGetValue(key, out s)) return def;
            s = s.ToLowerInvariant();
            if (s == "oui" || s == "1" || s == "true") return true;
            if (s == "non" || s == "0" || s == "false") return false;
            return def;
        }

        public static string GetStr(Dictionary<string, string> d, string key, string def)
        {
            string s;
            return d.TryGetValue(key, out s) ? s : def;
        }

        public static string Bool(bool b) { return b ? "oui" : "non"; }

        public static string Bands(double[] eq)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < eq.Length; i++) { if (i > 0) sb.Append(';'); sb.Append(Num(eq[i])); }
            return sb.ToString();
        }

        public static double[] ParseBands(string s)
        {
            double[] eq = new double[ProcessingParams.BandCount];
            if (string.IsNullOrEmpty(s)) return eq;
            string[] parts = s.Split(';');
            for (int i = 0; i < eq.Length && i < parts.Length; i++)
            {
                double v;
                if (double.TryParse(parts[i], NumberStyles.Float, Inv, out v)) eq[i] = v;
            }
            return eq;
        }
    }

    public static class ParamsText
    {
        public static void Write(StringBuilder sb, ProcessingParams p, bool withVolume)
        {
            sb.Append("pregain=").Append(KvDoc.Num(p.PreGainDb)).Append('\n');
            if (withVolume) sb.Append("volume=").Append(KvDoc.Num(p.VolumeDb)).Append('\n');
            sb.Append("egaliseur=").Append(KvDoc.Bands(p.Eq)).Append('\n');
            sb.Append("compresseur=").Append(KvDoc.Bool(p.CompOn)).Append('\n');
            sb.Append("seuil=").Append(KvDoc.Num(p.Threshold)).Append('\n');
            sb.Append("taux=").Append(KvDoc.Num(p.Ratio)).Append('\n');
            sb.Append("attaque=").Append(KvDoc.Num(p.AttackMs)).Append('\n');
            sb.Append("relachement=").Append(KvDoc.Num(p.ReleaseMs)).Append('\n');
            sb.Append("genou=").Append(KvDoc.Num(p.KneeDb)).Append('\n');
            sb.Append("compensation=").Append(KvDoc.Num(p.MakeupDb)).Append('\n');
        }

        public static ProcessingParams Read(Dictionary<string, string> d, ProcessingParams basis)
        {
            ProcessingParams p = basis.Clone();
            p.PreGainDb = KvDoc.GetNum(d, "pregain", p.PreGainDb);
            p.VolumeDb = KvDoc.GetNum(d, "volume", p.VolumeDb);
            string eq;
            if (d.TryGetValue("egaliseur", out eq)) p.Eq = KvDoc.ParseBands(eq);
            p.CompOn = KvDoc.GetBool(d, "compresseur", p.CompOn);
            p.Threshold = KvDoc.GetNum(d, "seuil", p.Threshold);
            p.Ratio = KvDoc.GetNum(d, "taux", p.Ratio);
            p.AttackMs = KvDoc.GetNum(d, "attaque", p.AttackMs);
            p.ReleaseMs = KvDoc.GetNum(d, "relachement", p.ReleaseMs);
            p.KneeDb = KvDoc.GetNum(d, "genou", p.KneeDb);
            p.MakeupDb = KvDoc.GetNum(d, "compensation", p.MakeupDb);
            p.ClampAll();
            return p;
        }
    }

    public sealed class AppSettings
    {
        public const string Header = "format=ClairSon-reglages-1";
        public string OutputId = "", OutputName = "";
        /// <summary>Source du son : "pc" (tout le PC), "app" (une application), "entree" (câble virtuel, entrée audio).</summary>
        public string SourceKind = "pc", SourceApp = "", SourceAppName = "", SourceDeviceId = "", SourceDeviceName = "";
        public string PresetName = "Plat";
        public ProcessingParams Params = new ProcessingParams();
        public bool View10;
        public int WinX = int.MinValue, WinY = int.MinValue, WinW = 1100, WinH = 760;
        public bool WinMax;
        public bool AutoRestoreSpeakers = true;
        public bool VeilleEnabled = true;
        public double VeilleDelay = 3;
        public bool SystemSoundsToAids = true;
        public string SpeakersId = "";       // dernière sortie par défaut qui n'était pas les prothèses
        public bool FirstRunDone;

        public static string FileIn(string dir) { return Path.Combine(dir, "reglages.txt"); }

        public static AppSettings Load(string dir)
        {
            string text = SafeFile.ReadValid(FileIn(dir), IsValid);
            if (text == null) return new AppSettings();
            try { return FromText(text); }
            catch { return new AppSettings(); }
        }

        static bool IsValid(string text)
        {
            try { FromText(text); return true; } catch { return false; }
        }

        public static AppSettings FromText(string text)
        {
            if (!text.Contains(Header)) throw new FormatException("en-tête absent");
            KvDoc doc = KvDoc.Parse(text);
            Dictionary<string, string> d = doc.Root;
            AppSettings s = new AppSettings();
            s.OutputId = KvDoc.GetStr(d, "sortie.id", "");
            s.OutputName = KvDoc.GetStr(d, "sortie.nom", "");
            s.SourceKind = KvDoc.GetStr(d, "source", "pc");
            if (s.SourceKind != "app" && s.SourceKind != "entree") s.SourceKind = "pc";
            s.SourceApp = KvDoc.GetStr(d, "source.app", "");
            s.SourceAppName = KvDoc.GetStr(d, "source.app.nom", "");
            s.SourceDeviceId = KvDoc.GetStr(d, "source.entree.id", "");
            s.SourceDeviceName = KvDoc.GetStr(d, "source.entree.nom", "");
            s.PresetName = KvDoc.GetStr(d, "prereglage", "Plat");
            s.Params = ParamsText.Read(d, new ProcessingParams());
            s.View10 = KvDoc.GetStr(d, "vue", "31") == "10";
            s.WinX = (int)KvDoc.GetNum(d, "fenetre.x", int.MinValue);
            s.WinY = (int)KvDoc.GetNum(d, "fenetre.y", int.MinValue);
            s.WinW = (int)KvDoc.GetNum(d, "fenetre.largeur", 1100);
            s.WinH = (int)KvDoc.GetNum(d, "fenetre.hauteur", 760);
            s.WinMax = KvDoc.GetBool(d, "fenetre.agrandie", false);
            s.AutoRestoreSpeakers = KvDoc.GetBool(d, "remise.hautparleurs", true);
            s.VeilleEnabled = KvDoc.GetBool(d, "veille", true);
            s.VeilleDelay = Db.Clamp(KvDoc.GetNum(d, "veille.delai", 3), 1, 60);
            s.SystemSoundsToAids = KvDoc.GetBool(d, "sons.windows", true);
            s.SpeakersId = KvDoc.GetStr(d, "hautparleurs.id", "");
            s.FirstRunDone = KvDoc.GetBool(d, "premier.lancement.fait", false);
            return s;
        }

        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("# ClairSon — réglages. Fichier texte : modifiable, mais l'application le réécrit.\n");
            sb.Append(Header).Append('\n');
            sb.Append("sortie.id=").Append(KvDoc.Escape(OutputId)).Append('\n');
            sb.Append("sortie.nom=").Append(KvDoc.Escape(OutputName)).Append('\n');
            sb.Append("source=").Append(SourceKind).Append('\n');
            sb.Append("source.app=").Append(KvDoc.Escape(SourceApp)).Append('\n');
            sb.Append("source.app.nom=").Append(KvDoc.Escape(SourceAppName)).Append('\n');
            sb.Append("source.entree.id=").Append(KvDoc.Escape(SourceDeviceId)).Append('\n');
            sb.Append("source.entree.nom=").Append(KvDoc.Escape(SourceDeviceName)).Append('\n');
            sb.Append("prereglage=").Append(KvDoc.Escape(PresetName)).Append('\n');
            ParamsText.Write(sb, Params, true);
            sb.Append("vue=").Append(View10 ? "10" : "31").Append('\n');
            if (WinX != int.MinValue) sb.Append("fenetre.x=").Append(WinX).Append('\n');
            if (WinY != int.MinValue) sb.Append("fenetre.y=").Append(WinY).Append('\n');
            sb.Append("fenetre.largeur=").Append(WinW).Append('\n');
            sb.Append("fenetre.hauteur=").Append(WinH).Append('\n');
            sb.Append("fenetre.agrandie=").Append(KvDoc.Bool(WinMax)).Append('\n');
            sb.Append("remise.hautparleurs=").Append(KvDoc.Bool(AutoRestoreSpeakers)).Append('\n');
            sb.Append("veille=").Append(KvDoc.Bool(VeilleEnabled)).Append('\n');
            sb.Append("veille.delai=").Append(KvDoc.Num(VeilleDelay)).Append('\n');
            sb.Append("sons.windows=").Append(KvDoc.Bool(SystemSoundsToAids)).Append('\n');
            sb.Append("hautparleurs.id=").Append(KvDoc.Escape(SpeakersId)).Append('\n');
            sb.Append("premier.lancement.fait=").Append(KvDoc.Bool(FirstRunDone)).Append('\n');
            return sb.ToString();
        }

        public void Save(string dir) { SafeFile.WriteAllText(FileIn(dir), ToText()); }
    }

    public sealed class Preset
    {
        public string Name;
        public bool BuiltIn;
        public ProcessingParams Params;
    }

    public sealed class PresetStore
    {
        public const string Header = "format=ClairSon-prereglages-1";
        public readonly List<Preset> Builtins = MakeBuiltins();
        public readonly List<Preset> User = new List<Preset>();

        public static string FileIn(string dir) { return Path.Combine(dir, "prereglages.txt"); }

        static ProcessingParams P() { return new ProcessingParams(); }

        static void SetBands(ProcessingParams p, double from, double to, double db)
        {
            for (int i = 0; i < GraphicEqDesign.N; i++)
                if (GraphicEqDesign.Nominal[i] >= from - 0.01 && GraphicEqDesign.Nominal[i] <= to + 0.01) p.Eq[i] = db;
        }

        public static List<Preset> MakeBuiltins()
        {
            List<Preset> l = new List<Preset>();
            ProcessingParams flat = P();
            l.Add(new Preset { Name = "Plat", BuiltIn = true, Params = flat });

            ProcessingParams bass = P();
            SetBands(bass, 20, 80, 6); SetBands(bass, 100, 125, 8); SetBands(bass, 160, 160, 6);
            SetBands(bass, 200, 200, 4); SetBands(bass, 250, 250, 2);
            l.Add(new Preset { Name = "Graves +", BuiltIn = true, Params = bass });

            ProcessingParams voice = P();
            SetBands(voice, 125, 200, 2); SetBands(voice, 1000, 1600, 3); SetBands(voice, 2000, 4000, 5); SetBands(voice, 5000, 5000, 3);
            l.Add(new Preset { Name = "Voix claire", BuiltIn = true, Params = voice });

            ProcessingParams teams = P();
            SetBands(teams, 20, 63, -15); SetBands(teams, 80, 80, -8); SetBands(teams, 100, 100, -3); SetBands(teams, 1000, 4000, 3);
            teams.CompOn = true; teams.Threshold = -30; teams.Ratio = 3; teams.AttackMs = 5; teams.ReleaseMs = 200; teams.KneeDb = 6; teams.MakeupDb = 6;
            l.Add(new Preset { Name = "Teams", BuiltIn = true, Params = teams });
            return l;
        }

        public IEnumerable<Preset> All()
        {
            foreach (Preset p in Builtins) yield return p;
            foreach (Preset p in User) yield return p;
        }

        public Preset Find(string name)
        {
            foreach (Preset p in All()) if (string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)) return p;
            return null;
        }

        public bool IsBuiltinName(string name)
        {
            foreach (Preset p in Builtins) if (string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)) return true;
            return false;
        }

        /// <summary>Enregistrer / enregistrer sous. Refuse d'écraser un préréglage fourni.</summary>
        public bool SaveUser(string name, ProcessingParams p)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || IsBuiltinName(name)) return false;
            ProcessingParams copy = p.Clone();
            Preset ex = Find(name);
            if (ex != null) ex.Params = copy;
            else User.Add(new Preset { Name = name, Params = copy });
            return true;
        }

        public bool Rename(string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            Preset ex = Find(oldName);
            if (ex == null || ex.BuiltIn || newName.Length == 0 || IsBuiltinName(newName)) return false;
            Preset other = Find(newName);
            if (other != null && other != ex) return false;
            ex.Name = newName;
            return true;
        }

        public bool Delete(string name)
        {
            Preset ex = Find(name);
            if (ex == null || ex.BuiltIn) return false;
            User.Remove(ex);
            return true;
        }

        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("# ClairSon — préréglages personnels.\n");
            sb.Append(Header).Append('\n');
            foreach (Preset p in User)
            {
                sb.Append('\n').Append('[').Append(KvDoc.Escape(p.Name)).Append("]\n");
                ParamsText.Write(sb, p.Params, false);
            }
            return sb.ToString();
        }

        public static PresetStore FromText(string text)
        {
            if (!text.Contains(Header)) throw new FormatException("en-tête absent");
            PresetStore s = new PresetStore();
            KvDoc d = KvDoc.Parse(text);
            foreach (KeyValuePair<string, Dictionary<string, string>> sec in d.Sections)
            {
                string name = sec.Key.Trim();
                if (name.Length == 0 || s.IsBuiltinName(name) || s.Find(name) != null) continue;
                ProcessingParams p = ParamsText.Read(sec.Value, new ProcessingParams());
                s.User.Add(new Preset { Name = name, Params = p });
            }
            return s;
        }

        public static PresetStore Load(string dir)
        {
            string text = SafeFile.ReadValid(FileIn(dir), delegate(string t) { try { FromText(t); return true; } catch { return false; } });
            if (text == null) return new PresetStore();
            try { return FromText(text); } catch { return new PresetStore(); }
        }

        public void Save(string dir) { SafeFile.WriteAllText(FileIn(dir), ToText()); }
    }
}
