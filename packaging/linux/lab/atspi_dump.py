#!/usr/bin/env python3
"""F0.4 on Linux: what a screen reader such as Orca receives over AT-SPI2.

Usage: atspi_dump.py apps                    the applications registered on the accessibility bus
       atspi_dump.py tree <application>      the tree of the application, then a summary line
       atspi_dump.py focus <application>     the element that has the keyboard focus
       atspi_dump.py press <application> <name> [role]
                                             presses the element with that name, as a screen reader does
The application is matched by a case-insensitive part of its name, the element by its whole name.
"""
import sys
import time

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi  # noqa: E402


def applications():
    desktop = Atspi.get_desktop(0)
    for index in range(desktop.get_child_count()):
        app = desktop.get_child_at_index(index)
        if app is not None:
            yield app


def find_application(part, attempts=30):
    for _ in range(attempts):
        for app in applications():
            if part.lower() in (app.get_name() or "").lower():
                return app
        time.sleep(0.5)
    return None


def walk(node, depth=0):
    yield node, depth
    for index in range(node.get_child_count()):
        child = node.get_child_at_index(index)
        if child is not None:
            yield from walk(child, depth + 1)


def has_state(node, state):
    return node.get_state_set().contains(state)


def has_real_name(node):
    # Avalonia falls back on the class name ("Button", "Border") and marks real names with this attribute.
    return (node.get_attributes() or {}).get("explicit-name") == "true" and bool((node.get_name() or "").strip())


def describe(node):
    return f'{node.get_role_name()} "{node.get_name() or ""}"'


def press(app, name, role=None, attempts=30):
    # The first element with that name, and that role if given, that has an action: a button, a
    # check box, a page.
    for _ in range(attempts):
        for node, _ in walk(app):
            if (node.get_name() or "") != name or node.get_role_name().startswith("label"):
                continue
            if role is not None and node.get_role_name() != role:
                continue
            if Atspi.Action.get_n_actions(node) < 1:
                continue
            # Described before pressing: the element may leave the tree with the page it opens.
            pressed_node = describe(node)
            pressed = Atspi.Action.do_action(node, 0)
            print(f"pressed {pressed_node}")
            return 0 if pressed else 1
        time.sleep(0.5)
    print(f"nothing named {name!r} can be pressed")
    return 1


def main(argv):
    if argv[1:2] == ["apps"]:
        names = [app.get_name() for app in applications()]
        print(f"applications: {names}")
        return 0
    if len(argv) < 3 or argv[1] not in ("tree", "focus", "press") or (argv[1] == "press" and len(argv) < 4):
        print(__doc__)
        return 2
    app = find_application(argv[2])
    if app is None:
        print(f"no application matching {argv[2]!r}")
        return 1
    if argv[1] == "press":
        return press(app, argv[3], argv[4] if len(argv) > 4 else None)
    if argv[1] == "focus":
        focused = [node for node, _ in walk(app) if has_state(node, Atspi.StateType.FOCUSED)]
        print("focus: " + (" > ".join(describe(node) for node in focused) or "none"))
        return 0
    focusable = 0
    unnamed = []
    for node, depth in walk(app):
        is_focusable = has_state(node, Atspi.StateType.FOCUSABLE)
        if is_focusable:
            focusable += 1
            if not has_real_name(node):
                unnamed.append(describe(node))
        print(f"{'  ' * depth}{describe(node)}{' [focusable]' if is_focusable else ''}")
    print(f"focusable elements: {focusable}; focusable without a name: {len(unnamed)} {', '.join(unnamed)}")
    return 0 if focusable and not unnamed else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
