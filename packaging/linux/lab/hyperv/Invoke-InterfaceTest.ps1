#Requires -Version 7.3
<#
.SYNOPSIS
Runs the phase 4 test of the interface (interface_vm.sh) in a desktop VM of the lab, with the real
dialog of polkit.

.DESCRIPTION
Restores the checkpoint "clean" of the VM built by New-LabVm.ps1 and starts it with a screen of
1280x800, waits for the child and the parent to be signed in, installs the CLI package, the
published interface next to it and the polkit action, gives the administrators a password made
for this run only and opens the interface in the GNOME session of the child. Then, as a parent at
the computer of the child would:
1. presses "Attiva la protezione": while the dialog of polkit is open, the state panel says that the
   protection is being turned on and asks to authenticate; closes the dialog with Escape: nothing
   changes, and the interface says so;
2. presses it again and types the password: the CLI installs the protection as root;
3. within the five minutes of auth_admin_keep, with no other dialog: turns on a category and
   saves, so the CLI writes the settings of root and the protection applies them; then presses
   "Disattiva" and confirms, and the CLI removes the protection.
The pictures come from the console of Hyper-V and the keys from its keyboard, so nothing in the
VM takes part in them. The VM is turned off at the end, unless -KeepRunning.

.EXAMPLE
pwsh packaging/linux/lab/hyperv/Invoke-InterfaceTest.ps1 -Name pc-ubuntu -Package release/linux-x64/assets/parentalcontrol-cli_2.2.0-1_amd64.deb -Interface publish/ui-linux-x64
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Name,
    # The CLI package of the system of the VM, .deb or .rpm.
    [Parameter(Mandatory = $true)]
    [string]$Package,
    # The interface published for linux-x64 (dotnet publish src/UI.Avalonia -r linux-x64 --self-contained).
    [Parameter(Mandatory = $true)]
    [string]$Interface,
    [string]$Folder = (Join-Path $env:USERPROFILE "pc-lab-vms"),
    [string]$Results = (Join-Path $env:USERPROFILE "pc-lab-vms\results"),
    [switch]$KeepRunning
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "LabVm.ps1")
$Package = (Resolve-Path $Package).Path
$Interface = (Resolve-Path $Interface).Path
$lab = Split-Path $PSScriptRoot -Parent
$policy = Join-Path (Split-Path $lab -Parent) "io.github.morettit.parentalcontrol.policy"
$target = Join-Path $Results "$Name-interface"
Remove-Item $target -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $target -Force | Out-Null

Stop-VM -Name $Name -TurnOff -Force -ErrorAction SilentlyContinue
Restore-VMCheckpoint -VMName $Name -Name clean -Confirm:$false
# The size of the virtual screen of the lab, so that the window opens at its own size.
Set-VMVideo -VMName $Name -HorizontalResolution 1280 -VerticalResolution 800 -ResolutionType Single
Start-VM -Name $Name
$address = Get-LabVmAddress $Name 600
Wait-LabSsh $Folder $Name $address 600
Wait-LabDesktop $Folder $Name $address 600 | Out-Null

$archive = Join-Path ([IO.Path]::GetTempPath()) "pc-interface-$Name.tar.gz"
tar -czf $archive -C $Interface .
if ($LASTEXITCODE -ne 0) {
    throw "tar could not pack $Interface."
}
Invoke-LabSsh $Folder $Name $address "rm -rf /tmp/pc-test && mkdir -p /tmp/pc-test"
Copy-ToLabVm $Folder $Name $address @($Package, $archive, $policy, (Join-Path $lab "interface_vm.sh"), (Join-Path $lab "atspi_dump.py")) "/tmp/pc-test/"
Remove-Item $archive

$out = "/tmp/pc-test/results"
function Invoke-Step([string]$Arguments) {
    Invoke-LabSsh $Folder $Name $address "sudo bash /tmp/pc-test/interface_vm.sh $Arguments $out"
}
function Save-Screen([string]$File) {
    Save-LabVmScreen $Name (Join-Path $target $File)
}

# Letters and digits only, typed by the keyboard of Hyper-V; the VM forgets it with the checkpoint.
$password = [System.Security.Cryptography.RandomNumberGenerator]::GetString("abcdefghijkmnpqrstuvwx23456789", 20)
$password | & ssh @(Get-LabSshOptions $Folder $Name) "pclab@$address" `
    "sudo bash /tmp/pc-test/interface_vm.sh setup /tmp/pc-test/$(Split-Path $Package -Leaf) /tmp/pc-test/$(Split-Path $archive -Leaf) /tmp/pc-test/$(Split-Path $policy -Leaf) $out"
# Fedora opens the overview of GNOME at sign-in; Escape closes it and does nothing in the window.
Send-LabVmKey $Name 27
Start-Sleep -Seconds 3
Save-Screen "1-interface.png"

# 1. The dialog closed with Escape; behind it the state panel shows the wait (F9 of D13).
Invoke-Step "press 'Attiva la protezione'"
Start-Sleep -Seconds 5
Save-Screen "2-polkit-dialog.png"
Invoke-Step "says 'autenticati come amministratore per continuare'"
Send-LabVmKey $Name 27
Invoke-Step "says 'Autenticazione annullata'"
Invoke-Step "expect not-installed 3"
Save-Screen "3-cancelled.png"

# 2. The password of an administrator.
Invoke-Step "press 'Attiva la protezione'"
Start-Sleep -Seconds 5
Save-Screen "4-polkit-dialog.png"
Send-LabVmText $Name $password
Send-LabVmKey $Name 13
Invoke-Step "expect installed 90"
Start-Sleep -Seconds 5
Save-Screen "5-protection-on.png"

# 3. Within the five minutes of auth_admin_keep no dialog appears, so nothing is typed: a
# category saved through the CLI and applied by the protection (M19), then the removal.
Invoke-Step "press Protezione"
Invoke-Step "press 'Elusione del filtro' 'check box'"
Invoke-Step "press 'Salva e applica'"
Invoke-Step "says 'Impostazioni applicate dalla protezione'"
$saved = $LASTEXITCODE -eq 0
Invoke-Step "saved bypass"
Save-Screen "6-settings-applied.png"
Invoke-Step "press Panoramica"
Invoke-Step "press Disattiva"
Start-Sleep -Seconds 2
Save-Screen "7-confirmation.png"
Invoke-Step "press 'Disattiva la protezione'"
Invoke-Step "expect not-installed 60"
$kept = $saved -and $LASTEXITCODE -eq 0
Start-Sleep -Seconds 3
Save-Screen "8-protection-off.png"

Invoke-Step "evidence"
Invoke-LabSsh $Folder $Name $address "sudo chown -R pclab $out" | Out-Null
Copy-FromLabVm $Folder $Name $address "$out/*" $target
$line = "{0,-30} {1,-5} {2}" -f "auth_admin_keep", $(if ($kept) { "PASS" } else { "FAIL" }),
    "settings saved and protection removed by the CLI with no other dialog"
Add-Content -Path (Join-Path $target "results.txt") -Value $line
Write-Host $line
if (-not $KeepRunning) {
    Stop-VM -Name $Name -Force
}
$failed = Select-String -Path (Join-Path $target "results.txt") -Pattern '\bFAIL\b' -Quiet
Write-Host "Results in $target"
exit $(if ($failed) { 1 } else { 0 })
