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
# The tree VoiceOver reads, then the focus moved with Tab, through System Events.
AX="$(capture run_with_timeout 120 osascript "$LAB/ax_dump.applescript" "$APP_PID" 5)"
printf '%s\n' "$AX" > "$DIR/ax-tree.txt"
record macos_ax_elements INFO "$(printf '%s\n' "$AX" | grep -c '^AX') elements in the window"
MISSING=""
for expected in Tema Lingua Aggiorna Disattiva; do
    printf '%s\n' "$AX" | grep -v -e '^focus' -e '^AXStaticText' | grep -qw -- "$expected" || MISSING="$MISSING $expected"
done
if [ -z "$MISSING" ]; then
    record macos_ax_named_controls PASS "Tema, Lingua, Aggiorna and Disattiva have a name"
else
    record macos_ax_named_controls FAIL "no name for:$MISSING"
fi
NOISE="$(printf '%s\n' "$AX" | grep -cE '^AXGroup \| (WindowChrome|Panel|Border|Grid|StackPanel|DockPanel|WrapPanel|ContentControl|ContentPresenter|ScrollContentPresenter|VisualLayerManager|DataValidationErrors) ')"
record macos_ax_layout_noise INFO "$NOISE groups named by their class (AvaloniaUI/Avalonia#22786)"
FOCUS="$(printf '%s\n' "$AX" | grep '^focus' | sed 's/^focus [0-9]*: //' | tr '\n' ';')"
if [ "$(printf '%s\n' "$AX" | grep '^focus' | grep -cE 'Tema|Lingua|Panoramica|Aggiorna|Disattiva')" -ge 3 ]; then
    record macos_focus_follows_tab PASS "$(oneline "$FOCUS")"
else
    record macos_focus_follows_tab FAIL "$(oneline "$FOCUS")"
fi
kill "$APP_PID" 2>/dev/null

# Small copies for the log: the artifacts need a signed-in download.
for image in window screen-with-app; do
    [ -s "$DIR/$image.png" ] && sips -s format jpeg -s formatOptions 50 -Z 1000 "$DIR/$image.png" --out "$DIR/$image.jpg" > /dev/null 2>&1
done
