# Uploads the built Tend3r files to GitHub with the GitHub CLI (gh), no git needed.
# Only files that changed are sent, and apps.json goes last, so installed PCs never
# see a list that points at files not uploaded yet.
#   .\publish.ps1 -Message "Add Bid Calendar"            (owner/repo from release.json)
#   .\publish.ps1 -WhatIf                                 (show what would change)
param([string]$Message = 'Tend3r release', [switch]$WhatIf)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$cfg = Get-Content "$root\release.json" -Raw | ConvertFrom-Json
if (-not $cfg.owner) { throw 'release.json has no owner yet' }
$repo = "$($cfg.owner)/$($cfg.repo)"
$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = @(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GitHub.cli_*\bin\gh.exe", "$env:LOCALAPPDATA\Programs\GitHub CLI\gh.exe", "$env:ProgramFiles\GitHub CLI\gh.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName) + @("") | Select-Object -First 1 }
if (-not $gh -or -not (Test-Path $gh)) { throw 'GitHub CLI not found. Install: winget install --id GitHub.cli --scope user' }

function Get-BlobSha([string]$path) {
  $bytes = [IO.File]::ReadAllBytes($path)
  $head = [Text.Encoding]::ASCII.GetBytes("blob $($bytes.Length)`0")
  $sha1 = [Security.Cryptography.SHA1]::Create()
  $all = New-Object byte[] ($head.Length + $bytes.Length)
  [Array]::Copy($head, $all, $head.Length); [Array]::Copy($bytes, 0, $all, $head.Length, $bytes.Length)
  -join ($sha1.ComputeHash($all) | ForEach-Object { $_.ToString('x2') })
}

# Remote file list with blob hashes (one call).
$branch = $cfg.branch
$remote = @{}
$treeJson = & $gh api "repos/$repo/git/trees/${branch}?recursive=1" 2>$null
if ($LASTEXITCODE -eq 0 -and $treeJson) { foreach ($t in ($treeJson | ConvertFrom-Json).tree) { if ($t.type -eq 'blob') { $remote[$t.path] = $t.sha } } }

$files = @()
$files += Get-ChildItem "$root\icons" -File -Recurse | Where-Object { $_.Extension -in '.ico', '.svg' }
$files += Get-ChildItem "$root\src" -File
$files += Get-Item "$root\launcher\Tend3r.exe", "$root\Tend3r-Setup.exe", "$root\apps.src.json", "$root\build.ps1", "$root\make-icon.ps1", "$root\publish.ps1", "$root\promote.ps1", "$root\health-check.md", "$root\release.json", "$root\README.md"
# Suite 2.0: one setup file. apps.pilot.json is kept identical to apps.json for PCs installed from the old pilot file.
$files += Get-Item "$root\apps.pilot.json" -ErrorAction SilentlyContinue   # the lists go last
$files += Get-Item "$root\apps.json"

$sent = 0
foreach ($f in $files) {
  $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
  $sha = Get-BlobSha $f.FullName
  if ($remote[$rel] -eq $sha) { continue }
  if ($WhatIf) { "would upload $rel"; $sent++; continue }
  $body = @{ message = "$Message ($rel)"; content = [Convert]::ToBase64String([IO.File]::ReadAllBytes($f.FullName)); branch = $branch }
  if ($remote.ContainsKey($rel)) { $body.sha = $remote[$rel] }
  $tmp = [IO.Path]::GetTempFileName()
  [IO.File]::WriteAllText($tmp, ($body | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding $false))
  & $gh api -X PUT "repos/$repo/contents/$rel" --input $tmp --silent
  $code = $LASTEXITCODE; Remove-Item $tmp
  if ($code -ne 0) { throw "Upload failed for $rel" }
  "uploaded $rel"; $sent++
}
if ($sent -eq 0) { 'Nothing changed.' } else { "Done: $sent file(s) -> https://github.com/$repo" }

# A new launcher version also needs the download link refreshed (a GitHub release holding Tend3r-Setup.exe).
if (-not $WhatIf) {
  $v = ([IO.File]::ReadAllText("$root\apps.json") | ConvertFrom-Json).launcher.version
  $ErrorActionPreference = 'Continue'; & $gh release view "v$v" --repo $repo 2>&1 | Out-Null; $ErrorActionPreference = 'Stop'
  if ($LASTEXITCODE -ne 0) {
    & $gh release create "v$v" "$root\Tend3r-Setup.exe" --repo $repo --title "Tend3r Suite $v" --notes $Message --latest
    if ($LASTEXITCODE -ne 0) { throw 'Download link not refreshed: gh release create failed' }
    "Download link now serves Tend3r $v"
  }
}