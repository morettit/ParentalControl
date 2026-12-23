#!/usr/bin/env bash
# F4 on Linux: the Avalonia interface in a real X11 window on a virtual screen (Xvfb: nothing
# appears on the Windows desktop), the accessibility tree that Orca would receive over AT-SPI2,
# the keyboard focus moved with Tab and, when Orca is installed, what Orca says about it. The
# check of F0.4 (f0_avalonia.sh), on the interface itself.
# Usage, inside the lab distribution or a container: ui_check.sh <published interface directory> <results directory>
# The interface is published beforehand, on Windows or Linux:
#   dotnet publish src/UI.Avalonia/ParentalControl.UI.Avalonia.csproj -c Release -r linux-x64 --self-contained -o <directory>
# Packages: xvfb libice6 libsm6 libfontconfig1 at-spi2-core python3-gi gir1.2-atspi-2.0 x11-apps netpbm xdotool [orca]
set -u
APP_DIR="$(cd "$1" && pwd)"
OUT="$2"
HERE="$(cd "$(dirname "$0")" && pwd)"

if [ "${PC_LAB_PRIVATE_BUS:-0}" != 1 ]; then
    # A private session bus: the accessibility bus starts on demand inside it and ends with it.
    rm -rf "$OUT"
    mkdir -p "$OUT"
    # Without a login session (a CI runner) the accessibility bus has no runtime directory of its own.
    if [ -z "${XDG_RUNTIME_DIR:-}" ] || [ ! -w "${XDG_RUNTIME_DIR:-/nonexistent}" ]; then
        XDG_RUNTIME_DIR="$(mktemp -d)"
        export XDG_RUNTIME_DIR
    fi
    PC_LAB_PRIVATE_BUS=1 exec dbus-run-session -- bash "$0" "$APP_DIR" "$OUT"
fi

RESULTS="$OUT/results.txt"
TRANSCRIPT="$OUT/transcript.txt"
: > "$RESULTS"
: > "$TRANSCRIPT"
record() { printf '%-28s %-5s %s\n' "$1" "$2" "$3" | tee -a "$RESULTS"; }
DUMP() { python3 "$HERE/atspi_dump.py" "$@" 2>&1; }

APP="$APP_DIR/ParentalControl.UI"
# Without a screen: the screenshots of the documentation, with the sample data, as Linux draws them.
mkdir -p "$OUT/headless"
for tab in dashboard protezione cronologia impostazioni utenti manutenzione; do
    "$APP" --capture-ui --capture-tab "$tab" --ui-language it-IT --capture-output "$OUT/headless/ui-$tab.png" >> "$OUT/headless.log" 2>&1
done
"$APP" --capture-ui --capture-tab dashboard --ui-language it-IT --ui-theme dark \
    --capture-output "$OUT/headless/ui-dashboard-dark.png" >> "$OUT/headless.log" 2>&1
IMAGES="$(find "$OUT/headless" -name '*.png' -size +10k 2>/dev/null | wc -l)"
if [ "$IMAGES" -ge 7 ]; then record headless_capture PASS "$IMAGES images"; else record headless_capture FAIL "$IMAGES images; $(tail -2 "$OUT/headless.log" | tr '\n' ' ')"; fi

# WSLg exports its own display: the lab uses a virtual one, so no window reaches Windows.
unset WAYLAND_DISPLAY
export DISPLAY=:99
Xvfb "$DISPLAY" -screen 0 1280x800x24 -nolisten tcp > "$OUT/xvfb.log" 2>&1 &
XVFB=$!
for _ in $(seq 40); do xdotool getdisplaygeometry > /dev/null 2>&1 && break; sleep 0.25; done
if xdotool getdisplaygeometry > /dev/null 2>&1; then
    record virtual_display PASS "Xvfb $DISPLAY $(xdotool getdisplaygeometry)"
else
    record virtual_display FAIL "$(tail -2 "$OUT/xvfb.log" | tr '\n' ' ')"
    kill "$XVFB" 2>/dev/null
    exit 1
fi

# What Orca does when it starts: accessibility on, screen reader on.
for property in IsEnabled ScreenReaderEnabled; do
    dbus-send --session --print-reply --dest=org.a11y.Bus /org/a11y/bus \
        org.freedesktop.DBus.Properties.Set string:org.a11y.Status "string:$property" variant:boolean:true > /dev/null 2>&1
done
A11Y_BUS="$(dbus-send --session --print-reply=literal --dest=org.a11y.Bus /org/a11y/bus org.a11y.Bus.GetAddress 2>&1 | tr -d ' ')"
case "$A11Y_BUS" in unix:*) record accessibility_bus PASS "$A11Y_BUS" ;; *) record accessibility_bus FAIL "$A11Y_BUS" ;; esac

