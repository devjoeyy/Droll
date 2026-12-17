param(
    [string]$InstallFolder = 'C:\Program Files\Droll',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$projects = 'Droll.Client', 'Droll.Server'
$programs = 'droll.exe', 'droll-server.exe'
$buildFolder = Join-Path $PSScriptRoot 'publish\windows'

function Build-Programs {
    foreach ($project in $projects) {
        Write-Host "Building $project ..."
        dotnet publish (Join-Path $PSScriptRoot $project) -p:PublishProfile=Windows --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw "$project could not be built." }
    }
}

function Assert-NotRunning {
    $installed = $programs | ForEach-Object { Join-Path $InstallFolder $_ }
    $running = Get-Process | Where-Object { $installed -contains $_.Path }
    if ($running) { throw "Close $($running.ProcessName -join ' and ') first, then run this again with -SkipBuild." }
}

function Copy-Programs {
    New-Item -ItemType Directory -Force -Path $InstallFolder | Out-Null
    foreach ($program in $programs) { Copy-Item (Join-Path $buildFolder $program) $InstallFolder -Force }
}

function Copy-ProgramsAsAdministrator {
    Write-Host 'Windows asks for permission to write to the install folder.'
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -SkipBuild -InstallFolder `"$InstallFolder`""
    $copying = Start-Process powershell.exe $arguments -Verb RunAs -WindowStyle Hidden -Wait -PassThru
    if ($copying.ExitCode -ne 0) { throw "The programs could not be copied to $InstallFolder." }
}

function Test-Administrator {
    $user = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not $SkipBuild) { Build-Programs }
Assert-NotRunning
try {
    Copy-Programs
}
catch [UnauthorizedAccessException] {
    if (Test-Administrator) { throw }
    Copy-ProgramsAsAdministrator
}

Write-Host "Installed in ${InstallFolder}:"
foreach ($program in $programs) { Write-Host "  $program" }
