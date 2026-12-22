#!/usr/bin/env bash
# Starts the CLI of a release archive as someone who has just unpacked it, on the processor it is
# for (D12 of the Linux and macOS plan): the help, then a database of its own, which loads the
# SQLite library next to the program. On macOS the program and the library must first be built for
# this processor and carry a valid signature: Apple silicon refuses them otherwise, while an Intel
# Mac, or Rosetta, would hide the fault.
# Usage: smoke-test-cli.sh <archive of the CLI, .tar.gz>
set -euo pipefail

archive="$1"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

tar -xzf "$archive" -C "$work"
cli="$(echo "$work"/ParentalControl-CLI-*)"
program="$cli/ParentalControl"
if [[ ! -x "$program" ]]; then
  echo "$(basename "$archive") has no program ParentalControl in a folder ParentalControl-CLI-*." >&2
  exit 1
fi

if [[ "$(uname -s)" == Darwin ]]; then
  for file in "$program" "$cli"/lib*.dylib; do
    codesign --verify --strict "$file"
    built_for="$(lipo -archs "$file")"
    if [[ "$built_for" != "$(uname -m)" ]]; then
      echo "$(basename "$file") is built for $built_for, not for $(uname -m)." >&2
      exit 1
    fi
  done
fi

help="$("$program" --help)"
if [[ -z "$help" ]]; then
  echo "ParentalControl --help printed nothing." >&2
  exit 1
fi

# Settings beside the program, as in a folder that is not installed: only the database leaves the
# folders of the system, the rest comes from the defaults inside the program.
database="$work/data/tracking.db"
printf '{"ParentalControl": {"Tracking": {"DatabasePath": "%s"}}}\n' "$database" > "$cli/appsettings.json"
"$program" --integrity-check
if [[ ! -s "$database" ]]; then
  echo "ParentalControl --integrity-check did not create $database." >&2
  exit 1
fi

echo "$(basename "$archive"): the program and SQLite start on $(uname -s) $(uname -m)."
