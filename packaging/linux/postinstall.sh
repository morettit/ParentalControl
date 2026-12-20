#!/bin/sh
# After the package is installed or updated (postinst of the .deb, %post of the .rpm): systemd
# reads the unit again and a protection that was running starts the new program. The package
# never turns the protection on by itself: the parents do.
set -e
if [ -d /run/systemd/system ]; then
    systemctl daemon-reload > /dev/null 2>&1 || true
    systemctl try-restart parentalcontrol.service > /dev/null 2>&1 || true
    if ! systemctl is-enabled --quiet parentalcontrol.service 2> /dev/null; then
        echo "ParentalControl is installed. To turn the protection on: sudo parentalcontrol --install-service"
    fi
fi
exit 0
