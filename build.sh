#!/usr/bin/env bash
# ClairSon — UNE commande : compile tout (comme sous Windows 11), teste, empaquette.
# Échoue (code ≠ 0) si la compilation ou un seul test échoue (§6).
#   ./build.sh            compile + teste + crée dist/
#   ./build.sh --test     compile + teste seulement
#   ./build.sh --publier  … puis publie la version sur GitHub (dépôt KLEIN8492/ClairSon)
set -euo pipefail
cd "$(dirname "$0")"
DOTNET="${DOTNET:-$HOME/.dotnet/dotnet}"
command -v "$DOTNET" >/dev/null 2>&1 || DOTNET=dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

VERSION="$(tr -d '[:space:]' < VERSION)"
echo "== ClairSon $VERSION"

echo "== 1/3 Compilation de TOUT le code pour Windows (.NET Framework 4.8, C# 5 = Windows PowerShell 5.1)"
if ! out="$("$DOTNET" build build/ClairSon.Check.csproj -c Release --no-incremental -warnaserror -v q -nologo 2>&1)"; then
  echo "$out" | grep -E "error|warning" | sed 's/ \[.*//' | sort -u
  echo "ÉCHEC : compilation"; exit 1
fi
echo "0 erreur, 0 avertissement."
echo "== ClairSon.exe (même code, un seul fichier à double-cliquer)"
rm -rf build/exe-out
if ! out="$("$DOTNET" build exe/ClairSon.Exe.csproj -c Release --no-incremental -warnaserror -v q -nologo -p:ClairSonVersion="$VERSION" -o build/exe-out 2>&1)"; then
  echo "$out" | grep -E "error|warning" | sed 's/ \[.*//' | sort -u
  echo "ÉCHEC : compilation de ClairSon.exe"; exit 1
fi
python3 - "$VERSION" <<'PY2'
import sys
v = sys.argv[1]
data = open("build/exe-out/ClairSon.exe", "rb").read()
assert data[:2] == b"MZ", "pas un exécutable Windows"
assert (v + ".0").encode("utf-16-le") in data, "version absente de ClairSon.exe"
assert "ClairSon.ExeMain".encode() in data or b"ExeMain" in data, "point d'entrée absent"
print("ClairSon.exe : version", v, "-", len(data) // 1024, "Ko")
PY2

echo "== 2/3 Tests sans matériel audio"
"$DOTNET" run --project tests/ClairSon.Tests.csproj -c Release -v q
echo "Tous les tests passent."

[ "${1:-}" = "--test" ] && exit 0

echo "== 3/3 Paquets"
python3 - "$VERSION" <<'PY'
import hashlib, os, shutil, sys, zipfile
version = sys.argv[1]
root = os.getcwd()
dist = os.path.join(root, "dist")
stage = os.path.join(dist, "ClairSon")
if os.path.isdir(stage): shutil.rmtree(stage)
os.makedirs(os.path.join(stage, "src"))

def write_text(dst, text, bom):
    # Windows PowerShell 5.1 lit un .ps1 sans BOM comme de l'ANSI : BOM UTF-8 obligatoire (accents).
    text = text.replace("\r\n", "\n").replace("\n", "\r\n")
    with open(dst, "wb") as f:
        if bom: f.write(b"\xef\xbb\xbf")
        f.write(text.encode("utf-8"))

def copy(src, dst, bom=True):
    write_text(dst, open(src, encoding="utf-8").read(), bom)

for n in sorted(os.listdir("src")):
    if n.endswith(".cs"): copy(os.path.join("src", n), os.path.join(stage, "src", n))
for n in sorted(os.listdir("scripts")):
    if n.endswith(".ps1"): copy(os.path.join("scripts", n), os.path.join(stage, n))
copy("VERSION", os.path.join(stage, "VERSION"), bom=False)
copy("source-mise-a-jour.txt", os.path.join(stage, "source-mise-a-jour.txt"))
copy("docs/MODE-EMPLOI.txt", os.path.join(stage, "MODE-EMPLOI.txt"))

# --- ClairSon.exe : l'exe seul (à télécharger) + paquet de mise à jour de l'exe (exe + VERSION)
exe_src = os.path.join("build", "exe-out", "ClairSon.exe")
shutil.copyfile(exe_src, os.path.join(dist, "ClairSon.exe"))
exe_zip = f"ClairSon-exe-{version}.zip"
with zipfile.ZipFile(os.path.join(dist, exe_zip), "w", zipfile.ZIP_DEFLATED) as z:
    z.write(exe_src, "ClairSon/ClairSon.exe")
    z.writestr("ClairSon/VERSION", version + "\r\n")
exe_sha = hashlib.sha256(open(os.path.join(dist, exe_zip), "rb").read()).hexdigest()
with open(os.path.join(dist, "manifest-exe.txt"), "w", newline="\r\n") as f:
    f.write(f"version={version}\nfichier={exe_zip}\nsha256={exe_sha}\n")
# --- installation en une ligne (lu par « iex » : SANS BOM)
write_text(os.path.join(dist, "installer-web.ps1"), open("web/installer-web.ps1", encoding="utf-8").read(), False)

def make_zip(path, rename_scripts):
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for dirpath, _, files in os.walk(stage):
            for n in sorted(files):
                full = os.path.join(dirpath, n)
                rel = os.path.relpath(full, dist).replace(os.sep, "/")
                if rename_scripts and n.endswith(".ps1"): rel += ".txt"
                z.write(full, rel)
        if rename_scripts:
            z.writestr("ClairSon/LISEZ-MOI-EN-PREMIER.txt", open("docs/LISEZ-MOI-MAIL.txt", encoding="utf-8").read().replace("\n", "\r\n").encode("utf-8-sig"))

zip_name = f"ClairSon-{version}.zip"
make_zip(os.path.join(dist, zip_name), False)
# variante mail : la messagerie refuse les .ps1, même dans un zip -> .ps1.txt (F49)
make_zip(os.path.join(dist, f"ClairSon-{version}-mail.zip"), True)
sha = hashlib.sha256(open(os.path.join(dist, zip_name), "rb").read()).hexdigest()
with open(os.path.join(dist, "manifest.txt"), "w", newline="\r\n") as f:
    f.write(f"version={version}\nfichier={zip_name}\nsha256={sha}\n")
print(f"dist/{zip_name}  (mise à jour, sha256 {sha[:12]}…)")
print(f"dist/ClairSon-{version}-mail.zip  (envoi par mail)")
print("dist/manifest.txt  (à publier à côté du zip pour la mise à jour en un double-clic)")
print("dist/ClairSon.exe + ClairSon-exe-*.zip + manifest-exe.txt  (version exe)")
print("dist/installer-web.ps1  (installation en une ligne)")
PY

if [ "${1:-}" = "--publier" ]; then
  echo "== Publication de v$VERSION sur GitHub"
  git diff --quiet && git diff --cached --quiet || { echo "ÉCHEC : modifications non enregistrées (git commit d'abord)"; exit 1; }
  git push -q
  gh release create "v$VERSION" dist/ClairSon-"$VERSION".zip dist/ClairSon-"$VERSION"-mail.zip dist/manifest.txt \
    dist/ClairSon.exe dist/ClairSon-exe-"$VERSION".zip dist/manifest-exe.txt dist/installer-web.ps1 \
    --title "ClairSon $VERSION" --notes-file docs/NOTES-VERSION.txt
fi
