#Requires -Version 7.3
<#
.SYNOPSIS
Runs the phase 2 exit test (desktop_test.sh) in a desktop VM of the lab.

.DESCRIPTION
Restores the checkpoint "clean" of the VM built by New-LabVm.ps1 and starts it, waits for the child
and the parent to be signed in, copies the package, desktop_test.sh and browser_policies.py, runs
the test as root and brings its results back. The VM is turned off at the end, unless -KeepRunning.

.EXAMPLE
pwsh packaging/linux/lab/hyperv/Invoke-DesktopTest.ps1 -Name pc-fedora -Package release/linux-x64/assets/parentalcontrol-cli-2.1.0-1.x86_64.rpm -Resolver dnsmasq
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Name,
    [Parameter(Mandatory = $true)]
    [string]$Package,
    [ValidateSet("resolved", "dnsmasq")]
    [string]$Resolver = "resolved",
    [string]$Folder = (Join-Path $env:USERPROFILE "pc-lab-vms"),
    [string]$Results = (Join-Path $env:USERPROFILE "pc-lab-vms\results"),
    [switch]$KeepRunning
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "LabVm.ps1")
$Package = (Resolve-Path $Package).Path
$lab = Split-Path $PSScriptRoot -Parent
$shared = Join-Path (Split-Path (Split-Path $lab -Parent) -Parent) "lab"

Stop-VM -Name $Name -TurnOff -Force -ErrorAction SilentlyContinue
Restore-VMCheckpoint -VMName $Name -Name clean -Confirm:$false
Start-VM -Name $Name
$address = Get-LabVmAddress $Name 600
Wait-LabSsh $Folder $Name $address 600
Wait-LabDesktop $Folder $Name $address 600 | Out-Null

Invoke-LabSsh $Folder $Name $address "rm -rf /tmp/pc-test && mkdir -p /tmp/pc-test"
Copy-ToLabVm $Folder $Name $address @($Package, (Join-Path $lab "desktop_test.sh"), (Join-Path $shared "browser_policies.py")) "/tmp/pc-test/"
$file = Split-Path $Package -Leaf
Invoke-LabSsh $Folder $Name $address "sudo bash /tmp/pc-test/desktop_test.sh /tmp/pc-test/$file /tmp/pc-test/results $Resolver"
$code = $LASTEXITCODE

$target = Join-Path $Results "$Name-$Resolver"
Remove-Item $target -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $target -Force | Out-Null
Invoke-LabSsh $Folder $Name $address "sudo chown -R pclab /tmp/pc-test/results" | Out-Null
Copy-FromLabVm $Folder $Name $address "/tmp/pc-test/results/*" $target
if (-not $KeepRunning) {
    Stop-VM -Name $Name -Force
}
Write-Host "Results in $target"
exit $code