# The settings next to the interface, as in an extracted archive: the protection is not installed.
"$APP" --ui-language it-IT > "$OUT/app.log" 2>&1 &
APP_PID=$!
WINDOW="$(timeout 30 xdotool search --sync --onlyvisible --name ParentalControl 2>/dev/null | head -1)"
if [ -n "$WINDOW" ]; then
    sleep 2
    record window_opened PASS "X11 window $WINDOW, $(xdotool getwindowgeometry "$WINDOW" | tail -1 | tr -s ' ')"
else
    record window_opened FAIL "$(tail -3 "$OUT/app.log" | tr '\n' ' ')"
fi

xwd -root -silent | xwdtopnm 2>/dev/null | pnmtopng > "$OUT/x11-window.png" 2>/dev/null
SIZE="$(stat -c %s "$OUT/x11-window.png" 2>/dev/null || echo 0)"
if [ "$SIZE" -gt 10000 ]; then record x11_screenshot PASS "x11-window.png, $SIZE bytes"; else record x11_screenshot FAIL "$SIZE bytes"; fi

{ echo "\$ atspi_dump.py apps"; DUMP apps; } >> "$TRANSCRIPT"
DUMP tree ParentalControl > "$OUT/atspi-tree.txt"
TREE_STATUS=$?
{ echo "\$ atspi_dump.py tree ParentalControl"; cat "$OUT/atspi-tree.txt"; } >> "$TRANSCRIPT"
SUMMARY="$(tail -1 "$OUT/atspi-tree.txt")"
if [ "$TREE_STATUS" = 0 ]; then record atspi_tree PASS "$SUMMARY"; else record atspi_tree FAIL "$SUMMARY"; fi

# Orca announces the element that receives the focus: Tab must move it, and AT-SPI must report it.
FOCUS_PATH=""
ORCA=""
if [ -n "$WINDOW" ]; then
    xdotool windowfocus --sync "$WINDOW" 2>/dev/null
    # Orca without a voice: the speech client cannot start Speech Dispatcher and finds no sound
    # server, so nothing plays on the computer, while the debug file keeps every sentence.
    # Orca starts once a window has the focus: with no window manager, the X focus would be
    # PointerRoot and its key grab would fail (BadWindow); a desktop always focuses a window.
    if command -v orca > /dev/null; then
        record orca_version INFO "$(orca --version 2>/dev/null | head -1)"
        ORCA_ARGS=(--replace --debug-file "$OUT/orca-debug.txt")
        # Orca 51 dropped -u (its settings then go to the home of the account: a lab account).
        if orca --help 2>&1 | grep -q -- '--user-prefs'; then
            mkdir -p "$OUT/orca-settings"
            ORCA_ARGS+=(-u "$OUT/orca-settings")
        fi
        SPEECHD_CMD=/nonexistent/speech-dispatcher SPEECHD_ADDRESS=unix_socket:/nonexistent/speechd.sock \
            PULSE_SERVER=unix:/nonexistent/pulse orca "${ORCA_ARGS[@]}" > "$OUT/orca.log" 2>&1 &
        ORCA=$!
        for _ in $(seq 60); do grep -q "SPEECH OUTPUT" "$OUT/orca-debug.txt" 2>/dev/null && break; sleep 0.25; done
        sleep 1
    fi
    for step in 1 2 3 4 5; do
        xdotool key Tab
        sleep 0.6
        FOCUS="$(DUMP focus ParentalControl)"
        echo "Tab $step: $FOCUS" >> "$TRANSCRIPT"
        FOCUS_PATH="$FOCUS_PATH | ${FOCUS##*> }"
    done
    # The status bar is a polite live region (AutomationProperties.LiveSetting): its new text
    # should be read without moving the focus, as after "Aggiorna".
    { echo "\$ atspi_dump.py press ParentalControl Aggiorna"; DUMP press ParentalControl Aggiorna; } >> "$TRANSCRIPT"
    sleep 2
