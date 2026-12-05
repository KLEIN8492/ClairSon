// ClairSon — câble audio virtuel VB-CABLE (VB-Audio, pilote signé Microsoft, gratuit) : détection et installation.
// Le pilote est téléchargé depuis le site officiel de VB-Audio, sa signature est vérifiée, puis son installateur
// est lancé : Windows demande alors l'autorisation administrateur (c'est l'utilisateur qui l'accorde).
// Montage obtenu : application ou Windows → « CABLE Input » → ClairSon (source « CABLE Output ») → prothèses.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using ClairSon.Interop;

namespace ClairSon
{
    public static class VirtualCable
    {
        public const string Page = "https://vb-audio.com/Cable/";
        const string Fallback = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";

        static bool IsCable(string name) { return (name ?? "").IndexOf("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase) >= 0 || (name ?? "").StartsWith("CABLE ", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Entrée « CABLE Output » (ce que ClairSon lit), ou null si le câble n'est pas installé.</summary>
        public static DeviceInfo FindOutputSide(List<DeviceInfo> inputs)
        {
            foreach (DeviceInfo d in inputs) if (IsCable(d.Name) && d.Name.IndexOf("Output", StringComparison.OrdinalIgnoreCase) >= 0) return d;
            foreach (DeviceInfo d in inputs) if (IsCable(d.Name)) return d;
            return null;
        }

        /// <summary>Sortie « CABLE Input » (ce que Teams ou Windows utilisent), ou null.</summary>
        public static DeviceInfo FindInputSide(List<DeviceInfo> outputs)
        {
            foreach (DeviceInfo d in outputs) if (IsCable(d.Name)) return d;
            return null;
        }

        /// <summary>Télécharge, vérifie et lance l'installateur officiel. Renvoie un message pour l'utilisateur.</summary>
        public static bool Install(string workDir, Action<string> report, out string message)
        {
            message = "";
            string dir = Path.Combine(workDir, "vbcable");
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                WindowsUpdateHost host = new WindowsUpdateHost();

                report("Recherche de la dernière version de VB-CABLE sur vb-audio.com…");
                string url = Fallback;
                try
                {
                    Match m = Regex.Match(host.Fetch(Page), "https://download\\.vb-audio\\.com/Download_CABLE/VBCABLE_Driver_Pack\\d+\\.zip", RegexOptions.IgnoreCase);
                    if (m.Success) url = m.Value;
                }
                catch { }

                report("Téléchargement du pilote officiel…");
                string zip = Path.Combine(dir, "vbcable.zip");
                host.Download(url, zip);
                string ex = Path.Combine(dir, "pack");
                ZipFile.ExtractToDirectory(zip, ex);
                string setup = Path.Combine(ex, Environment.Is64BitOperatingSystem ? "VBCABLE_Setup_x64.exe" : "VBCABLE_Setup.exe");
                if (!File.Exists(setup)) { message = "Le paquet téléchargé ne contient pas l'installateur attendu. Rien n'a été installé."; return false; }

                report("Vérification de la signature de VB-Audio…");
                string who;
                if (!SignedByVbAudio(setup, out who)) { message = "La signature de l'installateur n'est pas celle de VB-Audio (" + who + "). Par sécurité, rien n'a été installé."; return false; }

                report("Autorisez l'installation dans la fenêtre de Windows, puis cliquez « Install Driver ».");
                ProcessStartInfo si = new ProcessStartInfo(setup);
                si.UseShellExecute = true; si.Verb = "runas"; si.WorkingDirectory = ex;
                Process p;
                try { p = Process.Start(si); }
                catch (System.ComponentModel.Win32Exception w)
                {
                    message = w.NativeErrorCode == 1223 ? "Installation annulée : l'autorisation administrateur a été refusée." : "L'installateur n'a pas pu démarrer : " + w.Message;
                    return false;
                }
                if (p != null) { p.WaitForExit(); p.Dispose(); }
                message = "Installation terminée. Si « CABLE Input » n'apparaît pas encore, redémarrez le PC (VB-Audio le recommande).";
                return true;
            }
            catch (Exception e)
            {
                message = "Installation impossible : " + e.Message;
                return false;
            }
        }

        static bool SignedByVbAudio(string file, out string who)
        {
            who = "aucune signature";
            try
            {
                X509Certificate2 c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
                who = c.GetNameInfo(X509NameType.SimpleName, false);
                string subj = c.Subject ?? "";
                bool vendor = subj.IndexOf("VB-Audio", StringComparison.OrdinalIgnoreCase) >= 0 || subj.IndexOf("Burel", StringComparison.OrdinalIgnoreCase) >= 0;
                using (X509Chain chain = new X509Chain())
                {
                    chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;   // le proxy peut bloquer les listes de révocation
                    chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid;   // signature horodatée : certificat expiré accepté
                    return vendor && chain.Build(c);
                }
            }
            catch { return false; }
        }
    }
}
