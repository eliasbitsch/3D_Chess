# One-time Windows firewall rule so the Quest can reach voice-proxy.py over the WLAN.
#
#   powershell -ExecutionPolicy Bypass -File tools\allow-voice-firewall.ps1
#
# Re-launches itself elevated (one UAC prompt). Opens only TCP 8011, and only for
# addresses in the same subnet as the laptop, on every profile: the hotspot or lab WLAN
# usually comes up as "Public", where everything inbound is blocked by default.
# Not needed while the headset is on adb: 'adb reverse' does not pass the firewall.

$ErrorActionPreference = 'Stop'
$name = "Wizard's Chess voice (TCP 8011)"

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit $p.ExitCode
}

Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $name -Direction Inbound -Action Allow -Protocol TCP `
    -LocalPort 8011 -RemoteAddress LocalSubnet -Profile Any | Out-Null
Write-Host "Rule '$name' set."
