#!/usr/bin/env bash
# Removes what the Linux launcher installed for this user:
#   - the ~/.local/bin/vicelauncher symlink, the desktop entry and the icon
#   - with --purge, also the settings, caches and the ports it installed
#
#   ./uninstall-linux.sh
#   ./uninstall-linux.sh --purge
#
# For a package install (deb/rpm) use the package manager instead: apt remove vicelauncher,
# dnf remove vicelauncher. This script is for the tarball, the AppImage and a git checkout.
set -euo pipefail

HERE="$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")" && pwd)"
exec "$HERE/install-linux.sh" --uninstall "$@"
