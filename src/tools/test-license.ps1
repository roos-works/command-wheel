# Test de licentievraag met de echte vensters: weigeren mag er nooit toe leiden dat het programma zonder akkoord start.
# Werkt in een tijdelijke map en testregistersleutel; de echte installatie en instellingen blijven ongemoeid.
# Er verschijnen kort echte vensters: niet klikken of typen. Exitcode 0 = geslaagd.
param([string]$Exe = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'app\Roos Works Command Wheel.exe'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$root = Join-Path ([IO.Path]::GetTempPath()) "rcw-licentie-$(Get-Random)"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RoosWorksCommandWheel-Test'
$installed = "$root\Programs\Roos Works Command Wheel\Roos Works Command Wheel.exe"
$new = "$root\download\Roos-Works-Command-Wheel-nieuw.exe"
$script:failed = 0
function Test-That($what, $ok) { "$(if ($ok) { 'OK  ' } else { 'FOUT' })  $what"; if (-not $ok) { $script:failed++ } }
function Get-Ours { Get-Process | Where-Object { try { $_.Path -and $_.Path.StartsWith($root, 'OrdinalIgnoreCase') } catch { $false } } }
$A = [System.Windows.Automation.AutomationElement]
function Find-Named($from, $scope, $name) {
    $from.FindFirst($scope, [System.Windows.Automation.PropertyCondition]::new($A::NameProperty, $name))
}
# Wacht op de licentievraag, op gestart.txt of tot alles is afgesloten. Klikt zo nodig op een knop.
function Wait-Outcome($button) {
    $end = (Get-Date).AddSeconds(25); $idle = 0
    while ((Get-Date) -lt $end) {
        if (Test-Path "$root\gestart.txt") { return 'gestart' }
        $ours = @(Get-Ours)
        foreach ($p in $ours) {
            $p.Refresh()
            if ($p.MainWindowTitle -notmatch 'Licentie|Licence|License') { continue }
            $w = $A::FromHandle($p.MainWindowHandle)
            $b = $button | ForEach-Object { Find-Named $w 'Descendants' $_ } | Select-Object -First 1
            if (-not $b) { continue }
            $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $gone = (Get-Date).AddSeconds(10)
            while ((Get-Date) -lt $gone -and (Get-Process -Id $p.Id -ErrorAction SilentlyContinue) -and -not (Test-Path "$root\gestart.txt")) { Start-Sleep -Milliseconds 150 }
            return 'gevraagd'
        }
        if ($ours.Count) { $idle = 0 } elseif (++$idle -gt 12) { return 'gestopt' }
        Start-Sleep -Milliseconds 150
    }
    'geen reactie'
}
function Start-Case($path, $button, $arguments) {
    Remove-Item "$root\gestart.txt" -ErrorAction SilentlyContinue
    $p = @{ FilePath = $path }; if ($arguments) { $p.ArgumentList = $arguments }
    Start-Process @p
    Wait-Outcome $button
}
# De app volgt hier de taal van Windows: Nederlands of Engels.
$no = 'Niet akkoord', 'Decline'; $yes = 'Ik ga akkoord', 'I accept'
$before = $env:COMMANDWIEL_TEST_ROOT
try {
    New-Item -ItemType Directory -Force "$root\download", (Split-Path $installed) | Out-Null
    Copy-Item $Exe $new
    $env:COMMANDWIEL_TEST_ROOT = $root
    $license = "$root\Config\license.json"

    'Nieuwe installatie'
    foreach ($i in 1..3) {
        Test-That "Start ${i}: licentie wordt gevraagd" ((Start-Case $new $no) -eq 'gevraagd')
        Test-That "Start ${i}: na weigeren niet gestart en geen akkoord bewaard" (-not (Test-Path "$root\gestart.txt") -and -not (Test-Path $license))
    }

    'Bijwerken vanaf een versie zonder licentievraag (1.12.0)'
    # Stand-in voor de oude exe: een programma dat meteen weer stopt.
    Copy-Item "$env:windir\System32\whoami.exe" $installed
    New-Item $key -Force | Out-Null; Set-ItemProperty $key DisplayVersion '1.12.0'
    Test-That 'Bij het bijwerken wordt de licentie gevraagd' ((Start-Case $new $no '--apply-update') -eq 'gevraagd')
    Start-Sleep 1
    Test-That 'Na weigeren niet gestart' (-not (Test-Path "$root\gestart.txt"))
    $same = (Get-FileHash $installed).Hash -eq (Get-FileHash $Exe).Hash
    Test-That 'De oude versie zonder licentievraag is vervangen' $same
    if ($same) {
        foreach ($i in 1..2) { Test-That "Opnieuw starten ${i}: licentie wordt weer gevraagd" ((Start-Case $installed $no) -eq 'gevraagd' -and -not (Test-Path "$root\gestart.txt")) }
        [void](Start-Case $installed $yes); Start-Sleep 1
        Test-That 'Na akkoord start het programma' ((Test-Path "$root\gestart.txt") -and (Test-Path $license))
        Test-That 'Daarna wordt niet meer gevraagd' ((Start-Case $installed $no) -eq 'gestart')

        'Eenmalig opnieuw akkoord (bewaard akkoord van 1.14.1 of ouder)'
        $old = Get-Content $license -Raw | ConvertFrom-Json; $old.PSObject.Properties.Remove('round')
        $old | ConvertTo-Json | Set-Content $license
        foreach ($i in 1..2) { Test-That "Start ${i}: licentie wordt opnieuw gevraagd" ((Start-Case $installed $no) -eq 'gevraagd' -and -not (Test-Path "$root\gestart.txt")) }
        [void](Start-Case $installed $yes); Start-Sleep 1
        Test-That 'Na akkoord start het programma en wordt niet meer gevraagd' ((Start-Case $installed $no) -eq 'gestart')
    }
}
finally {
    Get-Ours | Stop-Process -Force -Confirm:$false
    $env:COMMANDWIEL_TEST_ROOT = $before
    Remove-Item $key -Recurse -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}
if ($script:failed) { "$($script:failed) FOUT"; exit 1 }
'Alles goed'; exit 0