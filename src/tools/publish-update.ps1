# Zet de gebouwde versie klaar in de map 'updates' en werkt de downloadlink in README.md bij.
# Dit script verstuurt niets: pas na een commit en push naar main zien gebruikers de update.
# Werkt alleen als BaseUrl in src\Updater.cs naar die map op GitHub wijst.
#
# De punten in de updatemelding komen uit CHANGELOG.md (Nederlands) en src\talen\changelog.<taal>.md.
param(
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
$short = $version -replace '\.0$'   # 1.13.0 heet in de changelog 1.13
function Get-ReleaseNotes($file) {
    $on = $false
    $found = foreach ($line in [IO.File]::ReadAllLines($file)) {
        if ($line.StartsWith('## ')) { $on = $line.StartsWith("## $short ") }
        elseif ($on -and $line.StartsWith('- ')) { $line.Substring(2).Replace('**', '') }
    }
    if (-not $found) { throw "Versie $short staat nog niet in $file." }
    , @($found)
}
$notes = Get-ReleaseNotes (Join-Path $root 'CHANGELOG.md')
$translated = [ordered]@{}
foreach ($file in Get-ChildItem (Join-Path $root 'src\talen') -Filter '*.json') {
    $translated[$file.BaseName] = Get-ReleaseNotes (Join-Path $file.DirectoryName "changelog.$($file.BaseName).md")
    if ($translated[$file.BaseName].Count -ne $notes.Count) { throw "changelog.$($file.BaseName).md heeft een ander aantal punten dan CHANGELOG.md." }
}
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

# De nieuwste en de vorige exe blijven staan; oudere staan nog in de geschiedenis van Git. De vorige is nodig omdat de website en
# de app nog even het oude version.json kunnen hebben: hun download zou anders niet bestaan.
$name = "Roos-Works-Command-Wheel-$version.exe"
New-Item -ItemType Directory -Force $Out | Out-Null
Get-ChildItem $Out -Filter 'Roos-Works-Command-Wheel-*.exe' | Where-Object Name -ne $name |
    Sort-Object { [version]($_.BaseName -replace '^.*-') } -Descending | Select-Object -Skip 1 | Remove-Item
Copy-Item $exe (Join-Path $Out $name) -Force
$lines[$at + 1] = "**[Download Roos Works Command Wheel $version](https://github.com/$Repo/raw/main/updates/$name)**"
[IO.File]::WriteAllText($readme, ($lines -join "`n") + "`n")
$json = [ordered]@{
    version = $version
    file    = $name
    sha256  = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    notes   = $notes   # Nederlands; versies tot en met 1.19.0 lezen alleen dit
    notesByLanguage = $translated
} | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $Out 'version.json'), $json + "`n")
"Klaargezet: $name in $Out (nog niet gepubliceerd)"
