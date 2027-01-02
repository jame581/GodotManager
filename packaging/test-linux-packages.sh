#!/usr/bin/env bash
# Usage: test-linux-packages.sh <godman binary> <package folder> <version> [image...]
# Installs, upgrades and removes the packages in a container of each distribution.
set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
binary=$(realpath "$1")
packages=$(realpath "$2")
version=$3
shift 3
images=("$@")
if [ ${#images[@]} -eq 0 ]; then
  images=(ubuntu:22.04 ubuntu:24.04 ubuntu:26.04 debian:12 debian:13
    fedora:43 fedora:44 almalinux:9 almalinux:10 opensuse/leap:16.0 opensuse/tumbleweed)
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/new" "$work/old" "$work/logs"
cp "$packages/godman_${version}_amd64.deb" "$packages/godman-$version-1.x86_64.rpm" "$work/new/"
# The version to upgrade from: the same binary, so only the package manager's part differs.
"$here/build-linux-packages.sh" "$binary" 0.0.1 "$work/old" > /dev/null
cp "$here/test-package-in-container.sh" "$work/"
# A zip that holds a "Godot" which echoes its arguments.
python3 - "$work/Godot_v9.9.1-stable_linux.x86_64.zip" <<'PYTHON'
import sys, zipfile
entry = zipfile.ZipInfo("Godot_v9.9.1-stable_linux.x86_64")
entry.external_attr = 0o100755 << 16
with zipfile.ZipFile(sys.argv[1], "w") as archive:
    archive.writestr(entry, '#!/bin/sh\necho "$@"\n')
PYTHON
chmod -R a+rX "$work"

# GODMAN_DOCKER_ARGS: extra docker options, for a machine behind a proxy.
read -ra extra <<< "${GODMAN_DOCKER_ARGS:-}"
pids=()
for image in "${images[@]}"; do
  timeout 600 docker run --rm "${extra[@]}" -v "$work:/work:ro" "$image" \
    bash /work/test-package-in-container.sh > "$work/logs/${image//\//_}" 2>&1 &
  pids+=($!)
done

status=0
for i in "${!images[@]}"; do
  if wait "${pids[$i]}"; then
    echo "ok      ${images[$i]}"
  else
    echo "FAILED  ${images[$i]}"
    sed 's/^/        /' "$work/logs/${images[$i]//\//_}"
    status=1
  fi
done
exit $status
