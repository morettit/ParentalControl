param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$Output = "release"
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

# Each publish starts from an empty folder: the SDK deletes from a folder the files that its
# previous publish there wrote and the current one does not, so a folder reused with other
# options would lose the settings and the texts.
$singleFile = @(
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true"
)
Invoke-Publish "src/UI.WPF/ParentalControl.UI.WPF.csproj" (New-Folder "$out/ui") $singleFile
Invoke-Publish "ParentalControl.csproj" (New-Folder "$out/cli") $singleFile

$full = New-Folder "$out/full"
Copy-Item "$out/ui/ParentalControl.UI.WPF.exe", "$out/cli/ParentalControl.exe", "$out/ui/appsettings.json" $full
Copy-Item -Recurse "$out/ui/Localization" (Join-Path $full "Localization")

$cli = New-Folder "$out/cli-package"
Copy-Item "$out/cli/ParentalControl.exe", "$out/cli/appsettings.json" $cli

# The package is already compressed inside each executable: the launcher leaves it as it is, so
# that starting does not decompress it in memory.
Invoke-Publish "src/Launcher/ParentalControl.Launcher.csproj" (New-Folder "$out/launcher") @(
    "-p:PublishSingleFile=true",
    "-p:PublishTrimmed=true",
    "-p:EnableCompressionInSingleFile=false",
    "-p:ReleasePackageDirectory=$full"
)

$assets = New-Folder "$out/assets"
New-Zip $full "$assets/ParentalControl-Full-$Tag-win-x64.zip"
Copy-Item "$out/launcher/ParentalControl.Launcher.exe" "$assets/ParentalControl-Full-$Tag-win-x64.exe"
New-Zip $cli "$assets/ParentalControl-CLI-$Tag-win-x64.zip"
Copy-Item "$out/cli/ParentalControl.exe" "$assets/ParentalControl-CLI-$Tag-win-x64.exe"

$sums = Get-ChildItem $assets -File | Sort-Object Name | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
}
[IO.File]::WriteAllText("$assets/SHA256SUMS-$Tag.txt", ($sums -join "`n") + "`n")
Get-ChildItem $assets -File | Select-Object Name, Length
