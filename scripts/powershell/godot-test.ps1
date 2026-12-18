# Godot headless integration test gate for Windows.

. (Join-Path $PSScriptRoot 'common.ps1')

$root = Get-OrigoRoot
$project = Join-Path $root 'Origo.GodotAdapter.Integration.Tests'

function Invoke-OrigoDemoAcceptanceSmoke {
    param([Parameter(Mandatory = $true)][string]$GodotBinary)
    $demoRoot = Join-Path $root 'samples/EvolutionDemo/Origo.EvolutionDemo'
    $demoProject = Join-Path $demoRoot 'Origo.EvolutionDemo.csproj'
    Write-Host 'Building Evolution Demo for the headless acceptance smoke...'
    Invoke-OrigoDotnet -Arguments @('build', $demoProject, '--configuration', 'Debug', '--nologo', '--verbosity', 'quiet')
    $smokeHome = Join-Path ([System.IO.Path]::GetTempPath()) ('origo-demo-smoke-' + [guid]::NewGuid().ToString('N'))
    $continueHome = Join-Path ([System.IO.Path]::GetTempPath()) ('origo-demo-continue-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $smokeHome 'AppData/Roaming'), (Join-Path $smokeHome 'AppData/Local'), (Join-Path $continueHome 'AppData/Roaming'), (Join-Path $continueHome 'AppData/Local') | Out-Null
    $environmentNames = @(
        'APPDATA',
        'LOCALAPPDATA',
        'HOME',
        'ORIGO_DEMO_SMOKE',
        'ORIGO_DEMO_SMOKE_SECONDS',
        'ORIGO_DEMO_SMOKE_FAST_FORWARD',
        'ORIGO_DEMO_SMOKE_CHECKPOINT_INTERVAL',
        'ORIGO_DEMO_SMOKE_SAVE_SLOT',
        'ORIGO_DEMO_CAMPAIGN_AUTOPLAY'
    )
    $previous = @{}
    foreach ($name in $environmentNames) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    try {
        $env:APPDATA = Join-Path $smokeHome 'AppData/Roaming'
        $env:LOCALAPPDATA = Join-Path $smokeHome 'AppData/Local'
        $env:HOME = $smokeHome
        $env:ORIGO_DEMO_SMOKE = '1'
        $env:ORIGO_DEMO_SMOKE_SECONDS = '2'
        $env:ORIGO_DEMO_SMOKE_FAST_FORWARD = '150'
        $env:ORIGO_DEMO_SMOKE_CHECKPOINT_INTERVAL = '60'
        $env:ORIGO_DEMO_SMOKE_SAVE_SLOT = 'ci_smoke'
        $env:ORIGO_DEMO_CAMPAIGN_AUTOPLAY = '1'
        $smoke = Invoke-OrigoNative -FilePath $GodotBinary -Arguments @(
            '--headless', '--path', $demoRoot, '--quit-after', '60000'
        ) -WorkingDirectory $root -AllowFailure -TimeoutSeconds 300
        if ($smoke.ExitCode -ne 0) {
            Write-Host $smoke.Output
            throw ('Evolution Demo acceptance smoke failed with exit code ' + $smoke.ExitCode + '.')
        }
        if ($smoke.Output -notmatch 'DEMO_BENCHMARK_OK') {
            Write-Host $smoke.Output
            throw 'Evolution Demo acceptance smoke did not report DEMO_BENCHMARK_OK.'
        }
        if ($smoke.Output -notmatch 'DEMO_CAMERA_OK') {
            Write-Host $smoke.Output
            throw 'Evolution Demo acceptance smoke did not report DEMO_CAMERA_OK.'
        }
        if ($smoke.Output -notmatch 'DEMO_ITERATE_CHECKPOINTS count=2(\s|$)') {
            Write-Host $smoke.Output
            throw 'Evolution Demo acceptance smoke did not produce the two expected checkpoints.'
        }

        # The Continue path needs a fresh user-data home: with a benchmark save
        # slot the runner takes the benchmark branch and skips Continue, and a
        # reused home would leave the benchmark saves visible to the policy.
        $env:APPDATA = Join-Path $continueHome 'AppData/Roaming'
        $env:LOCALAPPDATA = Join-Path $continueHome 'AppData/Local'
        $env:HOME = $continueHome
        $env:ORIGO_DEMO_SMOKE_SAVE_SLOT = ''
        $continueSmoke = Invoke-OrigoNative -FilePath $GodotBinary -Arguments @(
            '--headless', '--path', $demoRoot, '--quit-after', '60000'
        ) -WorkingDirectory $root -AllowFailure -TimeoutSeconds 300
        if ($continueSmoke.ExitCode -ne 0) {
            Write-Host $continueSmoke.Output
            throw ('Evolution Demo continue smoke failed with exit code ' + $continueSmoke.ExitCode + '.')
        }
        if ($continueSmoke.Output -notmatch 'DEMO_SMOKE_OK') {
            Write-Host $continueSmoke.Output
            throw 'Evolution Demo continue smoke did not report DEMO_SMOKE_OK.'
        }
        if ($continueSmoke.Output -notmatch 'DEMO_CONTINUE_OK') {
            Write-Host $continueSmoke.Output
            throw 'Evolution Demo continue smoke did not report DEMO_CONTINUE_OK.'
        }
        if ($continueSmoke.Output -notmatch 'DEMO_ITERATE_CHECKPOINTS count=2(\s|$)') {
            Write-Host $continueSmoke.Output
            throw 'Evolution Demo continue smoke did not produce the two expected checkpoints.'
        }
    }
    finally {
        foreach ($name in $environmentNames) {
            $value = $previous[$name]
            if ($null -eq $value) {
                Remove-Item -LiteralPath ('Env:' + $name) -ErrorAction SilentlyContinue
            }
            else {
                Set-Item -LiteralPath ('Env:' + $name) -Value $value
            }
        }
        Remove-OrigoPath $smokeHome
        Remove-OrigoPath $continueHome
    }
}
$adapterSdk = Get-OrigoGodotSdkVersion
$integrationSdk = Get-OrigoGodotSdkVersion -ProjectPath (Join-Path $project 'Origo.GodotAdapter.Integration.Tests.csproj')
if ($adapterSdk -ne $integrationSdk) {
    throw ('Godot.NET.Sdk pin mismatch: adapter=' + $adapterSdk + ' integration=' + $integrationSdk + '. Update both projects in the same change.')
}
$godot = Get-OrigoGodotBinary
Set-OrigoGodotUserData

Write-Host ('Using Godot binary: ' + $godot)
Write-Host 'Cleaning Godot build caches...'
Remove-OrigoPath (Join-Path $root 'Origo.GodotAdapter\.godot')
Remove-OrigoPath (Join-Path $project '.godot')

Write-Host 'Building integration test project...'
Invoke-OrigoDotnet -Arguments @('build', (Join-Path $project 'Origo.GodotAdapter.Integration.Tests.csproj'), '--verbosity', 'quiet')

$result = Invoke-OrigoNative -FilePath $godot -Arguments @('--headless', '--path', $project) -WorkingDirectory $root -AllowFailure
$output = $result.Output
$match = [regex]::Match($output, 'INTEGRATION_TEST_RESULTS:\s+([0-9]+)\s+total')
$total = 0
if ($match.Success) {
    $total = [int]$match.Groups[1].Value
}

if ($total -le 0) {
    Write-Host $output
    throw 'Integration tests failed: no positive INTEGRATION_TEST_RESULTS count was produced.'
}
if ($output -match 'ObjectDB instances were leaked') {
    Write-Host $output
    throw 'Integration tests failed: Godot reported leaked ObjectDB instances.'
}
if ($result.ExitCode -ne 0) {
    Write-Host $output
    throw ('Integration tests failed with exit code ' + $result.ExitCode + ' (total: ' + $total + ').')
}

Write-Host ('All ' + $total + ' integration tests passed.')

Invoke-OrigoDemoAcceptanceSmoke -GodotBinary $godot
Write-Host 'Evolution Demo acceptance smoke passed.'

$match3Root = Join-Path $root 'samples/Match3Demo/Origo.Match3Demo'
$match3Project = Join-Path $match3Root 'Origo.Match3Demo.csproj'
$match3Home = Join-Path ([System.IO.Path]::GetTempPath()) ('origo-match3-smoke-' + [System.Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $match3Home -Force | Out-Null
$prevMatch3Smoke = $env:ORIGO_MATCH3_SMOKE
$prevMatch3Home = $env:HOME
$prevMatch3AppData = $env:APPDATA
$prevMatch3LocalAppData = $env:LOCALAPPDATA
try {
    Write-Host 'Building Match-3 Demo for headless smoke...'
    Invoke-OrigoDotnet -Arguments @('build', $match3Project, '--configuration', 'Debug', '--nologo', '--verbosity', 'quiet')
    $env:ORIGO_MATCH3_SMOKE = '1'
    $env:HOME = $match3Home
    $env:APPDATA = Join-Path $match3Home 'AppData/Roaming'
    $env:LOCALAPPDATA = Join-Path $match3Home 'AppData/Local'
    $match3Result = Invoke-OrigoNative -FilePath $godot -Arguments @('--headless', '--path', $match3Root, '--quit-after', '800') -WorkingDirectory $root -AllowFailure
    Write-Host $match3Result.Output
    if ($match3Result.ExitCode -ne 0) {
        throw ('Match-3 Demo smoke failed with exit code ' + $match3Result.ExitCode + '.')
    }
    if ($match3Result.Output -notmatch 'MATCH3_SMOKE_OK') {
        throw 'Match-3 Demo smoke failed: missing MATCH3_SMOKE_OK marker.'
    }
    if ($match3Result.Output -match 'ObjectDB instances were leaked') {
        throw 'Match-3 Demo smoke failed: Godot reported leaked ObjectDB instances.'
    }
}
finally {
    if ($null -eq $prevMatch3Smoke) { Remove-Item -LiteralPath 'Env:ORIGO_MATCH3_SMOKE' -ErrorAction SilentlyContinue } else { $env:ORIGO_MATCH3_SMOKE = $prevMatch3Smoke }
    if ($null -eq $prevMatch3Home) { Remove-Item -LiteralPath 'Env:HOME' -ErrorAction SilentlyContinue } else { $env:HOME = $prevMatch3Home }
    if ($null -eq $prevMatch3AppData) { Remove-Item -LiteralPath 'Env:APPDATA' -ErrorAction SilentlyContinue } else { $env:APPDATA = $prevMatch3AppData }
    if ($null -eq $prevMatch3LocalAppData) { Remove-Item -LiteralPath 'Env:LOCALAPPDATA' -ErrorAction SilentlyContinue } else { $env:LOCALAPPDATA = $prevMatch3LocalAppData }
    Remove-OrigoPath $match3Home
}
Write-Host 'Match-3 Demo acceptance smoke passed.'
