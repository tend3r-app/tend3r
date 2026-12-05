Weekly Tend3r health check. Tend3r is Louis's suite of bid apps (claude.ai artifacts) plus a Windows launcher that installs them and updates itself from the GitHub repo tend3r-app/tend3r. Working copy: C:\Users\LouisWarner\Documents\Tend3r (read README.md there first). Check the items below, fix only what item 2 allows, and finish with a short report. Never publish to GitHub, never change sharing, never message anyone.

1. Sharing. For each artifact below, call get_artifact and note its `read` value. Colleagues can only open an app whose `read` is "org" (or "users" if they were added by name). List any with "owner" or "users" under "Needs sharing" (Louis does this from the app's Share menu).
   - tend3r (hub) 796d8663-2a8c-4a49-8ce1-91a825654a39
   - fish3r 70737fc1-1176-4ccc-bd6f-20d2093cb5dd
   - ledg3r 670853e0-9f17-4423-ad80-0c3494b24011
   - readii f79d55f3-b4d4-4d19-ba45-ade43e8795b7
   - t3mplate 0ff3ce7f-c87b-45bf-8f49-beaa0b0b0692
   - draft3r cf29b27f-fa34-45af-b3bb-b2f98cdb4a0c
   - valu3 48d1bc4f-9502-45f9-9b32-fffb0c92fb03
   - "Get Tend3r" install page c1360eb0-a3f6-46f3-b377-abd45d12a97d (should be shared with the team)
   - "Tend3r pilot" tracker 17442074-2839-4686-8dd8-d3844da5a505 (private to Louis is fine)

2. Window icons. For each of the 7 apps, read_artifact the first ~60 lines and look for `<link rel="icon"`. Other Claude sessions sometimes republish an app from an old copy and drop it. If it is missing, add it back with edit_version (pass shared_live when `read` is users/org/public): insert `<link rel="icon" type="image/svg+xml" href="data:image/svg+xml;base64,<B64>">` straight after the `<!-- /s3-strip v2 -->` line if there is one, otherwise straight after the `<title>` element, where <B64> is the base64 of the file C:\Users\LouisWarner\Documents\Tend3r\icons\svg\<id>.svg (compute it with PowerShell: [Convert]::ToBase64String([IO.File]::ReadAllBytes(path))). If edit_version is refused once, send the same call again once. Change nothing else in any app.
   Also note, without changing it, whether the shared menu strip (`<nav class="s3-strip"`) is still present in each app.

3. Download links. With PowerShell (Invoke-WebRequest -Method Head -MaximumRedirection 5 -UseBasicParsing) check both return 200:
   https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup.exe
   https://github.com/tend3r-app/tend3r/releases/latest/download/Tend3r-Setup-Pilot.exe

4. Releases. Using the GitHub CLI (gh; if not on PATH it is under %LOCALAPPDATA%\Microsoft\WinGet\Packages\GitHub.cli_*\bin\gh.exe), read the `version` and `launcher.version` of apps.json and apps.pilot.json: `gh api repos/tend3r-app/tend3r/contents/<file> -H "Accept: application/vnd.github.raw"`. If the pilot list is ahead of the normal one, say so and how long ago apps.pilot.json last changed (`gh api "repos/tend3r-app/tend3r/commits?path=apps.pilot.json&per_page=1" --jq ".[0].commit.committer.date"`). Over 14 days ahead: suggest Louis says "promote Tend3r" if the pilot went well. If gh is not signed in, skip this item and say so.

5. This PC. Read the last 40 lines of %LOCALAPPDATA%\Programs\Tend3r\tend3r.log. Report lines from the last 7 days that contain "failed", "rejected", "error" or "unavailable" (the occasional "feed unavailable" is fine if later lines show a successful check). Report the installed version from %LOCALAPPDATA%\Programs\Tend3r\apps.json (`launcher.version`) and the channel from state.txt (`channel=`, absent means normal).

Report format, plain and short:
- First line: "All fine" or "<n> things need you".
- Then only the sections with something in them: Needs sharing / Icons fixed / Strip missing / Download links / Releases / This PC.
