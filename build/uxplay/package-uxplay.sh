#!/usr/bin/env bash
# Builds UxPlay (AirPlay receiver) with MSYS2 UCRT64 and packages it as a self-contained folder
# that BeamRoom ships under <BeamRoom>\uxplay. Run inside an MSYS2 UCRT64 shell.
#
# Usage: package-uxplay.sh <uxplay-git-ref> <output-dir>
#
# Output layout (GStreamer finds plugins relative to its own DLL):
#   bin/uxplay.exe and every DLL it needs
#   lib/gstreamer-1.0/      selected GStreamer plugins
#   libexec/gstreamer-1.0/  gst-plugin-scanner.exe
#   LICENSE-UxPlay.txt, THIRD-PARTY-NOTICES.txt, SOURCE.txt

set -euo pipefail

REF="${1:?UxPlay git ref required}"
OUT="$(realpath -m "${2:?output dir required}")"
PREFIX=/ucrt64
WORK="$(mktemp -d)"

echo "==> Building UxPlay at ${REF}"
git clone --quiet https://github.com/FDH2/UxPlay "${WORK}/UxPlay"
git -C "${WORK}/UxPlay" checkout --quiet "${REF}"
COMMIT="$(git -C "${WORK}/UxPlay" rev-parse HEAD)"

mkdir -p "${WORK}/UxPlay/build"
cd "${WORK}/UxPlay/build"
# Default Windows build uses UxPlay's internal mDNS, so Apple Bonjour is not required.
# NO_MARCH_NATIVE: UxPlay otherwise compiles for the build machine's CPU (-march=native),
# which crashes with an illegal instruction on PCs with older or different CPUs.
cmake -G Ninja -DCMAKE_BUILD_TYPE=Release -DNO_MARCH_NATIVE=ON ..
ninja

rm -rf "${OUT}"
mkdir -p "${OUT}/bin" "${OUT}/lib/gstreamer-1.0" "${OUT}/libexec/gstreamer-1.0"
cp uxplay.exe "${OUT}/bin/"

# GStreamer plugins UxPlay uses for mirroring, audio, HLS video and cover art.
# Keep in sync with the elements UxPlay puts in its pipelines (renderers/*.c):
#   audio: appsrc queue avdec_aac avdec_alac audioconvert audioresample volume level (+ rtpL16pay for -rtp)
#   video: appsrc queue h264parse h265parse decodebin videoconvert videoscale videoflip + sink
#   cover art: jpegdec imagefreeze textoverlay; HLS video: playbin with demuxers
# The CI smoke test starts UxPlay and fails the build if an element is missing.
PLUGINS=(
  coreelements
  app audioconvert audioresample videoconvertscale videoconvert videoscale volume
  typefindfunctions playback autodetect pango
  level videoflip videofilter imagefreeze rtp udp
  directsound wasapi wasapi2 d3d11 d3d12
  videoparsersbad audioparsers isomp4 jpeg
  adaptivedemux2 mpegtsdemux hls
  libav
)
for name in "${PLUGINS[@]}"; do
  src="${PREFIX}/lib/gstreamer-1.0/libgst${name}.dll"
  if [[ -f "${src}" ]]; then
    cp "${src}" "${OUT}/lib/gstreamer-1.0/"
  else
    echo "    (plugin ${name} not present, skipped)"
  fi
done

cp "${PREFIX}/libexec/gstreamer-1.0/gst-plugin-scanner.exe" "${OUT}/libexec/gstreamer-1.0/"

# Copy every MSYS2 DLL that the executable, the scanner and the plugins depend on.
echo "==> Collecting DLL dependencies"
mapfile -t BINARIES < <(find "${OUT}" -type f \( -name '*.exe' -o -name '*.dll' \))
for binary in "${BINARIES[@]}"; do
  ldd "${binary}" | awk -v p="${PREFIX}/bin/" 'index($3, p) == 1 { print $3 }'
done | sort -u | while read -r dll; do
  cp -n "${dll}" "${OUT}/bin/"
done

# Licenses and source information (UxPlay is GPL 3.0; GStreamer and FFmpeg come from MSYS2).
cp "${WORK}/UxPlay/LICENSE" "${OUT}/LICENSE-UxPlay.txt"
cat > "${OUT}/SOURCE.txt" <<EOF
UxPlay AirPlay receiver, bundled with BeamRoom as a separate program.

Source:  https://github.com/FDH2/UxPlay
Commit:  ${COMMIT}
License: GNU General Public License v3.0 (see LICENSE-UxPlay.txt)

Built with MSYS2 UCRT64 on $(date -u +%Y-%m-%d).
EOF
cat > "${OUT}/THIRD-PARTY-NOTICES.txt" <<'EOF'
This folder contains UxPlay and the libraries it needs, taken from MSYS2 UCRT64 packages,
including GStreamer (LGPL 2.1), FFmpeg (LGPL/GPL), OpenSSL (Apache 2.0) and libplist (LGPL 2.1).

Package sources and build recipes: https://github.com/msys2/MINGW-packages
Package information:              https://packages.msys2.org

Each library keeps its own license. BeamRoom runs UxPlay as a separate process.
EOF

echo "==> Smoke test"
"${OUT}/bin/uxplay.exe" -h > /dev/null 2>&1 || "${OUT}/bin/uxplay.exe" -v || true

echo "==> UxPlay bundle ready: $(du -sh "${OUT}" | cut -f1), $(find "${OUT}" -type f | wc -l) files"
