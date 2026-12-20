#Requires -Version 7.3
<#
.SYNOPSIS
Builds a desktop VM of the phase 2 lab (M29) on Hyper-V from the cloud image of its system.

.DESCRIPTION
Ubuntu Desktop 26.04 or Fedora Workstation 44, with the accounts and the browsers of
user-data-*.yaml. The script prepares the disk in the lab distribution of WSL (prepare_image.sh),
creates a generation 2 VM with Secure Boot on the Default Switch and starts it, waits for
cloud-init to install the desktop and for the child and the parent to be signed in, then turns
the VM off and takes the checkpoint "clean" from which every test starts (Invoke-DesktopTest.ps1).
Needs membership of Hyper-V Administrators and the WSL distribution pc-lab with qemu-utils and
genisoimage.

.EXAMPLE
pwsh packaging/linux/lab/hyperv/New-LabVm.ps1 -System fedora-44
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("ubuntu-26.04", "fedora-44")]
    [string]$System,
    [string]$Name = $(if ($System -like "ubuntu*") { "pc-ubuntu" } else { "pc-fedora" }),
    [string]$Folder = (Join-Path $env:USERPROFILE "pc-lab-vms"),
    [int]$MemoryGB = 6,
    [int]$Processors = 4,
    [string]$Distribution = "pc-lab",
    # Builds the VM again from scratch, deleting the one with the same name and its checkpoints.
    [switch]$Replace
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "LabVm.ps1")

if (Get-VM -Name $Name -ErrorAction SilentlyContinue) {
    if (-not $Replace) {
        throw "$Name already exists: pass -Replace to build it again."
    }
    Stop-VM -Name $Name -TurnOff -Force -ErrorAction SilentlyContinue
    Remove-VM -Name $Name -Force
    Remove-Item (Join-Path $Folder $Name), (Join-Path $Folder "$Name.vhdx"), (Join-Path $Folder "${Name}_*.avhdx"),
        (Join-Path $Folder "$Name-seed.iso"), (Join-Path $Folder "known_hosts-$Name") -Recurse -Force -ErrorAction SilentlyContinue
}

$key = Get-LabKey $Folder
# --exec runs without the shell of the distribution, which would remove the backslashes.
function ConvertTo-WslPath([string]$Path) {
    return (wsl -d $Distribution -u root --exec wslpath -a $Path | Out-String).Trim()
}
wsl -d $Distribution -u root --exec bash (ConvertTo-WslPath (Join-Path $PSScriptRoot "prepare_image.sh")) `
    $System $Name (ConvertTo-WslPath $Folder) (ConvertTo-WslPath "$key.pub")
if ($LASTEXITCODE -ne 0) {
    throw "prepare_image.sh could not prepare the disk of $Name."
}

New-VM -Name $Name -Generation 2 -MemoryStartupBytes ($MemoryGB * 1GB) -SwitchName "Default Switch" `
    -VHDPath (Join-Path $Folder "$Name.vhdx") -Path $Folder | Out-Null
Set-VM -Name $Name -ProcessorCount $Processors -StaticMemory -AutomaticCheckpointsEnabled $false
Set-VMFirmware -VMName $Name -EnableSecureBoot On -SecureBootTemplate MicrosoftUEFICertificateAuthority
Add-VMDvdDrive -VMName $Name -Path (Join-Path $Folder "$Name-seed.iso")
Start-VM -Name $Name

# cloud-init creates the accounts, installs the desktop and the browsers, then restarts the VM:
# the restart can close the connection that waits for it, so it is recognised by the boot ID.
$address = Get-LabVmAddress $Name 1800
Wait-LabSsh $Folder $Name $address 900
$firstBoot = (Invoke-LabSsh $Folder $Name $address "cat /proc/sys/kernel/random/boot_id" | Out-String).Trim()
Write-Host "$Name answers at $address; waiting for cloud-init and its restart."
Invoke-LabSsh $Folder $Name $address "cloud-init status --wait > /dev/null 2>&1" 2>$null
$deadline = (Get-Date).AddMinutes(30)
while ($true) {
    $address = Get-LabVmAddress $Name 600
    $boot = if (Test-LabSsh $Folder $Name $address) {
        (Invoke-LabSsh $Folder $Name $address "cat /proc/sys/kernel/random/boot_id" 2>$null | Out-String).Trim()
    }
    if ($boot -and $boot -ne $firstBoot) {
        break
    }
    if ((Get-Date) -gt $deadline) {
        throw "$Name did not restart after cloud-init within 30 minutes."
    }
    Start-Sleep -Seconds 10
}
$status = (Invoke-LabSsh $Folder $Name $address "cloud-init status --long" | Out-String)
Write-Host $status
if ($status -notmatch 'status: done') {
    Invoke-LabSsh $Folder $Name $address "sudo tail -n 40 /var/log/cloud-init-output.log"
    throw "cloud-init did not complete on $Name."
}

# The desktop, with the child and the parent signed in.
Write-Host (Wait-LabDesktop $Folder $Name $address 600)

Stop-VM -Name $Name
Get-VMDvdDrive -VMName $Name | Remove-VMDvdDrive
Checkpoint-VM -Name $Name -SnapshotName clean
Write-Host "$Name is ready, with the checkpoint 'clean'."
