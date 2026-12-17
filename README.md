# Tend3r

Installer, launcher and self-updater for the Tend3r bid apps (Fish3r, Ledg3r, Readii, T3mplate, Draft3r, Valu3 and the Tend3r hub). The apps themselves are claude.ai pages and update live; this repo keeps everyone's shortcuts, icons and launcher in step.

**New to Tend3r?** Download [Tend3r-Setup.exe](https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup.exe), run it and click Install. It needs no admin rights, puts every app in the Start menu (and on the desktop if ticked), opens the Tend3r hub, and from then on keeps itself up to date. If Windows says "Windows protected your PC", click **More info**, then **Run anyway**. Sign in to Claude with your Valence account to use the apps. Friendly install page: https://claude.ai/artifact/Qro84DDtV9WrURrc1YNEPv

## How updates reach PCs (Tend3r Suite 2.0)

There is one setup file and one release for everyone. Every shortcut runs `Tend3r.exe --open <app>`: it opens the app at once (in Claude desktop if that app is installed there, otherwise in the browser), then reads `apps.json` from this repo. If the list changed it adds, removes or renames shortcuts, swaps icons, updates itself and shows a one-line note. It also checks at Windows sign-in. Offline, everything still opens from the last list.

The old pilot channel is retired. `apps.pilot.json` is still written, identical to `apps.json`, only so PCs installed from the old pilot file pick up launcher 2.2.0; from then on they read `apps.json` like everyone else.

## Files

| File | What it is |
| --- | --- |
| `apps.src.json` | The list you edit: feed `version`, `whatsNew` note, and the apps in order (first = hub). |
| `icons/<id>.ico`, `icons/svg/<id>.svg` | App icons. Make an .ico from a 120×120 SVG with `make-icon.ps1`. |
| `apps.json` (and its copy `apps.pilot.json`) | The generated list, with icon and launcher checksums. Never edit by hand. |
| `launcher/Tend3r.exe` | The program every PC updates itself to. |
| `Tend3r-Setup.exe` | The same program, for first installs. |
| `src/Tend3r.cs` | Source. Bump `Version` to push a new launcher. |
| `build.ps1`, `publish.ps1` | Build, then upload (and refresh the download link when the launcher version changes). |
| `health-check.md` | What the weekly Claude health check (Mondays 9am, on Louis's PC) looks at. |

## Releasing (or just ask Claude to "release Tend3r")

1. Edit `apps.src.json` (add/remove/rename apps), add any new icon, raise `version` by 1 and write a short `whatsNew`.
2. `.\build.ps1 -Owner tend3r-app` compiles, self-tests and writes the release files.
3. `.\publish.ps1 -Message "what changed"` uploads only what changed (needs the GitHub CLI, signed in once). If the launcher version is new, it also makes the GitHub release so the download link serves it. Every PC picks it up.

Installed PCs pick changes up the next time someone opens an app or signs in to Windows. GitHub can take up to 5 minutes to serve a new list, and each PC checks at most every 10 minutes (run `Tend3r.exe --sync --now` to check at once). If raw.githubusercontent.com is blocked on a network, the launcher falls back to GitHub's API.

## If something goes wrong

- **A bad release went out.** Fix `apps.src.json` (or put the old one back from the repo history), raise `version` again, build and publish. A launcher that fails its checksum or self-test is never used, and each PC keeps its previous launcher as `Tend3r.prev.exe`.
- **One PC is stuck.** Run the setup file again and click Reinstall. The log is `%LOCALAPPDATA%\Programs\Tend3r\tend3r.log`.
- **Louis is away.** Someone else needs to be an owner of the `tend3r-app` GitHub organisation (Settings → People → invite, role Owner) and own or edit the Claude apps. With the GitHub CLI signed in to their own account and this repo downloaded (`gh repo clone tend3r-app/tend3r`), they can follow the steps above. Keep owners to one or two people.

## Safety

- A new launcher is only used if its SHA-256 matches the list and it passes a self-test; the previous version is kept as `Tend3r.prev.exe`.
- App links must be on claude.ai, so a bad edit cannot point shortcuts elsewhere.
- Anyone who can write to this repo can push a program to every PC: keep two-factor sign-in on and owners to one or two people.
- Uninstall from **Settings → Apps → Tend3r**.
