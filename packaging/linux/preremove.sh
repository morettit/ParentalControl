#!/bin/sh
# Before the files of the package go away (prerm of the .deb, %preun of the .rpm): the removal
# takes the protection away first, so that the DNS, nftables, the browser policies and /etc/hosts
# are as before. An update calls this script too and keeps the protection running.
set -e
case "$1" in
    # remove: the .deb; 0: no version of the .rpm is left.
    remove | 0) ;;
    *) exit 0 ;;
esac
if [ -d /run/systemd/system ] && [ -x /opt/parentalcontrol/ParentalControl ]; then
    # As the service scripts of Debian do, a failure does not block the removal: its messages say
    # what is left to take back.
    /opt/parentalcontrol/ParentalControl --uninstall-service \
        || echo "ParentalControl could not take back all its changes: see the messages above." >&2
fi
exit 0
