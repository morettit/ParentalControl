# Helpers of the desktop VMs of the lab (M29), dot-sourced by New-LabVm.ps1 and
# Invoke-DesktopTest.ps1: the SSH key of the lab, the address that the integration services of
# Hyper-V report, commands and copies over SSH. The key and the known host keys stay in the folder
# of the VMs, outside the repository.

function Get-LabKey([string]$Folder) {
    $key = Join-Path $Folder "pclab_ed25519"
    if (-not (Test-Path $key)) {
        New-Item -ItemType Directory -Path $Folder -Force | Out-Null
        ssh-keygen -q -t ed25519 -N "" -C "pclab" -f $key
        if ($LASTEXITCODE -ne 0) {
            throw "ssh-keygen could not create $key."
        }
    }
    return $key
}

function Get-LabSshOptions([string]$Folder, [string]$Name, [int]$ConnectTimeout = 10) {
    return @(
        "-i", (Join-Path $Folder "pclab_ed25519"),
        "-o", "UserKnownHostsFile=$(Join-Path $Folder "known_hosts-$Name")",
        "-o", "StrictHostKeyChecking=accept-new",
        "-o", "ConnectTimeout=$ConnectTimeout",
        "-o", "BatchMode=yes",
        "-o", "LogLevel=ERROR",
        "-o", "ServerAliveInterval=15"
    )
}

# The IPv4 address of the VM, reported by the KVP daemon of the guest.
function Get-LabVmAddress([string]$Name, [int]$TimeoutSeconds = 1200) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $address = (Get-VMNetworkAdapter -VMName $Name).IPAddresses |
            Where-Object { $_ -match '^\d+\.\d+\.\d+\.\d+$' } |
            Select-Object -First 1
        if ($address) {
            return $address
        }
        Start-Sleep -Seconds 5
    }
    throw "$Name reported no IPv4 address within $TimeoutSeconds seconds."
}

function Invoke-LabSsh([string]$Folder, [string]$Name, [string]$Address, [string]$Command) {
    & ssh @(Get-LabSshOptions $Folder $Name) "pclab@$Address" $Command
}

function Test-LabSsh([string]$Folder, [string]$Name, [string]$Address) {
    & ssh @(Get-LabSshOptions $Folder $Name 5) "pclab@$Address" true 2>$null
    return $LASTEXITCODE -eq 0
}

function Wait-LabSsh([string]$Folder, [string]$Name, [string]$Address, [int]$TimeoutSeconds = 600) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-LabSsh $Folder $Name $Address) {
            return
        }
        Start-Sleep -Seconds 5
    }
    throw "$Name does not answer over SSH at $Address within $TimeoutSeconds seconds."
}

# The child in GNOME and the parent on tty3, both signed in on seat0.
function Wait-LabDesktop([string]$Folder, [string]$Name, [string]$Address, [int]$TimeoutSeconds = 600) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $sessions = ""
    while ((Get-Date) -lt $deadline) {
        $sessions = (Invoke-LabSsh $Folder $Name $Address "loginctl list-sessions --no-legend" 2>$null) -join "`n"
        if ($sessions -match '\blabkid\b' -and $sessions -match '\blabparent\b') {
            return $sessions
        }
        Start-Sleep -Seconds 5
    }
    throw "$Name has not signed in the child and the parent within $TimeoutSeconds seconds:`n$sessions"
}

function Copy-ToLabVm([string]$Folder, [string]$Name, [string]$Address, [string[]]$Files, [string]$Destination) {
    & scp @(Get-LabSshOptions $Folder $Name) @Files "pclab@${Address}:$Destination"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not copy $($Files -join ', ') to $Name."
    }
}

function Copy-FromLabVm([string]$Folder, [string]$Name, [string]$Address, [string]$Source, [string]$Destination) {
    & scp -r @(Get-LabSshOptions $Folder $Name) "pclab@${Address}:$Source" $Destination
    if ($LASTEXITCODE -ne 0) {
        throw "Could not copy $Source from $Name."
    }
}