fi
# The focus indicator must be visible on the last element reached with Tab.
xwd -root -silent | xwdtopnm 2>/dev/null | pnmtopng > "$OUT/x11-window-focus.png" 2>/dev/null
STEPS="$(printf '%s' "$FOCUS_PATH" | tr '|' '\n' | grep -c '"[^"]')"
DISTINCT="$(printf '%s' "$FOCUS_PATH" | tr '|' '\n' | grep '"[^"]' | sort -u | wc -l)"
if [ "$STEPS" -ge 3 ] && [ "$DISTINCT" -ge 3 ]; then
    record focus_follows_tab PASS "${FOCUS_PATH# | }"
else
    record focus_follows_tab FAIL "${FOCUS_PATH# | }"
fi

# Orca first: it releases its key grab on the window, which must still exist (BadWindow otherwise).
# Orca may not end on SIGTERM while the application sends it events: then it is killed.
if [ -n "$ORCA" ]; then
    sleep 1
    kill "$ORCA" 2>/dev/null
    for _ in $(seq 20); do kill -0 "$ORCA" 2>/dev/null || break; sleep 0.25; done
    kill -9 "$ORCA" 2>/dev/null
    wait "$ORCA" 2>/dev/null
fi
kill "$APP_PID" 2>/dev/null
wait "$APP_PID" 2>/dev/null
if [ -n "$ORCA" ]; then
    grep -o "SPEECH OUTPUT: '[^']*'" "$OUT/orca-debug.txt" | sed "s/^SPEECH OUTPUT: //" > "$OUT/orca-speech.txt"
    { echo "Orca, what it would say:"; cat "$OUT/orca-speech.txt"; } >> "$TRANSCRIPT"
    # Orca 46 and 48 log "SPEECH: Not available", Orca 50 and later the failed connection.
    SILENCE="$(cat "$OUT/orca-debug.txt" "$OUT/orca.log" 2>/dev/null \
        | grep -m1 -oE "SPEECH: Not available|Failed to connect to Speech Dispatcher")"
    if [ -n "$SILENCE" ]; then
        record orca_without_sound PASS "$SILENCE"
    else
        record orca_without_sound FAIL "a speech server was available"
    fi
    MISSING=""
    # The first stops of Tab: the language, the navigation and the buttons of the state.
    for expected in Lingua Panoramica "Attiva la protezione" Aggiorna; do
        grep -q "$expected" "$OUT/orca-speech.txt" || MISSING="$MISSING '$expected'"
    done
    SPOKEN="$(grep -E "^'(Lingua|Panoramica|Attiva la protezione|Aggiorna)" "$OUT/orca-speech.txt" | tr '\n' ' ')"
    if [ -z "$MISSING" ]; then
        record orca_announces_focus PASS "$SPOKEN"
    elif [ -z "$SPOKEN" ] && grep -q '^focus_follows_tab .* PASS ' "$RESULTS"; then
        record orca_announces_focus FAIL "AT-SPI reports the focus, Orca says nothing: it ignores the application (AvaloniaUI/Avalonia#22697)"
    else
        record orca_announces_focus FAIL "missing:$MISSING; $SPOKEN"
    fi
    # The selected language, as Orca 46 still reads it (AvaloniaUI/Avalonia#22251).
    if grep -q Italiano "$OUT/orca-speech.txt"; then
        record orca_reads_combo_values PASS "Italiano"
    else
        record orca_reads_combo_values FAIL "not read: 'Italiano' (AvaloniaUI/Avalonia#22251)"
    fi
    if grep -q "Stato della protezione aggiornato" "$OUT/orca-speech.txt"; then
        record orca_announces_status PASS "Stato della protezione aggiornato."
    else
        record orca_announces_status FAIL "the new text of the status bar, a polite live region, was not read"
    fi
    # A selected item read as its type ("LanguageDefinition { ... }") instead of its text.
    RAW_OBJECTS="$(grep -E "\{ .* = .* \}|ParentalControl\.UI\." "$OUT/orca-speech.txt" | tr '\n' ' ')"
    if [ -z "$RAW_OBJECTS" ]; then record orca_no_object_text PASS "no record read as text"; else record orca_no_object_text FAIL "$RAW_OBJECTS"; fi
    # Layout containers read by their class name (AvaloniaUI/Avalonia#23248): counted, not failed.
    # Orca 46 says "Grid panel.", Orca 48 "Border" or "StackPanel <text> panel", Orca 50 "Grid".
    NOISE="$(grep -cE "^'(Panel|Border|Grid|StackPanel|DockPanel|WrapPanel|ScrollContentPresenter|ContentPresenter|VisualLayerManager|ContentControl|DataValidationErrors)([ .']|$)" "$OUT/orca-speech.txt")"
    record orca_layout_noise INFO "$NOISE sentences name a layout container (AvaloniaUI/Avalonia#23248)"
    # The debug file is large and holds paths of this computer: only the sentences are kept.
    rm -f "$OUT/orca-debug.txt"
    rm -rf "$OUT/orca-settings"
else
    record orca_announces_focus SKIP "orca is not installed"
fi
kill "$XVFB" 2>/dev/null
wait "$XVFB" 2>/dev/null
echo "summary: $(grep -c ' PASS ' "$RESULTS") pass, $(grep -c ' FAIL ' "$RESULTS") fail" | tee -a "$TRANSCRIPT"
