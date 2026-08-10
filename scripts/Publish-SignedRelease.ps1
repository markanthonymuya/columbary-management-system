[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9A-Fa-f]{40}$')]
    [string]$CertificateThumbprint,

    [ValidateSet('CurrentUser', 'LocalMachine')]
    [string]$CertificateStore = 'CurrentUser',

    [string]$TimestampUrl = 'http://timestamp.digicert.com',

    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$project = Join-Path $workspace 'src\Columbary.Desktop\Columbary.Desktop.csproj'
$releaseId = Get-Date -Format 'yyyyMMdd-HHmmss'
$releaseRoot = Join-Path $workspace "outputs\signed-$releaseId"
$publishPath = Join-Path $releaseRoot 'app'
$archivePath = Join-Path $workspace "outputs\Columbary_Management_System_Signed_$releaseId.zip"

$certificatePath = "Cert:\$CertificateStore\My\$CertificateThumbprint"
if (-not (Test-Path -LiteralPath $certificatePath)) {
    throw "The signing certificate was not found at $certificatePath."
}
$certificate = Get-Item -LiteralPath $certificatePath
if (-not $certificate.HasPrivateKey) {
    throw 'The selected certificate does not have an accessible private key.'
}
if ($certificate.NotAfter -le (Get-Date)) {
    throw "The signing certificate expired on $($certificate.NotAfter)."
}

$signTool = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter signtool.exe |
    Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if ($null -eq $signTool) {
    throw 'SignTool.exe was not found. Install the Windows 11 SDK.'
}

New-Item -ItemType Directory -Path $publishPath -Force | Out-Null
dotnet publish $project -c $Configuration --no-restore -o $publishPath
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

$publisherFiles = @(
    'Columbary Management System.exe',
    'Columbary Management System.dll',
    'Columbary.Application.dll',
    'Columbary.Domain.dll',
    'Columbary.Infrastructure.dll'
) | ForEach-Object { Join-Path $publishPath $_ }

foreach ($file in $publisherFiles) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Required release file is missing: $file" }
    $arguments = @(
        'sign', '/sha1', $CertificateThumbprint, '/fd', 'SHA256',
        '/tr', $TimestampUrl, '/td', 'SHA256', '/d', 'Columbary Management System'
    )
    if ($CertificateStore -eq 'LocalMachine') { $arguments += '/sm' }
    $arguments += $file
    & $signTool.FullName @arguments
    if ($LASTEXITCODE -ne 0) { throw "Signing failed for $file." }
}

foreach ($file in $publisherFiles) {
    & $signTool.FullName verify /pa /all /v $file
    if ($LASTEXITCODE -ne 0) { throw "Authenticode verification failed for $file." }
}

$hashLines = Get-ChildItem -LiteralPath $publishPath -File |
    Sort-Object Name |
    ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256
        "$($hash.Hash)  $($_.Name)"
    }
Set-Content -LiteralPath (Join-Path $publishPath 'SHA256SUMS.txt') -Value $hashLines -Encoding utf8

Compress-Archive -Path (Join-Path $publishPath '*') -DestinationPath $archivePath
Write-Host "Signed and verified release created:"
Write-Host $archivePath
