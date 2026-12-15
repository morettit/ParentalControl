param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$Output = "release",
    # Builds a single stage, so that a workflow can sign between stages with a signing service:
    # Binaries publishes the interface and the CLI, Package embeds them in the Full executable and
    # Assets writes the zips, the executables and their SHA-256. All runs the three in turn.
    [ValidateSet("All", "Binaries", "Package", "Assets")]
    [string]$Step = "All",
    # Signs the interface and the CLI before they are packaged, then the Full executable: for
    # example a certificate on a token or in a cloud service shown in the Windows certificate store.
    [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate,
    [string]$TimestampServer = "http://timestamp.digicert.com"
)

# Builds the assets of a release from a tag such as v2.0.0:
# - Full zip: the interface, the CLI it runs to turn the protection on, the settings and texts;
# - Full exe: the same files in one executable, which unpacks them and opens the interface;
# - CLI zip and CLI exe: the command line alone;
# - SHA256SUMS: the SHA-256 of each asset, in the format of sha256sum.

$ErrorActionPreference = "Stop"
if ($Tag -notmatch '^v(\d+\.\d+\.\d+)$') {
    throw "Releases are built from tags such as v2.0.0, not from '$Tag'."
}
$version = $Matches[1]
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$out = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $Output))
$interface = Join-Path $out "ui\ParentalControl.UI.WPF.exe"
$commandLine = Join-Path $out "cli\ParentalControl.exe"
$launcher = Join-Path $out "launcher\ParentalControl.Launcher.exe"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

function Invoke-Publish([string]$Project, [string]$Destination, [string[]]$Options) {
    dotnet publish (Join-Path $root $Project) -c Release -r win-x64 --self-contained true `
        "-p:Version=$version" @Options -o $Destination
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish $Project failed."
    }
}

function New-Folder([string]$Path) {
    if (Test-Path $Path) {
        Remove-Item $Path -Recurse -Force
    }
    New-Item -ItemType Directory -Path $Path | Out-Null
    return $Path
}

# Entries named with '/', as the zip format requires, whatever the PowerShell version.
function New-Zip([string]$Folder, [string]$Path) {
    $base = (Get-Item $Folder).FullName.TrimEnd('\')
    $zip = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem $base -Recurse -File) {
            $name = $file.FullName.Substring($base.Length + 1).Replace('\', '/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $name) | Out-Null
        }
    }
    finally {
        $zip.Dispose()
    }
}

# SmartScreen and Smart App Control check the signature of the Full executable and of the ones it
# unpacks. It covers the whole single-file executable, so nothing may change a file once signed.
function Add-Signature([string[]]$Files) {
    if (-not $Certificate) {
        return
    }
    foreach ($file in $Files) {
        Set-AuthenticodeSignature -FilePath $file -Certificate $Certificate -HashAlgorithm SHA256 `
            -TimestampServer $TimestampServer | Out-Null
        $signature = Get-AuthenticodeSignature -FilePath $file
        if ($signature.SignerCertificate.Thumbprint -ne $Certificate.Thumbprint) {
            throw "$file was not signed: $($signature.StatusMessage)"
        }
        if ($signature.Status -ne "Valid") {
            Write-Warning "$file is signed, but this computer does not trust the certificate: $($signature.StatusMessage)"
        }
    }
}

function Assert-Built([string[]]$Files, [string]$PreviousStep) {
    foreach ($file in $Files) {
        if (-not (Test-Path $file)) {
            throw "$file is missing: run the $PreviousStep step first."
        }
    }
}

# Each publish starts from an empty folder: the SDK deletes from a folder the files that its
# previous publish there wrote and the current one does not, so a folder reused with other
# options would lose the settings and the texts.
if ($Step -in "All", "Binaries") {
    $singleFile = @(
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true"
    )
    Invoke-Publish "src/UI.WPF/ParentalControl.UI.WPF.csproj" (New-Folder "$out/ui") $singleFile
    Invoke-Publish "ParentalControl.csproj" (New-Folder "$out/cli") $singleFile
    Add-Signature $interface, $commandLine
}

if ($Step -in "All", "Package") {
    Assert-Built $interface, $commandLine "Binaries"
    $full = New-Folder "$out/full"
    Copy-Item $interface, $commandLine, "$out/ui/appsettings.json" $full
    Copy-Item -Recurse "$out/ui/Localization" (Join-Path $full "Localization")

    $cli = New-Folder "$out/cli-package"
    Copy-Item $commandLine, "$out/cli/appsettings.json" $cli

    # The package is already compressed inside each executable: the launcher leaves it as it is,
    # so that starting does not decompress it in memory.
    Invoke-Publish "src/Launcher/ParentalControl.Launcher.csproj" (New-Folder "$out/launcher") @(
        "-p:PublishSingleFile=true",
        "-p:PublishTrimmed=true",
        "-p:EnableCompressionInSingleFile=false",
        "-p:ReleasePackageDirectory=$full"
    )
    Add-Signature $launcher
}

if ($Step -in "All", "Assets") {
    Assert-Built $launcher, "$out/full", "$out/cli-package" "Package"
    $assets = New-Folder "$out/assets"
    New-Zip "$out/full" "$assets/ParentalControl-Full-$Tag-win-x64.zip"
    Copy-Item $launcher "$assets/ParentalControl-Full-$Tag-win-x64.exe"
    New-Zip "$out/cli-package" "$assets/ParentalControl-CLI-$Tag-win-x64.zip"
    Copy-Item $commandLine "$assets/ParentalControl-CLI-$Tag-win-x64.exe"

    $sums = Get-ChildItem $assets -File | Sort-Object Name | ForEach-Object {
        "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
    }
    [IO.File]::WriteAllText("$assets/SHA256SUMS-$Tag.txt", ($sums -join "`n") + "`n")
    Get-ChildItem $assets -File | Select-Object Name, Length
}
