#!/bin/bash
# Scenario "pkg" (F0.7): an unsigned package with an ad hoc signed .NET daemon, as M26 would ship
# it without the Apple Developer Program. What Gatekeeper says, and whether launchd runs it.
. "$(dirname "$0")/common.sh"
init_scenario pkg
LABEL=io.github.morettit.pclab.heartbeat
INSTALLED="/Library/Application Support/PC-Lab"
PLIST="/Library/LaunchDaemons/$LABEL.plist"
WORK=/tmp/pc-lab-pkg
case "$(uname -m)" in arm64) RID=osx-arm64 ;; *) RID=osx-x64 ;; esac
rm -rf "$WORK"
mkdir -p "$WORK/app" "$WORK/scripts" "$WORK/root$INSTALLED" "$WORK/root/Library/LaunchDaemons"

# A minimal daemon, generated here so that the repository holds no extra C# project.
cat > "$WORK/app/Heartbeat.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <InvariantGlobalization>true</InvariantGlobalization>
  </PropertyGroup>
</Project>
EOF
cat > "$WORK/app/Program.cs" <<'EOF'
// Writes one line a second, so the lab can tell that launchd keeps the daemon running.
var log = args.Length > 0 ? args[0] : "/tmp/pc-lab-heartbeat.log";
while (true)
{
    File.AppendAllText(log, $"{DateTime.UtcNow:O} pid={Environment.ProcessId} user={Environment.UserName}\n");
    Thread.Sleep(1000);
}
EOF
if capture dotnet publish "$WORK/app" -c Release -r "$RID" --self-contained -p:PublishSingleFile=true -o "$WORK/publish" > /dev/null; then
    record dotnet_publish PASS "$RID single file, $(stat -f%z "$WORK/publish/Heartbeat") bytes"
else
    record dotnet_publish FAIL "$(tail -3 "$TRANSCRIPT" | tr '\n' ' ')"
    exit 0
fi
BIN="$WORK/publish/Heartbeat"
record signature_after_publish INFO "$(capture codesign -dv "$BIN" | grep -E 'Signature|Identifier|flags' | tr '\n' ' ')"
capture codesign --force --sign - "$BIN" > /dev/null
if capture codesign --verify --strict --verbose=2 "$BIN" > /dev/null; then
    record ad_hoc_signature PASS "$(codesign -dv "$BIN" 2>&1 | grep -E 'Signature' | tr '\n' ' ')"
else
    record ad_hoc_signature FAIL "codesign --verify failed"
fi

cp "$BIN" "$WORK/root$INSTALLED/heartbeat"
cat > "$WORK/root$PLIST" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key>
  <array>
    <string>$INSTALLED/heartbeat</string>
    <string>$INSTALLED/heartbeat.log</string>
  </array>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
</dict>
</plist>
EOF
cat > "$WORK/scripts/postinstall" <<EOF
#!/bin/sh
/bin/launchctl bootstrap system "$PLIST"
exit 0
EOF
chmod 755 "$WORK/scripts/postinstall"
capture pkgbuild --root "$WORK/root" --scripts "$WORK/scripts" --identifier io.github.morettit.pclab \
    --version 0.0.1 --install-location / "$WORK/component.pkg" > /dev/null
capture productbuild --package "$WORK/component.pkg" "$WORK/PC-Lab.pkg" > /dev/null
record package_signature INFO "$(oneline "$(capture pkgutil --check-signature "$WORK/PC-Lab.pkg")")"

# As if a browser had downloaded it.
capture xattr -w com.apple.quarantine "0083;$(printf '%x' "$(date +%s)");Safari;" "$WORK/PC-Lab.pkg" > /dev/null
ASSESS="$(capture spctl --assess --type install -vv "$WORK/PC-Lab.pkg")"
case "$ASSESS" in
    *rejected*) record gatekeeper_rejects_package PASS "$(oneline "$ASSESS")" ;;
    *) record gatekeeper_rejects_package INFO "$(oneline "$ASSESS")" ;;
esac
record gatekeeper_on_binary INFO "$(oneline "$(capture spctl --assess --type execute -vv "$BIN")")"

cleanup() {
    sudo launchctl bootout "system/$LABEL" > /dev/null 2>&1
    sudo rm -rf "$INSTALLED" "$PLIST"
    sudo pkgutil --forget io.github.morettit.pclab > /dev/null 2>&1
}
trap cleanup EXIT

INSTALL="$(capture sudo installer -pkg "$WORK/PC-Lab.pkg" -target /)"
case "$INSTALL" in
    *"successful"*) record installer_from_terminal PASS "$(oneline "$INSTALL")" ;;
    *) record installer_from_terminal FAIL "$(oneline "$INSTALL")" ;;
esac
QUARANTINE="$(capture xattr -l "$INSTALLED/heartbeat")"
if printf '%s' "$QUARANTINE" | grep -q com.apple.quarantine; then
    record payload_not_quarantined FAIL "$(oneline "$QUARANTINE")"
else
    record payload_not_quarantined PASS "no com.apple.quarantine on the installed binary"
fi
sleep 4
STATE="$(capture sudo launchctl print "system/$LABEL")"
case "$STATE" in
    *"state = running"*) record daemon_running PASS "$(printf '%s' "$STATE" | grep -E 'state =|pid =' | tr '\n' ' ')" ;;
    *) record daemon_running FAIL "$(oneline "$STATE")" ;;
esac
BEATS="$(sudo tail -2 "$INSTALLED/heartbeat.log" 2>&1)"
case "$BEATS" in
    *user=root*) record daemon_writes_as_root PASS "$(oneline "$BEATS")" ;;
    *) record daemon_writes_as_root FAIL "$(oneline "$BEATS")" ;;
esac
# shellcheck disable=SC2024 # the dump belongs to the runner account
sudo sfltool dumpbtm > "$DIR/dumpbtm.txt" 2>&1
{ printf '$ sudo sfltool dumpbtm (lines about %s)\n' "$LABEL"; grep -B4 -A10 "$LABEL" "$DIR/dumpbtm.txt"; echo; } >> "$TRANSCRIPT"
record background_item INFO "$(oneline "$(grep -B4 -A10 "$LABEL" "$DIR/dumpbtm.txt" | head -16)")"

cleanup
trap - EXIT
if sudo launchctl print "system/$LABEL" > /dev/null 2>&1; then
    record daemon_removed FAIL "still loaded after bootout"
else
    record daemon_removed PASS "bootout and files removed"
fi
