#!/bin/bash
# Scenario "interface" (F4 on macOS): the Avalonia interface on a real Mac. The screenshots of the
# documentation drawn without a screen, the real window and the screen while it is open, what the
# accessibility API of macOS exposes to VoiceOver and the focus moved with Tab: the checks of the
# prototype (ui.sh) on the interface itself.
. "$(dirname "$0")/common.sh"
init_scenario interface
APP_DIR=/tmp/pc-lab-interface
REPO="$(cd "$LAB/../../.." && pwd)"
case "$(uname -m)" in arm64) RID=osx-arm64 ;; *) RID=osx-x64 ;; esac

if capture run_with_timeout 900 dotnet publish "$REPO/src/UI.Avalonia/ParentalControl.UI.Avalonia.csproj" -c Release \
    -r "$RID" --self-contained -o "$APP_DIR" > /dev/null; then
    record publish PASS "$RID, $(du -sh "$APP_DIR" | cut -f1)"
else
    record publish FAIL "$(tail -4 "$TRANSCRIPT" | tr '\n' ' ')"
    exit 0
fi
APP="$APP_DIR/ParentalControl.UI"

# Without a screen: the screenshots of the documentation, with the sample data.
mkdir -p "$DIR/headless"
for tab in dashboard protezione cronologia impostazioni utenti manutenzione; do
    capture run_with_timeout 120 "$APP" --capture-ui --capture-tab "$tab" --ui-language it-IT \
        --capture-output "$DIR/headless/ui-$tab.png" > /dev/null
done
capture run_with_timeout 120 "$APP" --capture-ui --capture-tab dashboard --ui-language it-IT --ui-theme dark \
    --capture-output "$DIR/headless/ui-dashboard-dark.png" > /dev/null
IMAGES="$(find "$DIR/headless" -name '*.png' -size +10k | wc -l | tr -d ' ')"
if [ "$IMAGES" -ge 7 ]; then record headless_capture PASS "$IMAGES images"; else record headless_capture FAIL "$IMAGES images"; fi

# The real window, with the settings next to it as in an extracted archive: no protection here.
"$APP" --ui-language it-IT > "$DIR/app.log" 2>&1 &
APP_PID=$!
sleep 10
if kill -0 "$APP_PID" 2>/dev/null; then
    record real_window_running PASS "pid $APP_PID"
else
    record real_window_running FAIL "$(tail -3 "$DIR/app.log" | tr '\n' ' ')"
fi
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
for expected in Lingua Guida Panoramica Protezione Utenti Cronologia Impostazioni; do
    printf '%s\n' "$AX" | grep -v -e '^focus' -e '^AXStaticText' | grep -qw -- "$expected" || MISSING="$MISSING $expected"
done
if [ -z "$MISSING" ]; then
    record macos_ax_named_controls PASS "Lingua, Guida and the five pages have a name"
else
    record macos_ax_named_controls FAIL "no name for:$MISSING"
fi
# An entry read as the name of its class instead of its text.
RAW="$(printf '%s\n' "$AX" | grep -c 'ParentalControl\.UI\.')"
if [ "$RAW" -eq 0 ]; then record macos_ax_no_class_names PASS "no entry read as a class"; else record macos_ax_no_class_names FAIL "$RAW entries read as a class"; fi
NOISE="$(printf '%s\n' "$AX" | grep -cE '^AXGroup \| (WindowChrome|Panel|Border|Grid|StackPanel|DockPanel|WrapPanel|ContentControl|ContentPresenter|ScrollContentPresenter|VisualLayerManager|DataValidationErrors) ')"
record macos_ax_layout_noise INFO "$NOISE groups named by their class (AvaloniaUI/Avalonia#22786)"
# The application menu: the items of the system in the language of the interface, without the
# English ones and the "About Avalonia" that Avalonia adds (A10).
MENU="$(capture run_with_timeout 60 osascript -e "tell application \"System Events\" to get name of every menu item of menu 1 of menu bar item 2 of menu bar 1 of (first process whose unix id is $APP_PID)")"
if [ -z "$MENU" ]; then
    record macos_app_menu FAIL "no application menu"
elif printf '%s' "$MENU" | grep -qE 'About Avalonia|Hide Others|Show All|Quit'; then
    record macos_app_menu FAIL "$(oneline "$MENU")"
elif printf '%s' "$MENU" | grep -q 'Nascondi altre' && printf '%s' "$MENU" | grep -q 'Esci da ParentalControl'; then
    record macos_app_menu PASS "$(oneline "$MENU")"
else
    record macos_app_menu FAIL "$(oneline "$MENU")"
fi
FOCUS="$(printf '%s\n' "$AX" | grep '^focus' | sed 's/^focus [0-9]*: //' | tr '\n' ';')"
if [ "$(printf '%s\n' "$AX" | grep '^focus' | grep -cE 'Lingua|Panoramica|Protezione|Cronologia|Impostazioni|Attiva')" -ge 3 ]; then
    record macos_focus_follows_tab PASS "$(oneline "$FOCUS")"
else
    record macos_focus_follows_tab FAIL "$(oneline "$FOCUS")"
fi
# The actions of that menu: Hide asks NSApplication through the runtime of Objective-C, Quit closes
# the interface through Avalonia.
PROCESS="(first process whose unix id is $APP_PID)"
capture run_with_timeout 30 osascript -e "tell application \"System Events\" to click menu item \"Nascondi ParentalControl\" of menu 1 of menu bar item 2 of menu bar 1 of $PROCESS" > /dev/null
sleep 2
VISIBLE="$(capture run_with_timeout 30 osascript -e "tell application \"System Events\" to get visible of $PROCESS")"
if [ "$VISIBLE" = false ]; then record macos_menu_hide PASS "the interface is hidden"; else record macos_menu_hide FAIL "visible: $VISIBLE"; fi
capture run_with_timeout 30 osascript -e "tell application \"System Events\" to set visible of $PROCESS to true" \
    -e "tell application \"System Events\" to set frontmost of $PROCESS to true" > /dev/null
sleep 2
capture run_with_timeout 30 osascript -e "tell application \"System Events\" to click menu item \"Esci da ParentalControl\" of menu 1 of menu bar item 2 of menu bar 1 of $PROCESS" > /dev/null
for _ in $(seq 15); do kill -0 "$APP_PID" 2>/dev/null || break; sleep 1; done
if kill -0 "$APP_PID" 2>/dev/null; then
    record macos_menu_quit FAIL "still running after 15 s"
    kill "$APP_PID" 2>/dev/null
else
    record macos_menu_quit PASS "the interface quit"
fi

# Small copies for the log: the artifacts need a signed-in download.
for image in screen-with-app headless/ui-dashboard headless/ui-dashboard-dark; do
    [ -s "$DIR/$image.png" ] && sips -s format jpeg -s formatOptions 50 -Z 1000 "$DIR/$image.png" \
        --out "$DIR/$(basename "$image").jpg" > /dev/null 2>&1
done