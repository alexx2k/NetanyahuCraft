param(
  [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9._-]{0,49}$')][string]$Version,
  [string]$Instance = "$env:APPDATA\PrismLauncher\instances\NetanyahuCraft",
  [switch]$Draft
)
$ErrorActionPreference = 'Stop'
$instanceRoot = (Resolve-Path -LiteralPath $Instance).Path
$game = Join-Path $instanceRoot 'minecraft'
if (!(Test-Path -LiteralPath $game)) { $game = Join-Path $instanceRoot '.minecraft' }
$components = (Get-Content -Raw -LiteralPath "$instanceRoot\mmc-pack.json" | ConvertFrom-Json).components
if (!($components | Where-Object { $_.uid -eq 'net.minecraft' -and $_.version -eq '1.20.1' }) -or
    !($components | Where-Object { $_.uid -eq 'net.minecraftforge' -and $_.version -eq '47.4.32' })) { throw 'Expected a Prism 1.20.1 Forge 47.4.32 client instance' }
$dest = "$PSScriptRoot\out\$Version"
if (Test-Path -LiteralPath $dest) { throw "Already packaged $Version. Choose another version." }
$files = @(Get-ChildItem -LiteralPath "$game\mods" -File | Where-Object Extension -eq '.jar')
if (!$files.Count) { throw 'No active client mods found' }
foreach ($folder in 'kubejs','defaultconfigs','config','scripts') {
  if (Test-Path -LiteralPath "$game\$folder") {
    $files += Get-ChildItem -LiteralPath "$game\$folder" -Recurse -File | Where-Object {
      $relative = $_.FullName.Substring($game.Length+1).Replace('\','/')
      $_.Extension -in '.js','.zs','.json','.json5','.properties','.png','.snbt','.toml','.cfg','.ini','.local','.mcmeta','.txt' -and
      $relative -notmatch '^config/(jei/world/|fzzy_config/keybinds\.toml$|jamlib/known_suspicious_jars\.txt$|embeddium-fingerprint\.json$|xaeropatreon\.txt$|NoChatReports/NCR-ServerPreferences\.json$|etf_warnings\.json$)' -and
      $_.Name -ne 'README.txt'
    }
  }
}
if (Test-Path -LiteralPath "$game\legends\ability-hud.json" -PathType Leaf) {
  $files += Get-Item -LiteralPath "$game\legends\ability-hud.json"
}
New-Item -ItemType Directory -Path $dest | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bundle = [IO.Compression.ZipFile]::Open("$dest\settings.zip",'Create')
try {
$entries = foreach ($file in $files) {
  $path = $file.FullName.Substring($game.Length+1).Replace('\','/')
  $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
  $asset = "$dest\$hash.bin"
  if ($path.StartsWith('mods/')) {
    if (!(Test-Path -LiteralPath $asset)) { Copy-Item -LiteralPath $file.FullName -Destination $asset }
  } else {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($bundle,$file.FullName,$path)
  }
  [ordered]@{ Path=$path; Hash=$hash; Size=$file.Length }
}
} finally { $bundle.Dispose() }
$bundleHash = (Get-FileHash -LiteralPath "$dest\settings.zip").Hash.ToLowerInvariant()
@{ Version=$Version; SettingsHash=$bundleHash; Files=@($entries) } | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 "$dest\pack.json"
Copy-Item -LiteralPath "$PSScriptRoot\bin\NetanyahuCraft.exe","$PSScriptRoot\bin\updater.json" -Destination $dest
$info = Get-Content -Raw -LiteralPath "$dest\updater.json" | ConvertFrom-Json
if ($info.Sha256 -ne (Get-FileHash -LiteralPath "$dest\NetanyahuCraft.exe").Hash) { throw 'Rebuild the updater before packaging.' }
Write-Output "Prepared $($files.Count) files in $dest"
if ($Draft) {
  gh release create $Version --repo alexx2k/NetanyahuCraft --draft --title "NetanyahuCraft $Version" --notes "Minecraft 1.20.1 / Forge 47.4.32"
  if ($LASTEXITCODE) { throw 'Draft creation failed' }
  Push-Location $dest
  try {
    $assets = @(Get-ChildItem -File -Name)
    for ($i=0; $i -lt $assets.Count; $i+=20) {
      $batch = $assets[$i..([Math]::Min($assets.Count-1,$i+19))]
      gh release upload $Version --repo alexx2k/NetanyahuCraft @batch
      if ($LASTEXITCODE) { throw 'Incomplete draft. Do not publish.' }
    }
  } finally { Pop-Location }
}
