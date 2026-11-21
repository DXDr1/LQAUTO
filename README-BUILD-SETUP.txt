LQAUTO setup/release build

Run in project folder:

  powershell -ExecutionPolicy Bypass -File .\scripts\pack-release.ps1 -Version 1.2.2

Output folder:

  Releases\

Upload these files to GitHub Release for auto update:

  version.json
  LQAUTO-Patch.exe

New install / optional fallback upload:

  LQAUTO-Setup.exe

LQAUTO-Setup.exe is the full installer for fresh installs.
LQAUTO-Patch.exe contains only files whose SHA-256 changed compared with the previous version.json.
version.json keeps the full file manifest so the next release can generate a smaller patch.

Do NOT upload:
  publish folder
  bin / obj
  *.pdb
  *.xml
  *.nupkg
  RELEASES
  assets.win.json
  releases.win.json
  LQAUTO-win-Portable.zip
  LQAUTO-win-Setup.exe

This installer is built by Inno Setup and shows install folder/drive selection on first install.
Auto update prefers LQAUTO-Patch.exe from patchInstallerUrl. If patch update fails, it uses the full Inno installer silently and keeps the previous install folder when LQAUTO-Setup.exe is also uploaded.
