param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$Output = "release",
    # The system of the release. Windows has the interface and the CLI; Linux and macOS, for now,
    # the CLI alone, built in a folder of its own under the output folder.
    [ValidateSet("win-x64", "linux-x64", "linux-arm64", "osx-arm64", "osx-x64")]
    [string]$Runtime = "win-x64",
    # Builds a single stage, so that a workflow can sign between stages with a signing service:
    # Binaries publishes the interface and the CLI, Package embeds them in the Full executable and
    # Assets writes the zips, the executables and their SHA-256. All runs the three in turn.
    [ValidateSet("All", "Binaries", "Package", "Assets")]
    [string]$Step = "All",
    # Signs the interface and the CLI before they are packaged, then the Full executable: for
    # example a certificate on a token or in a cloud service shown in the Windows certificate store.
    [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate,
    [string]$TimestampServer = "http://timestamp.digicert.com",
    # nfpm, which builds the packages of Linux: by default the version pinned below, downloaded into
    # the output folder and checked against its SHA-256.
    [string]$Nfpm
)

# Builds the assets of a release from a tag such as v2.0.0. On Windows:
# - Full zip: the interface, the CLI it runs to turn the protection on, the settings and texts;
# - Full exe: the same files in one executable, which unpacks them and opens the interface;
# - CLI zip and CLI exe: the command line alone;
# - SHA256SUMS: the SHA-256 of each asset, in the format of sha256sum; the Release workflow
#   publishes instead one SHA256SUMS for the assets of every system.
# On Linux, in <output>/<runtime>/assets, the CLI alone:
# - CLI tar.gz: the executable, the SQLite library, the settings and the license, in a folder;
# - .deb and .rpm packages, which install the same files with the systemd unit; as on Windows,
#   the parents turn the protection on afterwards, with sudo parentalcontrol --install-service.
# On macOS, built on a Mac, in <output>/<runtime>/assets, the CLI alone: the same tar.gz, named
# macos-arm64 or macos-x64, with the executable and the library signed ad hoc by codesign, as
# Apple Silicon requires of every program it runs.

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
    dotnet publish (Join-Path $root $Project) -c Release -r $Runtime --self-contained true `
        "-p:Version=$version" "-p:ReleaseTag=$Tag" @Options -o $Destination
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

# nfpm builds the .deb and the .rpm of Linux from packaging/linux/nfpm-cli.yaml.
$NfpmVersion = "2.49.2"
$NfpmArchives = @{
    "Linux-X64"     = "nfpm_2.49.2_Linux_x86_64.tar.gz", "494554fc9105c0bcea5c5e8e6cb9b4ac155ff5b22f27501c9e9e8d8803ca1c15"
    "Linux-Arm64"   = "nfpm_2.49.2_Linux_arm64.tar.gz", "c8fbda66464c76d0dff238ac6edbca5d818c14b333a10611f7dd9a492b7cefde"
    "Windows-X64"   = "nfpm_2.49.2_Windows_x86_64.zip", "bff0281ea31e9606b203809750309073b7a721bac09e6d866b9b917125c73aa0"
    "Windows-Arm64" = "nfpm_2.49.2_Windows_arm64.zip", "1bc443d600727be7c3304032c4ce29ef09f0bc8f03ccdd9a030d1742dfa357c5"
    "OSX-X64"       = "nfpm_2.49.2_Darwin_x86_64.tar.gz", "9d1da4552d61985a234904fb09323b0df334392e439f5957e3bff85408e71d1e"
    "OSX-Arm64"     = "nfpm_2.49.2_Darwin_arm64.tar.gz", "fefbb37d38ab236eb467d01ae231354e87bdeca49556fab0a3799d75de1900c5"
}

# The pinned nfpm for this computer, unpacked from an archive whose SHA-256 is checked every time.
function Get-Nfpm {
    $system = if ($IsWindows) { "Windows" } elseif ($IsMacOS) { "OSX" } else { "Linux" }
    $key = "$system-$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture)"
    if (-not $NfpmArchives.ContainsKey($key)) {
        throw "nfpm $NfpmVersion has no build for $key here: pass the path of one with -Nfpm."
    }
    $name, $sha256 = $NfpmArchives[$key]
    $folder = Join-Path $out "tools/nfpm-$NfpmVersion"
    $archive = Join-Path $folder $name
    $verified = (Test-Path $archive) -and (Get-FileHash $archive -Algorithm SHA256).Hash -eq $sha256
    if (-not $verified) {
        New-Folder $folder | Out-Null
        $ProgressPreference = "SilentlyContinue"
        Invoke-WebRequest "https://github.com/goreleaser/nfpm/releases/download/v$NfpmVersion/$name" -OutFile $archive
        $actual = (Get-FileHash $archive -Algorithm SHA256).Hash
        if ($actual -ne $sha256) {
            Remove-Item $folder -Recurse -Force
            throw "The download of nfpm has the SHA-256 $actual instead of $sha256."
        }
    }
    if ($name.EndsWith(".zip")) {
        Expand-Archive $archive $folder -Force
        return Join-Path $folder "nfpm.exe"
    }
    tar -xzf $archive -C $folder nfpm
    if ($LASTEXITCODE -ne 0) {
        throw "Could not unpack $archive."
    }
    return Join-Path $folder "nfpm"
}

# A tar.gz with the modes of Linux whatever the system that builds it: the files in a folder
# named like the archive, the executable 0755 and the others 0644.
function New-TarGz([string]$Folder, [string]$Path, [string]$Name, [string]$Executable) {
    $executableMode = [IO.UnixFileMode]"UserRead, UserWrite, UserExecute, GroupRead, GroupExecute, OtherRead, OtherExecute"
    $fileMode = [IO.UnixFileMode]"UserRead, UserWrite, GroupRead, OtherRead"
    $stream = [IO.File]::Create($Path)
    $gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionLevel]::SmallestSize)
    $tar = [Formats.Tar.TarWriter]::new($gzip, [Formats.Tar.TarEntryFormat]::Pax, $false)
    try {
        $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::Directory, "$Name/")
        $entry.Mode = $executableMode
        $tar.WriteEntry($entry)
        foreach ($file in Get-ChildItem $Folder -File | Sort-Object Name) {
            $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, "$Name/$($file.Name)")
            $entry.Mode = if ($file.Name -eq $Executable) { $executableMode } else { $fileMode }
            $entry.ModificationTime = $file.LastWriteTimeUtc
            $data = $file.OpenRead()
            try {
                $entry.DataStream = $data
                $tar.WriteEntry($entry)
            }
            finally {
                $data.Dispose()
            }
        }
    }
    finally {
        $tar.Dispose()
        $gzip.Dispose()
        $stream.Dispose()
    }
}

# nfpm reads the version, the architecture and the folder of the files from the environment and
# the scripts of the package from paths relative to the repository.
function Invoke-Nfpm([string]$Program, [string]$Packager, [string]$Destination, [hashtable]$Variables) {
    foreach ($name in $Variables.Keys) {
        Set-Item "env:$name" $Variables[$name]
    }
    Push-Location $root
    try {
        & $Program package --config "packaging/linux/nfpm-cli.yaml" --packager $Packager --target $Destination
        if ($LASTEXITCODE -ne 0) {
            throw "nfpm could not build the $Packager package."
        }
    }
    finally {
        Pop-Location
        foreach ($name in $Variables.Keys) {
            Remove-Item "env:$name" -ErrorAction SilentlyContinue
        }
    }
}

# Linux and macOS: the CLI alone, built in <output>/<runtime>.
if ($Runtime -notlike "win-*") {
    $mac = $Runtime -like "osx-*"
    $system = if ($mac) { "macOS" } else { "Linux" }
    if ($Certificate) {
        throw "Authenticode signs the files of Windows: the release of $system has no signature to add."
    }
    if ($PSVersionTable.PSVersion.Major -lt 7) {
        throw "The release of $system needs PowerShell 7 or later (pwsh)."
    }
    if ($mac -and -not $IsMacOS) {
        throw "The release of macOS is built on a Mac: codesign signs its programs, which Apple Silicon runs only signed."
    }
    $base = Join-Path $out $Runtime
    $published = Join-Path $base "cli"
    $package = Join-Path $base "cli-package"
    $executable = "ParentalControl"
    $libraries = if ($mac) { "lib*.dylib" } else { "lib*.so" }

    # One executable with the program and .NET, which extracts nothing when it starts: the service
    # cannot write to the home folder of root. SQLite stays next to it as a library. The archive
    # and the packages compress it, so it is not compressed inside: the service maps it from the
    # disk instead of unpacking it in memory.
    if ($Step -in "All", "Binaries") {
        Invoke-Publish "ParentalControl.csproj" (New-Folder $published) @(
            "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=false",
            "-p:EnableCompressionInSingleFile=false"
        )
    }

    if ($Step -in "All", "Package") {
        Assert-Built (Join-Path $published $executable) "Binaries"
        New-Folder $package | Out-Null
        Copy-Item (Join-Path $published $executable), (Join-Path $published $libraries) $package
        # The settings and the license with the line endings of Linux and macOS, whatever the checkout.
        foreach ($file in (Join-Path $published "appsettings.json"), (Join-Path $root "LICENSE")) {
            $text = [IO.File]::ReadAllText($file).ReplaceLineEndings("`n")
            [IO.File]::WriteAllText((Join-Path $package (Split-Path $file -Leaf)), $text)
        }
        if ($mac) {
            # Ad hoc: free and without a certificate, as the project has no Apple Developer ID.
            $signed = @(Get-ChildItem $package -File | Where-Object { $_.Name -eq $executable -or $_.Name -like $libraries })
            foreach ($file in $signed) {
                codesign --force --sign - $file.FullName
                if ($LASTEXITCODE -ne 0) {
                    throw "codesign could not sign $($file.Name)."
                }
                codesign --verify --strict $file.FullName
                if ($LASTEXITCODE -ne 0) {
                    throw "The signature of $($file.Name) does not verify."
                }
            }
        }
    }

    if ($Step -in "All", "Assets") {
        Assert-Built (Join-Path $package $executable) "Package"
        $assets = New-Folder (Join-Path $base "assets")
        $platform = if ($mac) { $Runtime -replace "^osx-", "macos-" } else { $Runtime }
        $name = "ParentalControl-CLI-$Tag-$platform"
        New-TarGz $package (Join-Path $assets "$name.tar.gz") $name $executable
        if (-not $mac) {
            $nfpmProgram = if ($Nfpm) { $Nfpm } else { Get-Nfpm }
            $variables = @{
                PC_VERSION = $version
                PC_ARCH    = @{ "linux-x64" = "amd64"; "linux-arm64" = "arm64" }[$Runtime]
                PC_PACKAGE = $package.Replace('\', '/')
            }
            foreach ($packager in "deb", "rpm") {
                Invoke-Nfpm $nfpmProgram $packager $assets $variables
            }
        }
        Get-ChildItem $assets -File | Select-Object Name, Length
    }
    return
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
