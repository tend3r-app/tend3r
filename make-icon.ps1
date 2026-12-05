# Turns a 120x120 SVG app icon into a Windows .ico (16-256 px) using headless Chrome or Edge.
#   .\make-icon.ps1 -Svg icons\svg\newapp.svg -Out icons\newapp.ico
param([Parameter(Mandatory)][string]$Svg, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$browser = @("$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw 'Needs Chrome or Edge' }
$svgPath = (Resolve-Path $Svg).Path
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("tend3r-icon-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
try {
  $sizes = 16, 32, 48, 64, 128, 256; $pngs = @()
  foreach ($z in $sizes) {
    $html = "$tmp\i$z.html"
    "<html><body style='margin:0;background:transparent'><img src='file:///$($svgPath -replace '\\','/')' width='$z' height='$z' style='display:block'></body></html>" | Set-Content $html -Encoding UTF8
    $argList = @('--headless', '--disable-gpu', '--hide-scrollbars', '--default-background-color=00000000', "--window-size=$z,$z", "`"--screenshot=$tmp\i$z.png`"", "`"file:///$($html -replace '\\','/')`"")
    Start-Process $browser -ArgumentList $argList -Wait -WindowStyle Hidden -RedirectStandardError "$tmp\err.txt" -RedirectStandardOutput "$tmp\out.txt"
    $b = [IO.File]::ReadAllBytes("$tmp\i$z.png")
    $wpx = [BitConverter]::ToUInt32(($b[19], $b[18], $b[17], $b[16]), 0)
    if ($wpx -ne $z) { throw "Render at $z px came out $wpx px" }
    $pngs += , $b
  }
  $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
  $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
  $off = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $z = $sizes[$i] % 256
    $bw.Write([byte]$z); $bw.Write([byte]$z); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off)
    $off += $pngs[$i].Length
  }
  foreach ($p in $pngs) { $bw.Write($p) }
  [IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out), $ms.ToArray())
  "Wrote $Out"
}
finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
