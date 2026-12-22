$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /out:bin\NetanyahuCraft.exe Updater.cs
if ($LASTEXITCODE) { throw 'Build failed' }
$exe = (Resolve-Path bin\NetanyahuCraft.exe).Path
@{
  Version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString()
  Sha256 = (Get-FileHash -LiteralPath $exe).Hash
} | ConvertTo-Json | Set-Content -Encoding ASCII bin\updater.json
