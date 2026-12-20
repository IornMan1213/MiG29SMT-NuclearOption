#!/bin/bash
# encode_boot_video.sh <frames dir> <out.webm> : the PNG frames from boot_video.py to VP8 WebM at 60 fps, as the game's own boot videos
# (GStreamer: vp8enc + webmmux). Unity plays VP8 WebM on every platform.
set -euo pipefail
FR="$1"; OUT="$2"
gst-launch-1.0 -q multifilesrc location="$FR/f%04d.png" index=1 caps="image/png,framerate=60/1" \
  ! pngdec ! videoconvert ! video/x-raw,format=I420 \
  ! vp8enc target-bitrate=1500000 deadline=0 keyframe-max-dist=60 \
  ! webmmux ! filesink location="$OUT"
ls -la "$OUT"
