# ClairSon

Égaliseur, compresseur et limiteur pour tout le son d'un PC Windows 11, envoyé vers des prothèses auditives Bluetooth.
Cahier des charges : version du 2026-12-05. Mode d'emploi utilisateur : `docs/MODE-EMPLOI.txt`.

## Une commande

```bash
./build.sh          # compile tout comme sous Windows 11, teste, crée dist/
./build.sh --test   # compile + teste seulement
./build.sh --publier  # … puis publie la version sur GitHub Releases
```

Échoue si la compilation ou un test échoue. Outils : SDK .NET 8 dans `~/.dotnet` (développement seulement ; rien n'est livré).

## Architecture

| Fichier | Rôle | Testé sur Mac |
|---|---|---|
| `src/Dsp.cs` | pré-gain → égaliseur 31 bandes précis → compresseur → volume → limiteur | oui |
| `src/Bridge.cs` | pont d'horloges capture/sortie (rééchantillonnage adaptatif, sauts, cible 25 ms, plafond 50 ms) | oui |
| `src/Spectrum.cs` | spectre en direct (FFT 4096, fenêtre de Hann) | oui |
| `src/Control.cs` | états, pause, veille, sons de Windows ; journal des coupures | oui |
| `src/Settings.cs` | réglages et préréglages en texte, écriture atomique + `.bak` | oui |
| `src/Updater.cs` | mise à jour : vérifier avant de fermer, sauvegarde, retour arrière | oui |
| `src/SelfTest.cs` | tous les tests (aussi lancés à l'installation et avant une mise à jour) | — |
| `src/Wasapi.cs`, `src/Engine.cs` | WASAPI : source = tout le PC (boucle de la sortie par défaut), une application (process loopback) ou une entrée (VB-CABLE) ; envoi événementiel, larsen, sons système | compilé |
| `src/VirtualCable.cs` | VB-CABLE : détection, téléchargement officiel, vérification de signature, installateur lancé avec l'accord administrateur | compilé |
| `src/UiControls.cs`, `src/UiKit.cs`, `src/MainForm.cs`, `src/RoutingForm.cs`, `src/SettingsForm.cs` | interface WinForms (maquette `design/maquette.html`), routing, icône, accessibilité | compilé |
| `src/WinSystem.cs`, `src/WinUpdate.cs`, `src/Program.cs` | raccourcis, proxy, instance unique | compilé |
| `scripts/*.ps1` | lanceur sans console, chargeur/compilateur, installation, mise à jour, désinstallation | — |

- **Sans dépendance** : les `.cs` sont compilés sur le poste par le compilateur C# 5 fourni avec .NET Framework 4.8
  (`Chargeur.ps1`, CodeDom, `/optimize+`), une seule fois ; la DLL est gardée dans `cache/` sous l'empreinte des sources.
  `build/ClairSon.Check.csproj` impose sur le Mac exactement ces contraintes (net48, `LangVersion 5`).
- **Sans console** : raccourcis vers `conhost.exe --headless powershell.exe … -File ClairSon.ps1` (reste invisible même si Windows Terminal est le terminal par défaut).
- **Égaliseur précis (F13)** : cloches RBJ de 0,8 octave ; gains calculés par matrice d'interaction + itérations de Newton
  (écart aux centres < 0,002 dB), adoucissement local seulement des bandes qui dépasseraient « curseur max + 1 dB ».
  Au-delà de fs/4 (≈ 11–12 kHz), une coupe isolée peut déborder un peu sur la bande voisine ; la courbe affichée reste la réponse réelle.
- **Capture par application** : `ActivateAudioInterfaceAsync("VAD\\Process_Loopback")` + `AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS`
  (arbre de processus inclus) ; l'application est retrouvée par son exe racine (ms-teams, msedgewebview2 → ms-teams).
- **Câble virtuel** : un vrai périphérique de sortie exige un pilote noyau signé Microsoft ; ClairSon s'appuie donc sur
  VB-CABLE, téléchargé depuis vb-audio.com (non redistribué), signature vérifiée, installé avec l'accord UAC de l'utilisateur.

## Deux façons de livrer le même code

- **`ClairSon.exe`** (`exe/`) : tout `src/` + `exe/Main.cs` compilés en un seul exe .NET Framework 4.8.
  Au premier double-clic il se copie dans `%APPDATA%\ClairSon\programme` (marque « venu d'Internet » retirée),
  lance les tests, crée les raccourcis (`/reduit`, `/maj`), puis démarre. La mise à jour (`/maj`) tourne depuis
  une copie dans `cache/` pour pouvoir remplacer l'exe ; même `Updater` (vérification avant fermeture, retour arrière),
  paquet `ClairSon-exe-<v>.zip` + `manifest-exe.txt`.
- **PowerShell** (`scripts/`) : compilation sur le poste, sans exe. Installation en une ligne : `web/installer-web.ps1`.

## Livraison

`dist/ClairSon-<v>.zip` (mise à jour), `dist/ClairSon-<v>-mail.zip` (scripts en `.ps1.txt`), `dist/manifest.txt`.
Publier le zip et `manifest.txt` au même endroit, et mettre l'adresse du manifeste dans `source-mise-a-jour.txt`.
