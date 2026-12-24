# Run from a Windows x64 checkout. No administrator privileges required.
[CmdletBinding()]
param([switch]$Offline, [switch]$BackendOnly)
$ErrorActionPreference = 'Stop'

if ($env:OS -ne 'Windows_NT' -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Use an x64 PowerShell session on Windows x64.'
}
if (!(Get-Command uv -ErrorAction SilentlyContinue)) {
    throw 'Install uv (winget install --id astral-sh.uv -e) and reopen PowerShell.'
}
if (!$BackendOnly -and !(Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK (winget install --id Microsoft.DotNet.SDK.10 -e) and reopen PowerShell.'
}
if (!(Get-Command nvidia-smi -ErrorAction SilentlyContinue)) {
    throw 'Install an NVIDIA driver supporting CUDA 13.5. See README.md.'
}
Push-Location $PSScriptRoot
try {
    $backend = 'VoiceGateway/Windows'
    $sync = @('sync', '--project', $backend, '--locked', '--python', '3.12')
    $prepare = @('-B', "$backend/prepare.py")
    if ($Offline) {
        $sync += '--offline'
        $prepare += '--offline'
    }
    & uv @sync
    if ($LASTEXITCODE) { throw 'Python environment setup failed. See VoiceGateway/Windows/README.md.' }
    & "$backend/.venv/Scripts/python.exe" @prepare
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
