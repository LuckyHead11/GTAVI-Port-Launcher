#!/usr/bin/env bash
# Build Linux release packages for ViceLauncher:
#   - dist/ViceLauncher-<version>-linux-x86_64.tar.gz   (portable archive)
#   - dist/ViceLauncher-<version>-linux-x86_64.AppImage (single-file AppImage)
#   - dist/ViceLauncher-<version>-linux-x86_64-SHA256SUMS.txt
#
# Usage:
#   ./scripts/build-linux.sh [--version 1.0.3] [--out dist] [--tarball-only] [--fetch-appimagetool]
set -euo pipefail

APP_ID="io.github.luckyhead11.ViceLauncher"
HERE="$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")/.." && pwd)"
OUT_DIR="$HERE/dist"
VERSION=""
TARBALL_ONLY=0
FETCH_APPIMAGETOOL=0

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version)
            VERSION="${2#v}"
            shift 2
            ;;
        --out)
            OUT_DIR="$2"
            shift 2
            ;;
        --tarball-only)
            TARBALL_ONLY=1
            shift
            ;;
        --fetch-appimagetool)
            FETCH_APPIMAGETOOL=1
            shift
            ;;
        -h|--help)
            sed -n '2,10p' "$0"
            exit 0
            ;;
        *)
            echo "Unknown option: $1" >&2
            exit 2
            ;;
    esac
done

if [[ -z "$VERSION" ]]; then
    VERSION="$(sed -n 's:.*<Version>\([0-9][0-9.]*\)</Version>.*:\1:p' "$HERE/ViceLauncher.csproj" | head -n 1)"
    VERSION="${VERSION:-1.0.3}"
fi

mkdir -p "$OUT_DIR"
OUT_DIR="$(cd "$OUT_DIR" && pwd)"

STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

copy_payload() {
    local dest="$1"
    mkdir -p "$dest/linux" "$dest/Recipes"
    cp -a "$HERE/vicelauncher" "$HERE/install-linux.sh" "$HERE/logo.png" "$HERE/LICENSE" "$HERE/README.md" "$dest/"
    # The runner catalogue and the known-build list come from the repository root.
    cp -a "$HERE/runners.json" "$HERE/game-builds.json" "$dest/"
    cp -a "$HERE/Recipes/"*.json "$dest/Recipes/"
    cp -a "$HERE/linux/vicelauncher" "$dest/linux/"
    find "$dest/linux" -type d -name '__pycache__' -exec rm -rf {} +
    find "$dest/linux" -type f -name '*.py[cod]' -delete
    printf '%s\n' "$VERSION" > "$dest/VERSION"
    chmod +x "$dest/vicelauncher" "$dest/install-linux.sh"
}

# 1. Portable tarball
PKG_NAME="ViceLauncher-${VERSION}-linux-x86_64"
TAR_STAGE="$STAGE/$PKG_NAME"
copy_payload "$TAR_STAGE"
TAR_OUT="$OUT_DIR/${PKG_NAME}.tar.gz"
tar -C "$STAGE" -czf "$TAR_OUT" "$PKG_NAME"
echo "Built tarball:  $TAR_OUT"

# 2. AppImage
APPIMAGE_OUT="$OUT_DIR/${PKG_NAME}.AppImage"
if [[ "$TARBALL_ONLY" -eq 0 ]]; then
    APPIMAGETOOL="${APPIMAGETOOL:-}"
    if [[ -z "$APPIMAGETOOL" ]]; then
        APPIMAGETOOL="$(command -v appimagetool || true)"
    fi
    if [[ -z "$APPIMAGETOOL" && "$FETCH_APPIMAGETOOL" -eq 1 ]]; then
        APPIMAGETOOL="$STAGE/appimagetool-x86_64.AppImage"
        echo "Downloading appimagetool…"
        curl -fsSL -o "$APPIMAGETOOL" \
            "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
        chmod +x "$APPIMAGETOOL"
    fi

    if [[ -z "$APPIMAGETOOL" ]]; then
        echo "appimagetool not found; pass --fetch-appimagetool, set APPIMAGETOOL, or pass --tarball-only." >&2
        exit 1
    fi

    APPDIR="$STAGE/ViceLauncher.AppDir"
    PAYLOAD="$APPDIR/usr/share/vicelauncher"
    copy_payload "$PAYLOAD"
    rm -f "$PAYLOAD/install-linux.sh"

    cp -f "$HERE/logo.png" "$APPDIR/$APP_ID.png"
    ln -sf "$APP_ID.png" "$APPDIR/.DirIcon"

    cat > "$APPDIR/$APP_ID.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=ViceLauncher
GenericName=GTA VI port launcher
Comment=Install and run the public GTA VI PC port projects, with Proton for Windows builds
Exec=vicelauncher
Icon=$APP_ID
Terminal=false
Categories=Game;
Keywords=GTA;Proton;Wine;launcher;
StartupNotify=true
StartupWMClass=$APP_ID
EOF
    if command -v desktop-file-validate >/dev/null 2>&1; then
        desktop-file-validate "$APPDIR/$APP_ID.desktop"
    fi

    cat > "$APPDIR/AppRun" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
HERE="$(dirname "$(readlink -f "$0")")"
APP="$HERE/usr/share/vicelauncher/vicelauncher"

# Headless CLI flags do not require GTK 4.
for arg in "$@"; do
    case "$arg" in
        --selftest|--purge|--list-protons|--version|--help|-h)
            exec python3 "$APP" "$@"
            ;;
    esac
done

if ! python3 -c 'import gi; gi.require_version("Gtk", "4.0"); from gi.repository import Gtk; assert (Gtk.get_major_version(), Gtk.get_minor_version()) >= (4, 10)' 2>/dev/null; then
    MSG="ViceLauncher needs Python 3 with PyGObject and GTK 4.10+.

Install them for your distribution:
  Fedora:        sudo dnf install python3-gobject gtk4
  Debian/Ubuntu: sudo apt install python3-gi gir1.2-gtk-4.0
  Arch:          sudo pacman -S python-gobject gtk4"
    echo "$MSG" >&2
    if command -v zenity >/dev/null 2>&1; then
        zenity --error --title="ViceLauncher" --text="$MSG" 2>/dev/null || true
    elif command -v kdialog >/dev/null 2>&1; then
        kdialog --error "$MSG" --title "ViceLauncher" 2>/dev/null || true
    fi
    exit 1
fi

exec python3 "$APP" "$@"
EOF
    chmod +x "$APPDIR/AppRun"

    ARCH=x86_64 "$APPIMAGETOOL" --appimage-extract-and-run --no-appstream "$APPDIR" "$APPIMAGE_OUT"
    chmod +x "$APPIMAGE_OUT"
    echo "Built AppImage: $APPIMAGE_OUT"
fi

# 3. Checksums
SUMS="$OUT_DIR/${PKG_NAME}-SHA256SUMS.txt"
(
    cd "$OUT_DIR"
    files=("${PKG_NAME}.tar.gz")
    [[ -f "${PKG_NAME}.AppImage" ]] && files+=("${PKG_NAME}.AppImage")
    sha256sum "${files[@]}" > "$SUMS"
)
echo "Wrote checksums: $SUMS"
cat "$SUMS"
