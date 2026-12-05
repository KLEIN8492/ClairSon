// ClairSon — raccourcis, démarrage automatique, réglage de réduction des sons, version de Windows. Sans droits administrateur.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ClairSon
{
    public static class Shortcuts
    {
        public const string AppName = "ClairSon";

        public static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), AppName + ".lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }
        public static string DesktopUpdateLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Mettre à jour " + AppName + ".lnk"); } }

        /// <summary>
        /// Ligne de commande qui ne laisse jamais de console visible, même si Windows Terminal est le terminal par défaut :
        /// conhost.exe --headless héberge PowerShell sans fenêtre.
        /// </summary>
        /// <summary>Version « ClairSon.exe » : chemin de l'exe installé. null = version PowerShell.</summary>
        public static string ExePath;

        public static void Command(string appDir, string script, string args, out string exe, out string arguments)
        {
            if (ExePath != null)
            {
                exe = ExePath;
                if (string.Equals(script, "MettreAJour.ps1", StringComparison.OrdinalIgnoreCase)) arguments = "/maj";
                else if (args != null && args.IndexOf("-Reduit", StringComparison.OrdinalIgnoreCase) >= 0) arguments = "/reduit";
                else arguments = "";
                return;
            }
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string ps = Path.Combine(sys, @"WindowsPowerShell\v1.0\powershell.exe");
            exe = Path.Combine(sys, "conhost.exe");
            arguments = "--headless \"" + ps + "\" -NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -WindowStyle Hidden -File \""
                + Path.Combine(appDir, script) + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args);
        }

        public static void Create(string linkPath, string appDir, string script, string args, string description)
        {
            string exe, arguments;
            Command(appDir, script, args, out exe, out arguments);
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
                try
                {
                    Type lt = lnk.GetType();
                    lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
                    lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { arguments });
                    lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { appDir });
                    lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { description });
                    string ico = ExePath ?? Path.Combine(appDir, "ClairSon.ico");
                    if (File.Exists(ico)) lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { ico + ",0" });
                    // conhost : fenêtre réduite (7) ; l'exe gère lui-même sa fenêtre (1 = normale)
                    lt.InvokeMember("WindowStyle", BindingFlags.SetProperty, null, lnk, new object[] { ExePath != null ? 1 : 7 });
                    lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                }
                finally { Marshal.ReleaseComObject(lnk); }
            }
            finally { Marshal.ReleaseComObject(shell); }
        }

        public static bool AutoStartEnabled { get { return File.Exists(StartupLink); } }

        public static void SetAutoStart(string appDir, bool on)
        {
            if (on) Create(StartupLink, appDir, "ClairSon.ps1", "-Reduit", "ClairSon — démarrage réduit à l'ouverture de session");
            else if (File.Exists(StartupLink)) File.Delete(StartupLink);
        }

        public static void CreateDesktop(string appDir)
        {
            Create(DesktopLink, appDir, "ClairSon.ps1", "", "ClairSon — son du PC corrigé vers les prothèses");
            Create(DesktopUpdateLink, appDir, "MettreAJour.ps1", "", "Mettre à jour ClairSon");
        }

        public static void RemoveAll()
        {
            foreach (string p in new string[] { StartupLink, DesktopLink, DesktopUpdateLink })
                if (File.Exists(p)) File.Delete(p);
        }
    }

    public static class WinInfo
    {
        const string DuckKey = @"Software\Microsoft\Multimedia\Audio";

        /// <summary>Réglage « Communications » de Windows : 3 = ne rien faire (pas de réduction des autres sons).</summary>
        public static int DuckingPreference()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(DuckKey))
                {
                    object v = k == null ? null : k.GetValue("UserDuckingPreference");
                    return v is int ? (int)v : 1;   // absent = « réduire de 80 % » (défaut Windows)
                }
            }
            catch { return -1; }
        }

        public static string DuckingText(int pref)
        {
            switch (pref)
            {
                case 0: return "couper tous les autres sons";
                case 1: return "réduire les autres sons de 80 % (défaut)";
                case 2: return "réduire les autres sons de 50 %";
                case 3: return "ne rien faire";
                default: return "inconnu";
            }
        }

        /// <summary>Réglage propre à l'utilisateur (HKCU), sans droits administrateur. N'agit sur aucun volume.</summary>
        public static bool DisableDucking()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(DuckKey)) k.SetValue("UserDuckingPreference", 3, RegistryValueKind.DWord);
                return true;
            }
            catch { return false; }
        }

        public static string WindowsVersion()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    string name = Convert.ToString(k.GetValue("ProductName"));
                    string disp = Convert.ToString(k.GetValue("DisplayVersion"));
                    string build = Convert.ToString(k.GetValue("CurrentBuild"));
                    object ubr = k.GetValue("UBR");
                    int b; int.TryParse(build, out b);
                    if (b >= 22000) name = name.Replace("Windows 10", "Windows 11");
                    return name + " " + disp + " (build " + build + (ubr != null ? "." + ubr : "") + ")";
                }
            }
            catch { return Environment.OSVersion.VersionString; }
        }
    }
}
