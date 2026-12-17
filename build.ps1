# Builds Tend3r from apps.src.json + icons/ + src/:
#   apps.json            the live feed every installed launcher reads
#   launcher/Tend3r.exe  the program installed PCs update themselves to
#   Tend3r-Setup.exe     the same program, named for first-time installs
#
#   .\build.ps1 -Owner <github-org>   (bakes in https://raw.githubusercontent.com/<org>/tend3r/main/apps.json)
#   .\build.ps1 -FeedUrl <url>        (any feed address, e.g. file:///C:/test/apps.json for testing)
#   -Channel pilot (default)  writes apps.pilot.json, launcher/pilot/Tend3r.exe, Tend3r-Setup-Pilot.exe
#                             (only pilot PCs see it; .\promote.ps1 later passes it to everyone)
#   -Channel stable           writes apps.json, launcher/Tend3r.exe, Tend3r-Setup.exe (everyone at once)
param([string]$Owner, [string]$FeedUrl, [string]$OutDir, [string]$Channel = 'stable')
$ErrorActionPreference = 'Stop'
$Channel = 'stable' # Suite 2.0: one release for everyone (the pilot channel is retired)
$root = $PSScriptRoot
if (-not $OutDir) { $OutDir = $root }
if (-not $FeedUrl) { if ($Owner) { $FeedUrl = "https://raw.githubusercontent.com/$Owner/tend3r/main/apps.json" } else { throw 'Give -Owner or -FeedUrl' } }

function Get-Sha([string]$p) { (Get-FileHash -Algorithm SHA256 $p).Hash.ToLowerInvariant() }
function ConvertTo-JsonText($o) { $o | ConvertTo-Json -Depth 6 }

$src = Get-Content "$root\apps.src.json" -Raw | ConvertFrom-Json
$apps = @()
foreach ($a in $src.apps) {
  $ico = "$root\icons\$($a.id).ico"
  if (-not (Test-Path $ico)) { throw "Missing icon icons\$($a.id).ico" }
  if ($a.url -notlike 'https://claude.ai/*') { throw "App $($a.id) has a URL that is not on claude.ai" }
  $apps += [ordered]@{ id = $a.id; name = $a.name; url = $a.url; uuid = $a.uuid; icon = "icons/$($a.id).ico"; iconSha256 = (Get-Sha $ico) }
}
$feed = [ordered]@{ version = [int]$src.version; whatsNew = [string]$src.whatsNew; apps = $apps }

# 1. The copy built into the program (no launcher block: a program cannot contain its own checksum).
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("tend3r-build-" + [guid]::NewGuid())
New-Item -ItemType Directory $tmp | Out-Null
try {
  [IO.File]::WriteAllText("$tmp\apps.json", (ConvertTo-JsonText $feed), (New-Object Text.UTF8Encoding $false))
  $code = [IO.File]::ReadAllText("$root\src\Tend3r.cs")
  $code = [regex]::Replace($code, 'DefaultFeed = "[^"]*"', 'DefaultFeed = "' + $FeedUrl + '"')
  [IO.File]::WriteAllText("$tmp\Tend3r.cs", $code)
  $version = [regex]::Match($code, 'Version = "([0-9.]+)"').Groups[1].Value

  $res = @("/resource:$tmp\apps.json,apps.json", "/resource:$root\src\logo.png,logo.png")
  foreach ($a in $src.apps) { $res += "/resource:$root\icons\$($a.id).ico,$($a.id).ico" }
  $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
  $sub = if ($Channel -eq 'pilot') { 'launcher/pilot' } else { 'launcher' }
  $feedName = if ($Channel -eq 'pilot') { 'apps.pilot.json' } else { 'apps.json' }
  $setupName = if ($Channel -eq 'pilot') { 'Tend3r-Setup-Pilot.exe' } else { 'Tend3r-Setup.exe' }
  New-Item -ItemType Directory -Force "$OutDir\$sub" | Out-Null
  $exe = "$OutDir\$sub\Tend3r.exe"
  & $csc /nologo /target:winexe /optimize+ "/win32icon:$root\icons\tend3r.ico" /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" @res "$tmp\Tend3r.cs"
  if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }

  # 2. Check the build starts before anything is published.
  $p = Start-Process $exe -ArgumentList '--selftest' -Wait -PassThru
  if ($p.ExitCode -ne 0) { throw "Self-test failed ($($p.ExitCode))" }

  # 3. The live feed, with the launcher's version and checksum.
  $feed.launcher = [ordered]@{ version = $version; url = "$sub/Tend3r.exe"; sha256 = (Get-Sha $exe) }
  [IO.File]::WriteAllText("$OutDir\$feedName", (ConvertTo-JsonText $feed), (New-Object Text.UTF8Encoding $false))
  if ($OutDir -ne $root) {
    New-Item -ItemType Directory -Force "$OutDir\icons" | Out-Null
    foreach ($a in $src.apps) { Copy-Item "$root\icons\$($a.id).ico" "$OutDir\icons\" -Force }
  }
  Copy-Item $exe "$OutDir\$setupName" -Force
  # PCs installed from the old pilot file still read apps.pilot.json until they update: give them the same list.
  Copy-Item "$OutDir\apps.json" "$OutDir\apps.pilot.json" -Force
  "Built Tend3r $version ($Channel), feed v$($feed.version), $($apps.Count) apps -> $OutDir  (feed: $FeedUrl)"
}
finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
