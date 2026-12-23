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

function Get-LabVmSystem([string]$Name) {
    return Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_ComputerSystem -Filter "ElementName='$Name'"
}

# The screen of the VM as the console of Hyper-V shows it, saved as PNG. Nothing runs in the guest,
# so the picture also has what GNOME Shell draws over the windows, such as the dialog of polkit.
function Save-LabVmScreen([string]$Name, [string]$Path) {
    $system = Get-LabVmSystem $Name
    $head = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_VideoHead |
        Where-Object SystemName -eq $system.Name | Select-Object -First 1
    $width = [int]$head.CurrentHorizontalResolution
    $height = [int]$head.CurrentVerticalResolution
    $settings = Get-CimAssociatedInstance -InputObject $system -ResultClassName Msvm_VirtualSystemSettingData |
        Where-Object VirtualSystemType -eq "Microsoft:Hyper-V:System:Realized"
    $service = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_VirtualSystemManagementService
    $image = Invoke-CimMethod -InputObject $service -MethodName GetVirtualSystemThumbnailImage -Arguments @{
        TargetSystem = $settings; WidthPixels = [uint16]$width; HeightPixels = [uint16]$height
    }
    if ($image.ReturnValue -ne 0 -or -not $image.ImageData) {
        throw "Hyper-V gave no picture of the screen of $Name ($($image.ReturnValue))."
    }
    # 16 bits per pixel, RGB 5-6-5, one row after the other.
    Add-Type -AssemblyName System.Drawing
    $format = [System.Drawing.Imaging.PixelFormat]::Format16bppRgb565
    $bitmap = [System.Drawing.Bitmap]::new($width, $height, $format)
    try {
        $data = $bitmap.LockBits([System.Drawing.Rectangle]::new(0, 0, $width, $height), "WriteOnly", $format)
        for ($row = 0; $row -lt $height; $row++) {
            [Runtime.InteropServices.Marshal]::Copy([byte[]]$image.ImageData, $row * $width * 2, [IntPtr]::Add($data.Scan0, $row * $data.Stride), $width * 2)
        }
        $bitmap.UnlockBits($data)
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
}

# Types on the keyboard of the VM, as a person at its console would: the characters go to the
# window that has the focus, such as the dialog of polkit. One key at a time, because the keyboard
# driver of Linux ignores the Unicode characters that TypeText sends; so only lowercase letters
# and digits, which are on the same keys in every layout of the lab.
function Send-LabVmText([string]$Name, [string]$Text) {
    if ($Text -cnotmatch '^[a-z0-9]*$') {
        throw "Only lowercase letters and digits can be typed on the keyboard of $Name."
    }
    foreach ($character in $Text.ToCharArray()) {
        # The virtual-key code of a letter is its capital, without Shift; a digit is itself.
        Send-LabVmKey $Name ([int][char]::ToUpperInvariant($character))
    }
}

# Presses a key by its Windows virtual-key code, for example 13 for Enter or 27 for Escape.
function Send-LabVmKey([string]$Name, [int]$KeyCode) {
    $keyboard = Get-CimAssociatedInstance -InputObject (Get-LabVmSystem $Name) -ResultClassName Msvm_Keyboard
    $pressed = Invoke-CimMethod -InputObject $keyboard -MethodName TypeKey -Arguments @{ keyCode = $KeyCode }
    if ($pressed.ReturnValue -ne 0) {
        throw "The keyboard of $Name did not press the key $KeyCode ($($pressed.ReturnValue))."
    }
}
