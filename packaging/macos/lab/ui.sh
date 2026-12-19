#!/bin/bash
# Scenario "ui" (F0.4 on macOS): the Avalonia prototype of the Overview page on a real Mac.
. "$(dirname "$0")/common.sh"
init_scenario ui
APP_DIR=/tmp/pc-lab-ui
case "$(uname -m)" in arm64) RID=osx-arm64 ;; *) RID=osx-x64 ;; esac

if capture run_with_timeout 600 dotnet publish "$SHARED/avalonia/PcLab.Panoramica.csproj" -c Release -r "$RID" \
    --self-contained -o "$APP_DIR" > /dev/null; then
    record publish PASS "$RID, $(du -sh "$APP_DIR" | cut -f1)"
else
    record publish FAIL "$(tail -4 "$TRANSCRIPT" | tr '\n' ' ')"
    exit 0
fi
APP="$APP_DIR/PcLab.Panoramica"
record signature INFO "$(codesign -dv "$APP" 2>&1 | grep -E 'Signature|flags' | tr '\n' ' ')"

# Images without a screen, in both themes and four languages.
if capture run_with_timeout 120 "$APP" --capture "$DIR/headless" > /dev/null; then
    record headless_capture PASS "$(find "$DIR/headless" -name '*.png' | wc -l | tr -d ' ') images"
else
    record headless_capture FAIL "$(tail -3 "$TRANSCRIPT" | tr '\n' ' ')"
fi

# What screen readers receive: names and roles of every element.
run_with_timeout 120 "$APP" --accessibility it-IT > "$DIR/accessibility-it.txt" 2>&1
STATUS=$?
SUMMARY="$(tail -1 "$DIR/accessibility-it.txt")"
if [ "$STATUS" -eq 0 ]; then record accessibility_tree PASS "$SUMMARY"; else record accessibility_tree FAIL "exit $STATUS: $SUMMARY"; fi

# The real window, drawn by the macOS backend, renders itself to a file and closes.
OUTPUT="$(capture run_with_timeout 90 "$APP" --snapshot "$DIR/window.png" 5000)"
if [ -s "$DIR/window.png" ]; then
    record real_window_snapshot PASS "$(oneline "$OUTPUT")"
else
    record real_window_snapshot FAIL "$(oneline "$OUTPUT")"
fi

# The screen while the real window is open, and what the macOS accessibility API exposes.
"$APP" > "$DIR/app.log" 2>&1 &
APP_PID=$!
sleep 8
if screencapture -x "$DIR/screen-with-app.png" && [ -s "$DIR/screen-with-app.png" ]; then
    record screen_with_window PASS "$(stat -f%z "$DIR/screen-with-app.png") bytes"
else
    record screen_with_window FAIL "no screen capture"
fi
AX="$(capture run_with_timeout 30 osascript -e "tell application \"System Events\" to get {role description, name} of every UI element of window 1 of (first process whose unix id is $APP_PID)")"
record macos_accessibility INFO "$(oneline "$AX")"
kill "$APP_PID" 2>/dev/null

# Small copies for the log: the artifacts need a signed-in download.
for image in window screen-with-app; do
    [ -s "$DIR/$image.png" ] && sips -s format jpeg -s formatOptions 50 -Z 1000 "$DIR/$image.png" --out "$DIR/$image.jpg" > /dev/null 2>&1
done
