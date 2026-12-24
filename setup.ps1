# Run from a Windows x64 checkout. No administrator privileges required.
[CmdletBinding()]
param([switch]$Offline, [switch]$BackendOnly)
$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT' -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Use an x64 PowerShell session on Windows x64.'
}
if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK (winget install --id Microsoft.DotNet.SDK.10 -e) and reopen PowerShell.'
}
if (!(Get-Command nvidia-smi -ErrorAction SilentlyContinue)) {
    throw 'Install an NVIDIA driver supporting CUDA 13.5. See README.md.'
}
Push-Location $PSScriptRoot
try {
    $prepare = @('run', '--project', 'VoiceInput.Cli/VoiceInput.Cli.csproj')
    if ($Offline) { $prepare += '--no-restore' }
    $prepare += @('--', 'setup')
    if ($Offline) { $prepare += '--offline' }
    & dotnet @prepare
    if ($LASTEXITCODE) { throw 'Backend setup failed. See VoiceGateway/Windows/README.md for manual downloads.' }
    if (!$BackendOnly) {
        $build = @('build', 'VoiceInput/VoiceInput.csproj', '-c', 'Debug', '-p:Platform=x64')
        if ($Offline) { $build += '--no-restore' }
        & dotnet @build
        if ($LASTEXITCODE) { throw 'Client build failed. See VoiceInput/README.md.' }
        Write-Host 'Launch with: dotnet run --project VoiceInput/VoiceInput.csproj -c Debug -p:Platform=x64 --no-build --no-launch-profile'
    }
}
finally {
    Pop-Location
}
