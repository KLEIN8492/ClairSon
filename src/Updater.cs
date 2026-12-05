// ClairSon — mise à jour en un double-clic (F50, F51). Logique portable ; l'hôte Windows est dans WinUpdate.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ClairSon
{
    public interface IUpdateHost
    {
        string Fetch(string url);
        void Download(string url, string destFile);
        bool VerifyStaging(string stagingDir, out string error);
        /// <summary>Demande à l'application de se fermer proprement ; true si elle est fermée (ou ne tournait pas).</summary>
        bool RequestAppQuit();
        /// <summary>Relance l'application ; true si elle a bien démarré.</summary>
        bool LaunchApp(string appDir);
        void Report(string message);
    }

    public enum UpdateResult { UpToDate, Updated, Failed, RolledBack }

    public sealed class UpdateManifest
    {
        public Version Version;
        public string File;
        public string Sha256;

        public static UpdateManifest Parse(string text)
        {
            UpdateManifest m = new UpdateManifest();
            KvDoc d = KvDoc.Parse(text);
            m.Version = new Version(KvDoc.GetStr(d.Root, "version", ""));
            m.File = KvDoc.GetStr(d.Root, "fichier", "");
            m.Sha256 = KvDoc.GetStr(d.Root, "sha256", "").Trim().ToLowerInvariant();
            if (m.File.Length == 0 || m.Sha256.Length != 64) throw new FormatException("manifeste incomplet");
            return m;
        }
    }

    public sealed class Updater
    {
        /// <summary>Éléments du dossier de l'application qu'une mise à jour ne touche jamais.</summary>
        public static readonly string[] Untouched = { "sauvegardes", "cache", "_maj", "source-mise-a-jour.txt", "journaux" };
        public const string SourceFile = "source-mise-a-jour.txt";

        readonly IUpdateHost host;
        public string Message { get; private set; }
        public Version RemoteVersion { get; private set; }

        public Updater(IUpdateHost host) { this.host = host; }

        public static Version LocalVersion(string appDir)
        {
            try { return new Version(File.ReadAllText(Path.Combine(appDir, "VERSION")).Trim()); }
            catch { return new Version(0, 0, 0); }
        }

        public static string ReadSource(string appDir)
        {
            string p = Path.Combine(appDir, SourceFile);
            if (!File.Exists(p)) return null;
            foreach (string raw in File.ReadAllLines(p))
            {
                string l = raw.Trim();
                if (l.Length > 0 && l[0] != '#') return l;
            }
            return null;
        }

        public static string Sha256Of(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(file))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        static bool IsUntouched(string rel)
        {
            string top = rel.Split(new char[] { '/', '\\' }, 2)[0];
            foreach (string u in Untouched) if (string.Equals(top, u, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static List<string> ManagedFiles(string root)
        {
            List<string> l = new List<string>();
            if (!Directory.Exists(root)) return l;
            foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(root.Length).TrimStart('/', '\\');
                if (!IsUntouched(rel)) l.Add(rel);
            }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }

        static void CopyFile(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true);
        }

        static void MoveFile(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(src, dst);
        }

        static void SafeExtract(string zip, string dest)
        {
            string full = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
            using (ZipArchive za = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) continue;
                    string target = Path.GetFullPath(Path.Combine(dest, e.FullName.Replace('\\', '/')));
                    if (!target.StartsWith(full, StringComparison.OrdinalIgnoreCase)) throw new IOException("chemin interdit dans l'archive : " + e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                }
            }
        }

        public UpdateResult Run(string appDir)
        {
            appDir = Path.GetFullPath(appDir).TrimEnd('/', '\\');
            string work = Path.Combine(appDir, "_maj");
            try
            {
                string source = ReadSource(appDir);
                if (string.IsNullOrEmpty(source)) return Fail("Aucune source de mise à jour n'est configurée (fichier " + SourceFile + ").");
                Version local = LocalVersion(appDir);
                host.Report("Recherche d'une nouvelle version…");
                UpdateManifest man;
                try { man = UpdateManifest.Parse(host.Fetch(source)); }
                catch (Exception ex) { return Fail("Impossible de lire la source de mise à jour : " + ex.Message); }
                RemoteVersion = man.Version;
                if (man.Version <= local)
                {
                    Message = "ClairSon est déjà à jour (version " + local + ").";
                    return UpdateResult.UpToDate;
                }

                // 1. Télécharger et vérifier AVANT de fermer quoi que ce soit.
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                string zipUrl = new Uri(new Uri(source), man.File).ToString();
                string zip = Path.Combine(work, "paquet.zip");
                host.Report("Téléchargement de la version " + man.Version + "…");
                try { host.Download(zipUrl, zip); }
                catch (Exception ex) { return Fail("Téléchargement impossible : " + ex.Message); }
                if (Sha256Of(zip) != man.Sha256) return Fail("Le fichier téléchargé est abîmé (empreinte SHA-256 différente). Rien n'a été modifié.");
                string staging = Path.Combine(work, "contenu");
                SafeExtract(zip, staging);
                string[] dirs = Directory.GetDirectories(staging);
                if (Directory.GetFiles(staging).Length == 0 && dirs.Length == 1) staging = dirs[0];
                if (LocalVersion(staging) != man.Version) return Fail("Le paquet ne contient pas la version annoncée. Rien n'a été modifié.");
                host.Report("Vérification de la nouvelle version…");
                string err;
                if (!host.VerifyStaging(staging, out err)) return Fail("La nouvelle version ne passe pas la vérification : " + err + " Rien n'a été modifié.");

                // 2. Fermer proprement.
                host.Report("Fermeture de ClairSon…");
                if (!host.RequestAppQuit()) return Fail("ClairSon ne s'est pas fermé. Rien n'a été modifié.");

                // 3. Sauvegarder puis remplacer.
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string backup = Path.Combine(appDir, "sauvegardes", local + "-" + stamp);
                List<string> oldFiles = ManagedFiles(appDir);
                List<string> newFiles = ManagedFiles(staging);
                foreach (string rel in oldFiles) CopyFile(Path.Combine(appDir, rel), Path.Combine(backup, rel));
                try
                {
                    host.Report("Installation de la version " + man.Version + "…");
                    HashSet<string> newSet = new HashSet<string>(newFiles, StringComparer.OrdinalIgnoreCase);
                    foreach (string rel in oldFiles)
                        if (!newSet.Contains(rel))
                            MoveFile(Path.Combine(appDir, rel), Path.Combine(appDir, "sauvegardes", "retires-" + stamp, rel));
                    foreach (string rel in newFiles) CopyFile(Path.Combine(staging, rel), Path.Combine(appDir, rel));
                    // la version vérifiée a déjà été compilée : on reprend ce cache pour un redémarrage rapide
                    try
                    {
                        string sc = Path.Combine(staging, "cache");
                        if (Directory.Exists(sc))
                            foreach (string f in Directory.GetFiles(sc, "*.dll"))
                            {
                                string dst = Path.Combine(appDir, "cache", Path.GetFileName(f));
                                if (!File.Exists(dst)) CopyFile(f, dst);
                            }
                    }
                    catch { }
                    host.Report("Redémarrage de ClairSon…");
                    if (!host.LaunchApp(appDir)) throw new Exception("la nouvelle version n'a pas démarré");
                }
                catch (Exception ex)
                {
                    Rollback(appDir, backup, oldFiles, stamp);
                    host.LaunchApp(appDir);
                    Message = "La mise à jour a échoué (" + ex.Message + "). L'ancienne version " + local + " a été remise en place. Vos réglages sont intacts.";
                    return UpdateResult.RolledBack;
                }
                TryDelete(work);
                Message = "ClairSon est passé de la version " + local + " à la version " + man.Version + ".";
                return UpdateResult.Updated;
            }
            catch (Exception ex)
            {
                return Fail("Erreur inattendue : " + ex.Message);
            }
        }

        static void Rollback(string appDir, string backup, List<string> oldFiles, string stamp)
        {
            HashSet<string> oldSet = new HashSet<string>(oldFiles, StringComparer.OrdinalIgnoreCase);
            foreach (string rel in ManagedFiles(appDir))
                if (!oldSet.Contains(rel))
                {
                    try { MoveFile(Path.Combine(appDir, rel), Path.Combine(appDir, "sauvegardes", "echec-" + stamp, rel)); } catch { }
                }
            foreach (string rel in oldFiles) CopyFile(Path.Combine(backup, rel), Path.Combine(appDir, rel));
        }

        static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        UpdateResult Fail(string msg)
        {
            Message = msg;
            return UpdateResult.Failed;
        }
    }
}
