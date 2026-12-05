# Tend3r

Installer, launcher and self-updater for the Tend3r bid apps (Fish3r, Ledg3r, Readii, T3mplate, Draft3r, Valu3 and the Tend3r hub). The apps themselves are claude.ai pages and update live; this repo keeps everyone's shortcuts, icons and launcher in step.

**New to Tend3r?** Download [Tend3r-Setup.exe](https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup.exe) (pilot team: [Tend3r-Setup-Pilot.exe](https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup-Pilot.exe)), run it, and click Install. If Windows says "Windows protected your PC", click **More info → Run anyway**. You need a Valence Claude login to use the apps. Friendly install page: https://claude.ai/artifact/Qro84DDtV9WrURrc1YNEPv

## How updates reach PCs

Every shortcut runs `Tend3r.exe --open <app>`. It opens the app at once (in Claude desktop if that app is installed there, otherwise in the browser) and then reads the app list from this repo. If the list changed it adds, removes or renames shortcuts, swaps icons, updates itself and shows a one-line note. It also checks at Windows sign-in. Offline, everything still opens from the last list.

There are two lists:

- **`apps.pilot.json`**: read by pilot PCs. Every release goes here first.
- **`apps.json`**: read by everyone else. A release reaches it only when promoted.

A PC is on the pilot if it was installed with `Tend3r-Setup-Pilot.exe` (any setup file with "pilot" in its name). Switch a PC with `Tend3r.exe --channel pilot` or `--channel stable` (in `%LOCALAPPDATA%\Programs\Tend3r`). If the pilot list can't be read, a pilot PC follows the normal one.

## Files

| File | What it is |
| --- | --- |
| `apps.src.json` | The list you edit: feed `version`, `whatsNew` note, and the apps in order (first = hub). |
| `icons/<id>.ico`, `icons/svg/<id>.svg` | App icons. Make an .ico from a 120×120 SVG with `make-icon.ps1`. |
| `apps.pilot.json`, `apps.json` | Generated lists (pilot, everyone), with icon and launcher checksums. Never edit by hand. |
| `launcher/pilot/Tend3r.exe`, `launcher/Tend3r.exe` | The program pilot PCs / everyone update themselves to. |
| `Tend3r-Setup-Pilot.exe`, `Tend3r-Setup.exe` | The same programs, for first installs. |
| `src/Tend3r.cs` | Source. Bump `Version` to push a new launcher. |
| `build.ps1`, `publish.ps1`, `promote.ps1` | Build, upload, and pass a pilot release to everyone. |
| `health-check.md` | What the weekly Claude health check (Mondays 9am, on Louis's PC) looks at. |

## Releasing (or just ask Claude to "release Tend3r", then "promote Tend3r")

1. Edit `apps.src.json` (add/remove/rename apps), add any new icon, raise `version` by 1 and write a short `whatsNew`.
2. `.\build.ps1 -Owner tend3r-app` compiles, self-tests and writes the **pilot** files.
3. `.\publish.ps1 -Message "what changed"` uploads only what changed (needs the GitHub CLI, signed in once). Pilot PCs pick it up.
4. When the pilot has used it for a few days with no problems: `.\promote.ps1 -Message "what changed"`. It copies exactly the tested files to the normal list, uploads them, and, if the launcher version changed, refreshes the download links.

For an urgent fix that must reach everyone at once, build with `-Channel stable` and publish (skips the pilot; use rarely).

Installed PCs pick changes up the next time someone opens an app or signs in to Windows. GitHub can take up to 5 minutes to serve a new list, and each PC checks at most every 10 minutes (run `Tend3r.exe --sync --now` to check at once). If raw.githubusercontent.com is blocked on a network, the launcher falls back to GitHub's API.

## If something goes wrong

- **A bad release reached the pilot.** Fix `apps.src.json` (or put the old one back from the repo history), raise `version` again, build and publish. Pilot PCs follow within minutes. Everyone else never saw it.
- **A bad release reached everyone.** Same, then promote at once. A launcher that fails its checksum or self-test is never used, and each PC keeps its previous launcher as `Tend3r.prev.exe`.
- **One PC is stuck.** Run the setup file again and click Reinstall. The log is `%LOCALAPPDATA%\Programs\Tend3r\tend3r.log`.
- **Louis is away.** Someone else needs to be an owner of the `tend3r-app` GitHub organisation (Settings → People → invite, role Owner) and own or edit the Claude apps. With the GitHub CLI signed in to their own account and this repo downloaded (`gh repo clone tend3r-app/tend3r`), they can follow the steps above. Keep owners to one or two people.

## Safety

- A new launcher is only used if its SHA-256 matches the list and it passes a self-test; the previous version is kept as `Tend3r.prev.exe`.
- App links must be on claude.ai, so a bad edit cannot point shortcuts elsewhere.
- Anyone who can write to this repo can push a program to every PC: keep two-factor sign-in on and owners to one or two people.
- Uninstall from **Settings → Apps → Tend3r**.
