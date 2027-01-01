#requires -Version 7.4
param(
    [Parameter(Mandatory)] [string] $InitialMsi,
    [Parameter(Mandatory)] [string] $UpgradeMsi
)

$ErrorActionPreference = 'Stop'
$initial = (Get-Item -LiteralPath $InitialMsi).FullName
$upgrade = (Get-Item -LiteralPath $UpgradeMsi).FullName
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Hush'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Hush.lnk'
$modelDir = Join-Path $env:LOCALAPPDATA 'Hush\models'
if ((Test-Path -LiteralPath $installDir) -or (Test-Path -LiteralPath $shortcut) -or (Test-Path -LiteralPath (Split-Path -Parent $modelDir))) {
    throw 'Run this install smoke on a disposable Windows user profile without Hush installed or configured.'
}

$logs = [IO.Directory]::CreateTempSubdirectory('hush-msi-smoke-').FullName
function Invoke-Installer($Action, $Package, $LogName, $ExpectedExit = 0) {
    $log = Join-Path $logs "$LogName.log"
    $process = Start-Process msiexec.exe -ArgumentList "$Action `"$Package`" /qn /norestart /l*v `"$log`"" -Wait -PassThru
    if ($process.ExitCode -ne $ExpectedExit) {
        Get-Content -LiteralPath $log -Tail 30
        throw "Windows Installer returned $($process.ExitCode); expected $ExpectedExit. Log: $log"
    }
}

function Assert-Installed($Package, $LogName) {
    $name = [IO.Path]::GetFileName($Package)
    if ($name -notmatch '^Hush-(?<version>\d+\.\d+\.\d+)-win-x64\.msi$') {
        throw "Unexpected package name: $name"
    }
    $expected = "Hush $($Matches.version)"
    $exe = Join-Path $installDir 'Hush.exe'
    foreach ($file in $exe, $shortcut,
        (Join-Path $installDir 'runtimes\cuda12\win-x64\ggml-cuda-whisper.dll'),
        (Join-Path $installDir 'licenses\DotNet-Runtime-NOTICES.txt'),
        (Join-Path $installDir 'licenses\WindowsDesktop-NOTICES.txt')) {
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
            Select-String -LiteralPath (Join-Path $logs "$LogName.log") `
                -Pattern '^Property\([CS]\): (INSTALLFOLDER|ALLUSERS|MSIINSTALLPERUSER|LocalAppDataFolder) = ' |
                ForEach-Object { Write-Host $_.Line }
            throw "Missing installed file: $file"
        }
    }
    $actual = (& $exe --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $actual -ne $expected) {
        throw "Installed executable reported '$actual'; expected '$expected'."
    }
    if (Test-Path -LiteralPath (Join-Path $installDir 'runtimes\cuda12\linux-x64')) {
        throw 'The Windows package installed Linux libraries.'
    }
}

New-Item -ItemType Directory -Path $modelDir | Out-Null
$modelProbe = Join-Path $modelDir 'keep-me.txt'
Set-Content -LiteralPath $modelProbe -Value 'User-owned model data'
Invoke-Installer /i $initial install
Assert-Installed $initial install
Invoke-Installer /i $upgrade upgrade
Assert-Installed $upgrade upgrade
Invoke-Installer /x $initial old-product 1605
Invoke-Installer /x $upgrade uninstall
if ((Test-Path -LiteralPath $installDir) -or (Test-Path -LiteralPath $shortcut)) {
    throw 'Uninstall left the installed program or its Start menu shortcut.'
}
if ((Get-Content -LiteralPath $modelProbe -Raw).Trim() -ne 'User-owned model data') {
    throw 'Install, upgrade or uninstall changed user model data.'
}
Write-Host 'MSI install, upgrade, uninstall and model preservation passed.'
