#requires -Version 7.4
param([version] $Version)

$ErrorActionPreference = 'Stop'
if ($Version -and ($Version.Build -lt 0 -or $Version.Revision -ge 0)) {
    throw 'Provide a three-part MSI version (major.minor.patch).'
}
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'src\Hush\Hush.csproj'
$stage = [IO.Directory]::CreateTempSubdirectory('hush-msi-').FullName
$output = Join-Path $PSScriptRoot 'bin\msi'

function Copy-RuntimeNotices($Destination) {
    $resolved = dotnet msbuild $app -nologo -p:Configuration=Release -p:SelfContained=true `
        -target:ResolveFrameworkReferences -getItem:ResolvedRuntimePack
    if ($LASTEXITCODE -ne 0) { throw "Could not resolve runtime packs (exit $LASTEXITCODE)." }
    $packs = ($resolved | ConvertFrom-Json).Items.ResolvedRuntimePack
    $runtime = $packs | Where-Object FrameworkName -eq 'Microsoft.NETCore.App'
    $desktop = $packs | Where-Object FrameworkName -eq 'Microsoft.WindowsDesktop.App'
    if (-not $runtime.PackageDirectory -or -not $desktop.PackageDirectory) {
        throw 'Could not locate the .NET runtime and Windows Desktop packs used by Hush.'
    }

    Copy-Item -LiteralPath (Join-Path $runtime.PackageDirectory 'LICENSE.TXT') -Destination (Join-Path $Destination 'DotNet-Runtime.txt')
    Copy-Item -LiteralPath (Join-Path $runtime.PackageDirectory 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $Destination 'DotNet-Runtime-NOTICES.txt')
    Copy-Item -LiteralPath (Join-Path $desktop.PackageDirectory 'LICENSE') -Destination (Join-Path $Destination 'WindowsDesktop.txt')

    # The Desktop pack contains its license, but not WPF's third-party notices.
    [xml] $spec = Get-Content -LiteralPath (Join-Path $desktop.PackageDirectory "$($desktop.NuGetPackageId).nuspec") -Raw
    $source = $spec.package.metadata.repository
    if ($source.url -ne 'https://github.com/dotnet/dotnet' -or $source.commit -notmatch '\A[0-9a-f]{40}\z') {
        throw "Cannot locate the exact WPF notice source for Windows Desktop $($desktop.NuGetPackageVersion)."
    }
    $url = "https://raw.githubusercontent.com/dotnet/dotnet/$($source.commit)/src/wpf/THIRD-PARTY-NOTICES.TXT"
    Invoke-WebRequest -Uri $url -OutFile (Join-Path $Destination 'WindowsDesktop-NOTICES.txt') -TimeoutSec 30
}

try {
    $publishArgs = @($app, '-c', 'Release', '--self-contained', 'true', '-p:RestoreLockedMode=true', '-o', $stage)
    if ($Version) { $publishArgs += "-p:Version=$Version" }
    dotnet publish @publishArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Hush publish failed with exit code $LASTEXITCODE." }
    if (-not (Test-Path -LiteralPath (Join-Path $stage 'runtimes\cuda12\win-x64\ggml-cuda-whisper.dll') -PathType Leaf)) {
        throw 'Published Whisper CUDA 12 runtime is missing.'
    }

    $exe = Join-Path $stage 'Hush.exe'
    $reported = (& $exe --version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $reported -notmatch '^Hush (?<version>\d+\.\d+\.\d+)$') {
        throw "The published Hush executable did not report a release version: '$reported'."
    }
    $msiVersion = [version] $Matches.version
    if ($msiVersion.Major -gt 255 -or $msiVersion.Minor -gt 255 -or $msiVersion.Build -gt 65535) {
        throw "The Hush version $msiVersion does not fit Windows Installer's ProductVersion limits."
    }
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $stage
    $licenses = Join-Path $PSScriptRoot 'licenses'
    Copy-Item -LiteralPath $licenses -Destination $stage -Recurse
    Copy-RuntimeNotices (Join-Path $stage 'licenses')

    # WiX cleans previous outputs tracked in the same intermediate folder.
    $intermediate = Join-Path $PSScriptRoot "obj\msi\$msiVersion\"
    dotnet build (Join-Path $PSScriptRoot 'Hush.Installer.wixproj') -c Release -o $output `
        "-p:IntermediateOutputPath=$intermediate" "-p:HushVersion=$msiVersion" "-p:HushPublishDir=$stage" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "MSI build failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath (Join-Path $output "Hush-$msiVersion-win-x64.msi")
} finally {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
