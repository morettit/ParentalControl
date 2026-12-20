#!/bin/sh
# After the files of the package are gone (postrm of the .deb, %postun of the .rpm): systemd
# forgets the unit. A purge of the .deb also deletes the settings, the history and the downloaded
# lists; a plain removal keeps them, and so does the removal of the .rpm.
set -e
if [ -d /run/systemd/system ]; then
    systemctl daemon-reload > /dev/null 2>&1 || true
fi
if [ "$1" = purge ]; then
    rm -rf /etc/parentalcontrol /var/lib/parentalcontrol /var/cache/parentalcontrol
fi
exit 0
