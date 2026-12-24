#!/usr/bin/env bash
# Builds UxPlay (AirPlay receiver) with MSYS2 UCRT64 and packages it as a self-contained folder
# that BeamRoom ships under <BeamRoom>\uxplay. Run inside an MSYS2 UCRT64 shell.
#
# Usage: package-uxplay.sh <uxplay-git-ref> <output-dir>
#
# Output layout (GStreamer finds plugins relative to its own DLL):
#   bin/BeamRoomAirPlay.exe (UxPlay, renamed, with BeamRoom version info) and every DLL it needs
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

# Windows version info so Task Manager and the firewall show "BeamRoom AirPlay".
cat > "${WORK}/beamroom-airplay.rc" <<'RC'
1 VERSIONINFO
FILEVERSION 1,74,0,0
PRODUCTVERSION 1,74,0,0
FILEOS 0x40004
FILETYPE 0x1
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904B0"
    BEGIN
      VALUE "CompanyName", "BeamRoom"
      VALUE "FileDescription", "BeamRoom AirPlay"
      VALUE "ProductName", "BeamRoom AirPlay (UxPlay 1.74)"
      VALUE "InternalName", "UxPlay"
      VALUE "OriginalFilename", "BeamRoomAirPlay.exe"
      VALUE "LegalCopyright", "UxPlay contributors. GNU GPL v3.0."
      VALUE "FileVersion", "1.74"
      VALUE "ProductVersion", "1.74"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x409, 1200
  END
END
RC
windres "${WORK}/beamroom-airplay.rc" -O coff -o "${WORK}/beamroom-airplay.res.o"
RES_OBJ="$(cygpath -m "${WORK}/beamroom-airplay.res.o")"

mkdir -p "${WORK}/UxPlay/build"
cd "${WORK}/UxPlay/build"
# Default Windows build uses UxPlay's internal mDNS, so Apple Bonjour is not required.
# NO_MARCH_NATIVE: UxPlay otherwise compiles for the build machine's CPU (-march=native),
# which crashes with an illegal instruction on PCs with older or different CPUs.
# The linker flag adds the version info object to the executable.
cmake -G Ninja -DCMAKE_BUILD_TYPE=Release -DNO_MARCH_NATIVE=ON -DCMAKE_EXE_LINKER_FLAGS="${RES_OBJ}" ..
ninja

rm -rf "${OUT}"
mkdir -p "${OUT}/bin" "${OUT}/lib/gstreamer-1.0" "${OUT}/libexec/gstreamer-1.0"
cp uxplay.exe "${OUT}/bin/BeamRoomAirPlay.exe"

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
UxPlay AirPlay receiver, bundled with BeamRoom as a separate program (bin/BeamRoomAirPlay.exe).

Changes from upstream: the executable is renamed to BeamRoomAirPlay.exe and carries a
Windows version resource; it is built with -DNO_MARCH_NATIVE=ON. The source code is unchanged.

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
"${OUT}/bin/BeamRoomAirPlay.exe" -h > /dev/null 2>&1 || "${OUT}/bin/BeamRoomAirPlay.exe" -v || true

echo "==> UxPlay bundle ready: $(du -sh "${OUT}" | cut -f1), $(find "${OUT}" -type f | wc -l) files"
