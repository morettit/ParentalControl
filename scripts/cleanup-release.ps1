param()

$ErrorActionPreference = "Stop"
$workspace = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$buildDirectoryNames = @(
    "bin",
    "obj",
    "publish",
    "release",
    "release-light",
    "release-full",
    "single-file-release",
    "artifacts",
    "TestResults"
)

$buildDirectories = Get-ChildItem `
    -Path $workspace `
    -Directory `
    -Recurse `
    -Force `
    -ErrorAction SilentlyContinue |
    Where-Object {
        $buildDirectoryNames -contains $_.Name
    } |
    Sort-Object FullName -Descending

foreach ($directory in $buildDirectories) {
    Remove-Item -LiteralPath $directory.FullName -Recurse -Force -ErrorAction SilentlyContinue
}

$releaseFiles = Get-ChildItem `
    -Path $workspace `
    -File `
    -Recurse `
    -Force `
    -Include "*.exe", "*.zip", "*.tar.gz", "*.deb", "*.rpm", "SHA*.txt" `
    -ErrorAction SilentlyContinue |
    Where-Object {
        $_.FullName -notlike "$workspace\.git\*" -and
        $_.FullName -notlike "$workspace\.github\*"
    }

foreach ($file in $releaseFiles) {
    Remove-Item -LiteralPath $file.FullName -Force -ErrorAction SilentlyContinue
}
