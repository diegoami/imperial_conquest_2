# Run from any directory. See README.md for setup and examples.
[CmdletBinding()]
param(
    [Parameter(Position=0)]
    [ValidateSet('play','build','watch','verify','help')]
    [string]$Action = 'play',
    [Parameter(Position=1)]
    [string]$Nation = 'macedonia',
    [string]$Godot = $env:GODOT_EXE
)

$ErrorActionPreference = 'Stop'
function Invoke-Step([string]$Program, [string[]]$Arguments) {
    Write-Host "> $Program $Arguments"
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE" }
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $catalog = Get-Content -Raw 'web/IC2.Web/wwwroot/data/strategist-demos.json' | ConvertFrom-Json
    $research = Get-Content -Raw 'web/IC2.Web/wwwroot/data/strategist-research.json' | ConvertFrom-Json
    $campaignKeys = @($catalog.nation) + @($research.campaigns | ForEach-Object { $_.key })
    $choices = $campaignKeys -join ', '
    if ($Action -eq 'help') {
        Write-Host 'desktop.cmd [play | build | watch [nation] | verify [nation]] [-Godot path]'
        Write-Host "Showcases (default macedonia): $choices"
        return
    }
    if ($Action -in 'watch','verify') {
        $Nation = $Nation.ToLowerInvariant()
        if ($Nation -notin $campaignKeys) { throw "Unknown showcase. Choose $choices" }
    }
    if ($Action -ne 'build') {
        if (!$Godot) {
            foreach ($name in 'Godot_v4.7.2-stable_mono_win64_console.exe','godot.cmd','godot') {
                $found = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue
                if ($found) { $Godot = $found.Source; break }
            }
        }
        if (!$Godot -or !(Get-Command $Godot -CommandType Application -ErrorAction SilentlyContinue)) {
            throw 'Set GODOT_EXE or pass -Godot with the full path to the Godot 4.7.2 .NET console executable.'
        }
    }
    if ((Test-Path .git) -and (Get-Command git -ErrorAction SilentlyContinue)) {
        git log -1 --oneline
    }
    Invoke-Step dotnet @('build','IC2.sln')
    Invoke-Step dotnet @('build','godot/IC2.MapViewer.csproj')
    if ($Action -eq 'build') { return }
    Invoke-Step $Godot @('--headless','--path','godot','--import')
    switch ($Action) {
        play { Invoke-Step $Godot @('--path','godot') }
        watch { Invoke-Step $Godot @('--path','godot','--',"--observe-demo=$Nation") }
        verify {
            $matched = $false
            Invoke-Step $Godot @('--headless','--path','godot','--',"--observe-demo=$Nation",'--observe-verify') |
                ForEach-Object {
                    if ($_ -match '\bverified=True\b') { $matched = $true }
                    Write-Output $_
                }
            if (!$matched) { throw "No verified result for $Nation." }
        }
    }
}
finally { Pop-Location }
