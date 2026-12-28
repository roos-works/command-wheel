# Test met de echte vensters dat er pas gebruiksberichten gaan nadat de gebruiker akkoord is, en daarna één per start.
# Heeft een ontwikkelversie nodig: dotnet publish -c Debug -o <map>. De berichten gaan naar een ontvanger op deze pc.
# Werkt in een tijdelijke map; de echte installatie blijft ongemoeid. Er verschijnen kort vensters: niet klikken of typen. Exitcode 0 = geslaagd.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$root = Join-Path ([IO.Path]::GetTempPath()) "rcw-berichten-$(Get-Random)"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RoosWorksCommandWheel-Test'
# Alsof hij geïnstalleerd is: dan komt er geen installatievenster tussen.
$installed = "$root\Programs\Roos Works Command Wheel\Roos Works Command Wheel.exe"
$license = "$root\Config\license.json"
$url = "http://localhost:$(Get-Random -Minimum 20000 -Maximum 60000)/"
$script:failed = 0; $got = [Collections.ArrayList]::Synchronized((New-Object Collections.ArrayList))
function Test-That($what, $ok) { "$(if ($ok) { 'OK  ' } else { 'FOUT' })  $what"; if (-not $ok) { $script:failed++ } }
$A = [System.Windows.Automation.AutomationElement]
# Start de app, klikt zo nodig op een knop en wacht tot hij weer gestopt is. Geeft terug of er om akkoord is gevraagd.
function Invoke-App($button) {
    $asked = $false
    $p = Start-Process $installed -PassThru
    $end = (Get-Date).AddSeconds(25)
    while (-not $p.HasExited -and (Get-Date) -lt $end) {
        $p.Refresh()
        if (-not $asked -and $p.MainWindowTitle -match 'Licentie|Licence|License') {
            $script:before = $got.Count
            $w = $A::FromHandle($p.MainWindowHandle)
            foreach ($name in $button) {
                $b = $w.FindFirst('Descendants', [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, $name))
                if ($b) { $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); $asked = $true; break }
            }
        }
        Start-Sleep -Milliseconds 150
    }
    if (-not $p.HasExited) { $p.Kill(); throw 'De app stopte niet.' }
    $asked
}
$no = 'Niet akkoord', 'Decline'; $yes = 'Ik ga akkoord', 'I accept'
$old = $env:COMMANDWIEL_TEST_ROOT, $env:COMMANDWIEL_TEST_REPORT_URL
$listener = New-Object Net.HttpListener; $listener.Prefixes.Add($url); $listener.Start()
$shell = [PowerShell]::Create().AddScript({
    param($listener, $got)
    while ($listener.IsListening) {
        try { $c = $listener.GetContext() } catch { return }
        $r = New-Object IO.StreamReader($c.Request.InputStream); [void]$got.Add("$($c.Request.Url.AbsolutePath) $($r.ReadToEnd())")
        $c.Response.StatusCode = 204; $c.Response.Close()
    }
}).AddArgument($listener).AddArgument($got)
[void]$shell.BeginInvoke()
try {
    New-Item -ItemType Directory -Force (Split-Path $installed) | Out-Null
    Copy-Item $Exe $installed
    New-Item $key -Force | Out-Null; Set-ItemProperty $key DisplayVersion ((Get-Item $Exe).VersionInfo.FileVersion)
    $env:COMMANDWIEL_TEST_ROOT = $root; $env:COMMANDWIEL_TEST_REPORT_URL = $url

    Test-That 'Eerste start: er wordt om akkoord gevraagd' (Invoke-App $no)
    Test-That 'Na weigeren is er niets verstuurd en geen nummer gemaakt' ($got.Count -eq 0 -and -not (Test-Path "$root\Config\installation.json"))
    Test-That 'Opnieuw starten: weer gevraagd' (Invoke-App $yes)
    Test-That 'Voor het akkoord niets verstuurd, erna meteen één bericht' ($script:before -eq 0 -and $got.Count -eq 1)
    Test-That 'Volgende start: niet gevraagd, wel één bericht' (-not (Invoke-App $no) -and $got.Count -eq 2)
    Test-That 'Beide berichten hebben hetzelfde nummer' ($got[0] -eq $got[1] -and $got[0] -match '^/v1/checkin ')

    # Akkoord uit een versie zonder gebruiksberichten
    $s = Get-Content $license -Raw | ConvertFrom-Json; $s.PSObject.Properties.Remove('reportingSha256'); $s | ConvertTo-Json | Set-Content $license
    Test-That 'Bijgewerkt vanaf een versie zonder berichten: uitleg wordt eerst getoond' (Invoke-App $no)
    Test-That 'Na weigeren is er niets verstuurd' ($got.Count -eq 2)
    Test-That 'Na akkoord wel' ((Invoke-App $yes) -and $script:before -eq 2 -and $got.Count -eq 3)
}
finally {
    $env:COMMANDWIEL_TEST_ROOT, $env:COMMANDWIEL_TEST_REPORT_URL = $old
    $listener.Stop(); $shell.Dispose()
    Remove-Item $key -Recurse -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}
if ($script:failed) { "$($script:failed) FOUT"; exit 1 }
'Alles goed'; exit 0
