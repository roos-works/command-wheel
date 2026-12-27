# Zet de gebouwde versie klaar in de map 'updates' en werkt de downloadlink in README.md bij.
# Dit script verstuurt niets: pas na een commit en push naar main zien gebruikers de update.
# Werkt alleen als BaseUrl in src\Updater.cs naar die map op GitHub wijst.
#
# Voorbeeld: .\publish-update.ps1 -Notes 'Nieuwe functie A', 'Fout B opgelost'
param(
    [Parameter(Mandatory)][string[]]$Notes,
    [string]$Out = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'updates'),
    [string]$Repo = 'roos-works/command-wheel'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$exe = Join-Path $root 'app\Roos Works Command Wheel.exe'
[xml]$proj = Get-Content (Join-Path $root 'src\RoosWorksCommandWheel.csproj') -Raw
$version = @($proj.Project.PropertyGroup.Version | Where-Object { $_ })[0]

$v = [version](Get-Item $exe).VersionInfo.FileVersion
if ("$($v.Major).$($v.Minor).$($v.Build)" -ne $version) { throw "De exe is versie $v, het project is $version. Bouw eerst opnieuw." }
$changelog = Join-Path $root 'CHANGELOG.md'
$short = $version -replace '\.0$'   # 1.13.0 heet in de changelog 1.13
if (-not (Select-String $changelog -Pattern "^## $([regex]::Escape($short)) " -Quiet)) { throw "Versie $short staat nog niet in CHANGELOG.md." }
$base = "https://raw.githubusercontent.com/$Repo/main/updates/"
if (-not (Select-String (Join-Path $root 'src\Updater.cs') -Pattern "BaseUrl = `"$base`";" -SimpleMatch -Quiet)) {
    throw "BaseUrl in src\Updater.cs is niet $base"
}
$readme = Join-Path $root 'README.md'
$marker = '<!-- download -->'
if (-not (Test-Path $readme)) { throw "$readme ontbreekt." }
$lines = [IO.File]::ReadAllLines($readme)
$at = [array]::IndexOf($lines, $marker)
if ($at -lt 0 -or $at + 1 -ge $lines.Count) { throw "De regel '$marker' met daaronder de downloadlink ontbreekt in README.md." }

# Alleen de nieuwste exe blijft staan; oudere staan nog in de geschiedenis van Git.
$name = "Roos-Works-Command-Wheel-$version.exe"
New-Item -ItemType Directory -Force $Out | Out-Null
Get-ChildItem $Out -Filter 'Roos-Works-Command-Wheel-*.exe' | Where-Object Name -ne $name | Remove-Item
Copy-Item $exe (Join-Path $Out $name) -Force
$lines[$at + 1] = "**[Download Roos Works Command Wheel $version](https://github.com/$Repo/raw/main/updates/$name)**"
[IO.File]::WriteAllText($readme, ($lines -join "`n") + "`n")
$json = [ordered]@{
    version = $version
    file    = $name
    sha256  = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    notes   = $Notes
} | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $Out 'version.json'), $json + "`n")
"Klaargezet: $name in $Out (nog niet gepubliceerd)"
