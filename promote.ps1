# Passes the release the pilot PCs have been trying to everyone.
#   .\promote.ps1 -Message "Bid Calendar for everyone"   (copies pilot -> normal, publishes, refreshes the download link)
#   .\promote.ps1 -WhatIf                                 (show what would change, publish nothing)
# Exactly the files the pilot PCs tested are used: nothing is rebuilt.
param([string]$Message = 'Tend3r: pilot release to everyone', [switch]$WhatIf)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
foreach ($p in 'apps.pilot.json', 'launcher\pilot\Tend3r.exe', 'Tend3r-Setup-Pilot.exe') {
  if (-not (Test-Path "$root\$p")) { throw "No pilot release found ($p is missing). Run .\build.ps1 first." }
}
$utf8 = New-Object Text.UTF8Encoding $false
$pilot = [IO.File]::ReadAllText("$root\apps.pilot.json")
$feed = $pilot | ConvertFrom-Json
if ($feed.launcher.url -ne 'launcher/pilot/Tend3r.exe') { throw 'apps.pilot.json does not point at launcher/pilot/Tend3r.exe' }
if ((Get-FileHash -Algorithm SHA256 "$root\launcher\pilot\Tend3r.exe").Hash.ToLowerInvariant() -ne $feed.launcher.sha256) { throw 'launcher\pilot\Tend3r.exe does not match apps.pilot.json; rebuild the pilot first' }
$stable = $pilot.Replace('"launcher/pilot/Tend3r.exe"', '"launcher/Tend3r.exe"')

$oldVersion = ''
if (Test-Path "$root\apps.json") { try { $oldVersion = ([IO.File]::ReadAllText("$root\apps.json") | ConvertFrom-Json).launcher.version } catch { } }
if ($WhatIf) {
  "would make feed v$($feed.version) (launcher $($feed.launcher.version)) the normal release"
  if ($oldVersion -ne $feed.launcher.version) { "would refresh the download link to Tend3r $($feed.launcher.version)" }
  return
}
New-Item -ItemType Directory -Force "$root\launcher" | Out-Null
Copy-Item "$root\launcher\pilot\Tend3r.exe" "$root\launcher\Tend3r.exe" -Force
Copy-Item "$root\Tend3r-Setup-Pilot.exe" "$root\Tend3r-Setup.exe" -Force
[IO.File]::WriteAllText("$root\apps.json", $stable, $utf8)
"Promoted feed v$($feed.version), launcher $($feed.launcher.version)"

& "$root\publish.ps1" -Message $Message

if ($oldVersion -ne $feed.launcher.version) {
  $cfg = Get-Content "$root\release.json" -Raw | ConvertFrom-Json
  $gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
  if (-not $gh) { $gh = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GitHub.cli_*\bin\gh.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName }
  $v = $feed.launcher.version
  & $gh release create "v$v" "$root\Tend3r-Setup.exe" "$root\Tend3r-Setup-Pilot.exe" --repo "$($cfg.owner)/$($cfg.repo)" --title "Tend3r $v" --notes $Message --latest
  if ($LASTEXITCODE -ne 0) { throw 'Download link not refreshed: gh release create failed' }
  "Download link now serves Tend3r $v"
}
