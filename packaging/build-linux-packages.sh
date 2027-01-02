#!/usr/bin/env bash
# Usage: build-linux-packages.sh <godman binary> <version> <output folder>
# Wraps the published binary, unchanged, in a .deb and an .rpm. Needs dpkg-deb and rpmbuild.
# Services/UpdateCommand.cs builds download links from these file names: change them together.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
binary=$(realpath "$1")
version=$2
mkdir -p "$3"
out=$(realpath "$3")
# Both formats sort 1.5.0~beta1 before 1.5.0, and neither accepts the hyphen here.
package_version=${version/-/\~}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# --- .deb ---
deb=$work/deb
install -Dm 755 "$binary" "$deb/usr/bin/godman"
mkdir -p "$deb/DEBIAN" "$deb/usr/share/doc/godman"
{
  echo "Source: https://github.com/jame581/GodotManager"
  echo
  cat "$root/LICENSE"
  echo
  echo "The embedded Godot logo is by Andrea Calabró, licensed CC BY 4.0."
} > "$deb/usr/share/doc/godman/copyright"
chmod 644 "$deb/usr/share/doc/godman/copyright"
cat > "$deb/DEBIAN/control" <<CONTROL
Package: godman
Version: $package_version
Architecture: amd64
Maintainer: Jan Mesarč <jame581@users.noreply.github.com>
Installed-Size: $(du -sk "$deb/usr" | cut -f1)
Depends: libc6 (>= 2.34), libssl3t64 | libssl3, ca-certificates
Section: devel
Priority: optional
Homepage: https://github.com/jame581/GodotManager
Description: Install, manage, and activate Godot Engine builds
 godman is a console and TUI tool to install, manage, and activate Godot Engine
 builds (Standard and .NET), for one user or for everyone on the machine.
CONTROL
# xz rather than the newer default, zstd, which older dpkg versions cannot read.
dpkg-deb --root-owner-group -Zxz --build "$deb" "$out/godman_${version}_amd64.deb"

# --- .rpm ---
mkdir -p "$work/rpm/SOURCES"
tar -czf "$work/rpm/SOURCES/godman-linux-x64-$package_version.tar.gz" -C "$(dirname "$binary")" "$(basename "$binary")"
cp "$root/LICENSE" "$work/rpm/SOURCES/"
# --nodeps: on Debian and Ubuntu rpmbuild cannot see what dpkg installed.
rpmbuild -bb --nodeps --quiet --define "_topdir $work/rpm" --define "_version $package_version" \
  "$root/packaging/rpm/godman.spec"
cp "$work"/rpm/RPMS/x86_64/godman-*.rpm "$out/godman-$version-1.x86_64.rpm"
