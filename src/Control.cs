// ClairSon — états, pause, veille, sons de Windows (F22–F29). Portable, C# 5.
using System;
using System.IO;
using System.Text;

namespace ClairSon
{
    public enum AppState { Stopped, Active, Veille, Pause, Waiting, Larsen, Error }

    public static class AppStateText
    {
        public static string Label(AppState s)
        {
            switch (s)
            {
                case AppState.Active: return "Actif";
                case AppState.Veille: return "En veille";
                case AppState.Pause: return "En pause";
                case AppState.Waiting: return "En attente des prothèses";
                case AppState.Larsen: return "Larsen évité";
                case AppState.Error: return "Erreur";
                default: return "Arrêté";
            }
        }

        public static string Meaning(AppState s)
        {
            switch (s)
            {
                case AppState.Active: return "Le son passe vers les prothèses.";
                case AppState.Veille: return "Pas de son à envoyer : l'envoi est arrêté, les prothèses sont revenues en mode normal.";
                case AppState.Pause: return "Pause demandée : rien n'est envoyé aux prothèses.";
                case AppState.Waiting: return "Prothèses absentes ou format refusé : nouvelle tentative toutes les 2 secondes.";
                case AppState.Larsen: return "Les prothèses sont devenues la sortie par défaut de Windows : envoi arrêté pour éviter le larsen.";
                case AppState.Error: return "Une erreur empêche le fonctionnement.";
                default: return "Le moteur audio est arrêté.";
            }
        }

        /// <summary>Couleur d'état (ARGB) : vert, bleu, gris, orange, rouge.</summary>
        public static int Argb(AppState s)
        {
            switch (s)
            {
                case AppState.Active: return unchecked((int)0xFF2EB85C);
                case AppState.Veille: return unchecked((int)0xFF3D8BFD);
                case AppState.Waiting:
                case AppState.Larsen: return unchecked((int)0xFFF08C00);
                case AppState.Error: return unchecked((int)0xFFE03131);
                default: return unchecked((int)0xFF8A8F98);
            }
        }
    }

    /// <summary>
    /// Décide si l'envoi doit tourner et quel gain d'ouverture appliquer.
    /// Toutes les entrées sont fournies explicitement : testable sans matériel.
    /// </summary>
    public sealed class StreamController
    {
        public const double SilenceDb = -60.0;
        public static readonly double SilenceLin = Db.ToLin(SilenceDb);
        public const double SystemSoundTail = 0.15;

        public bool ManualPause;              // F22 : jamais mémorisée
        public bool VeilleEnabled = true;     // F23
        public double VeilleDelay = 3.0;
        public bool SystemSoundsToAids = true;// F26
        public bool Feedback;                 // S4 / F8

        double lastSignal;
        double sysEnd = double.MinValue;
        bool sysActive;
        bool started;

        public bool RenderWanted { get; private set; }
        public double GateTarget { get; private set; }
        public double GateRampMs { get; private set; }
        public AppState Mode { get; private set; }
        public bool SystemSoundGateClosed { get; private set; }

        public StreamController() { GateTarget = 1; GateRampMs = Limits.RampMs; }

        public void Reset(double now) { lastSignal = now; started = true; }

        /// <param name="now">secondes</param>
        /// <param name="inputPeak">crête du dernier bloc, AVANT traitement</param>
        /// <param name="systemSoundActive">la session « Sons système » joue</param>
        public void Update(double now, double inputPeak, bool systemSoundActive)
        {
            if (!started) Reset(now);
            if (systemSoundActive) sysEnd = now;
            if (systemSoundActive != sysActive) sysActive = systemSoundActive;
            bool sysRecent = systemSoundActive || now - sysEnd < SystemSoundTail;

            bool asleep = VeilleEnabled && now - lastSignal >= VeilleDelay;
            // F28 : un son de Windows seul ne réveille pas une veille
            if (inputPeak > SilenceLin && !(asleep && sysRecent)) lastSignal = now;
            asleep = VeilleEnabled && now - lastSignal >= VeilleDelay;

            if (Feedback) { Mode = AppState.Larsen; RenderWanted = false; }
            else if (ManualPause) { Mode = AppState.Pause; RenderWanted = false; }
            else if (asleep) { Mode = AppState.Veille; RenderWanted = false; }
            else { Mode = AppState.Active; RenderWanted = true; }

            SystemSoundGateClosed = !SystemSoundsToAids && sysRecent;
            if (SystemSoundGateClosed) { GateTarget = 0; GateRampMs = Limits.FastMuteMs; }
            else { GateTarget = 1; GateRampMs = Limits.RampMs; }
        }

        public double SecondsSinceSignal(double now) { return now - lastSignal; }
    }

    /// <summary>Journal horodaté des coupures, avec leur cause (§7).</summary>
    public sealed class CutLog
    {
        readonly string path;
        readonly object gate = new object();
        public CutLog(string dir)
        {
            path = Path.Combine(dir, "coupures.log");
        }
        public string FilePath { get { return path; } }

        public void Write(string cause, string detail)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    FileInfo fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 1024 * 1024)
                    {
                        string old = path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "\t" + cause + "\t" + (detail ?? "") + Environment.NewLine;
                    File.AppendAllText(path, line, Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}
