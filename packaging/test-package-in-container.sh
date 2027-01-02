#!/usr/bin/env bash
# Run by test-linux-packages.sh as root in a throwaway container. Never run it directly.
set -euo pipefail
set -x

fail() { echo "FAILED: $*" >&2; exit 1; }
as_user() { chroot --userspec=1000:1000 / env HOME=/home/dev PATH="/home/dev/.local/bin:/usr/local/bin:/usr/bin:/bin" "$@"; }
# Everything godman manages, with contents. A package action must leave it identical.
# Bash globs, because the openSUSE images have no find.
shopt -s globstar dotglob nullglob
managed() {
  local file
  for file in /usr/local/lib/godman/** /usr/local/bin/** /usr/local/share/applications/** /home/dev/** /root/.config/godman/**; do
    if [ -f "$file" ]; then sha256sum "$file"; fi
  done
}

if command -v apt-get; then
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -q
  install_package() { apt-get install -qy "/work/$1"/godman_*.deb; }
  remove_package() { apt-get purge -qy godman; }
  installed() { dpkg-query -W -f '${Version}' godman; }
elif command -v dnf; then
  install_package() { dnf install -y "/work/$1"/godman-*.rpm; }
  remove_package() { dnf remove -y godman; }
  installed() { rpm -q --qf '%{VERSION}' godman; }
else
  install_package() { zypper --non-interactive install --allow-unsigned-rpm "/work/$1"/godman-*.rpm; }
  remove_package() { zypper --non-interactive remove godman; }
  installed() { rpm -q --qf '%{VERSION}' godman; }
fi

install_package old
[ "$(installed)" = 0.0.1 ] || fail "the old version is not installed"
mkdir -p /home/dev && chown 1000:1000 /home/dev

archive=/work/Godot_v9.9.1-stable_linux.x86_64.zip
godman install --version 9.9.1 --archive "$archive" --scope Global --activate
as_user godman install --version 9.9.1 --archive "$archive" --activate
before=$(managed)
[[ "$before" == */usr/local/lib/godman/*/home/dev/.local/share/godman/* ]] || fail "the test does not see the builds"

install_package new
[ "$(installed)" != 0.0.1 ] || fail "the upgrade did not happen"
[ "$(managed)" = "$before" ] || fail "the upgrade changed the Godot builds"
as_user godman list | grep -q 9.9.1 || fail "the builds are not listed after the upgrade"

# A wrong OpenSSL or missing certificates would fail before the server can answer 404.
url=https://github.com/jame581/GodotManager/releases/download/none/none.zip
(as_user godman install --version 9.9.2 --url "$url" 2>&1 || true) | tee /tmp/https
grep -q 404 /tmp/https || fail "HTTPS does not work"

# A copy from the install script comes first on the user's PATH.
as_user godman doctor | tee /tmp/doctor
if grep -q "More than one godman" /tmp/doctor; then fail "doctor sees a second copy that is not there"; fi
as_user cp /usr/bin/godman /home/dev/.local/bin/godman
as_user godman doctor | tee /tmp/doctor
grep -q "More than one godman" /tmp/doctor || fail "doctor does not report the second copy"
before=$(managed)

remove_package
[ ! -e /usr/bin/godman ] || fail "the package left its binary behind"
[ "$(managed)" = "$before" ] || fail "removing the package changed the Godot builds"
[ "$(/usr/local/bin/godot hello)" = hello ] || fail "the global Godot no longer starts"
[ "$(as_user godot hello)" = hello ] || fail "the user's Godot no longer starts"
echo PASSED
