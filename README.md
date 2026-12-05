# Tend3r

Installer, launcher and self-updater for the Tend3r bid apps (Fish3r, Ledg3r, Readii, T3mplate, Draft3r, Valu3 and the Tend3r hub). The apps themselves are claude.ai pages and update live; this repo keeps everyone's shortcuts, icons and launcher in step.

**New to Tend3r?** Download [Tend3r-Setup.exe](https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup.exe), run it, and click Install. If Windows says "Windows protected your PC", click **More info → Run anyway**. You need a Valence Claude login to use the apps.

## How updates reach PCs

Every shortcut runs `Tend3r.exe --open <app>`. It opens the app at once (in Claude desktop if that app is installed there, otherwise in the browser) and then reads `apps.json` from this repo. If the list changed it adds, removes or renames shortcuts, swaps icons, updates itself and shows a one-line note. It also checks at Windows sign-in. Offline, everything still opens from the last list.

## Files

| File | What it is |
| --- | --- |
| `apps.src.json` | The list you edit: feed `version`, `whatsNew` note, and the apps in order (first = hub). |
| `icons/<id>.ico`, `icons/svg/<id>.svg` | App icons. Make an .ico from a 120×120 SVG with `make-icon.ps1`. |
| `apps.json` | Generated live feed, with icon and launcher checksums. Never edit by hand. |
| `launcher/Tend3r.exe` | The program PCs update themselves to. |
| `Tend3r-Setup.exe` | The same program, for first installs. |
| `src/Tend3r.cs` | Source. Bump `Version` to push a new launcher to every PC. |

## Releasing (or just ask Claude to "release Tend3r")

1. Edit `apps.src.json` (add/remove/rename apps), add any new icon, raise `version` by 1 and write a short `whatsNew`.
2. `.\build.ps1 -Owner <github-org>` compiles, self-tests and writes `apps.json`.
3. `.\publish.ps1 -Message "what changed"` uploads only what changed (needs the GitHub CLI, signed in once).
4. If you raised the launcher `Version`, also refresh the download link: `gh release create v<version> Tend3r-Setup.exe --repo tend3r-app/tend3r --title "Tend3r <version>" --notes "..." --latest`.

Installed PCs pick it up the next time someone opens an app or signs in to Windows. GitHub can take up to 5 minutes to serve the new list, and each PC checks at most every 10 minutes (run `Tend3r.exe --sync --now` to check at once). If raw.githubusercontent.com is blocked on a network, the launcher falls back to GitHub's API.

## Safety

- A new launcher is only used if its SHA-256 matches `apps.json` and it passes a self-test; the previous version is kept as `Tend3r.prev.exe`.
- App links must be on claude.ai, so a bad edit cannot point shortcuts elsewhere.
- Anyone who can write to this repo can push a program to every PC: keep two-factor sign-in on and owners to one or two people.
- Uninstall from **Settings → Apps → Tend3r**. Logs: `%LOCALAPPDATA%\Programs\Tend3r\tend3r.log`.
