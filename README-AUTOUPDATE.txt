LQAUTO Auto Update

Current update system:
- Inno Setup builds LQAUTO-Setup.exe for new installations only.
- The release script builds LQAUTO-Patch.zip with only files changed since the previous version.json.
- App checks GitHub latest release manifest:
  https://github.com/DXDr1/LQAUTO/releases/latest/download/version.json
- App downloads LQAUTO-Patch.zip, verifies and extracts it, copies the changed files into the current install folder, then reopens LQAUTO.
- The updater does not download LQAUTO-Setup.exe.

Manual release:
  powershell -ExecutionPolicy Bypass -File .\scripts\pack-release.ps1 -Version 1.2.2

Create GitHub Release tag:
  v1.2.2

Upload:
  Releases\version.json
  Releases\LQAUTO-Patch.zip

New install:
  Releases\LQAUTO-Setup.exe

Note:
- pack-release.ps1 tries to read the previous GitHub version.json.
- LQAUTO-Patch.zip contains only files whose SHA-256 changed from the previous version.json.
- version.json still contains the full file manifest so the next release can diff against it.

If the GitHub repo/release is private, client machines cannot check updates unless you add authenticated update logic.
