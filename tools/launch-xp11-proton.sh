#!/usr/bin/env bash
# Bash, CachyOS/Linux, Steam Proton launch helper for the OrthoStreamXP XP11 FUSE service.
set -euo pipefail

fail() { printf 'OrthoStreamXP: %s\n' "$*" >&2; exit 2; }
app=''
source_dir=''
cache_dir=''
xplane_root=''
while (($#)); do
  case "$1" in
    --app) (($# >= 2)) || fail 'missing --app value'; app=$2; shift 2 ;;
    --source) (($# >= 2)) || fail 'missing --source value'; source_dir=$2; shift 2 ;;
    --cache) (($# >= 2)) || fail 'missing --cache value'; cache_dir=$2; shift 2 ;;
    --xplane-root) (($# >= 2)) || fail 'missing --xplane-root value'; xplane_root=$2; shift 2 ;;
    --) shift; break ;;
    *) fail "unknown option '$1'" ;;
  esac
done
[[ -x "$app" ]] || fail 'provide --app pointing to the executable orthostreamxp-linux'
[[ -d "$source_dir" ]] || fail 'provide --source pointing to a compatible XP11 scenery package'
[[ -n "$cache_dir" && -n "$xplane_root" ]] || fail 'provide --cache and --xplane-root'
(($#)) || fail 'append Steam %command% after --'
xplane_root=$(realpath "$xplane_root")
mountpoint_path="$xplane_root/Custom Scenery/OrthoStreamXP Streamed"
mkdir -p "$cache_dir" "$mountpoint_path"

"$app" --source "$source_dir" --cache "$cache_dir" --mountpoint "$mountpoint_path" --provider esri,bing --quality sharp &
service_pid=$!
cleanup() {
  if mountpoint -q "$mountpoint_path"; then fusermount3 -u "$mountpoint_path" || true; fi
  kill "$service_pid" 2>/dev/null || true
  wait "$service_pid" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

ready=0
for _ in {1..200}; do
  if mountpoint -q "$mountpoint_path"; then ready=1; break; fi
  if ! kill -0 "$service_pid" 2>/dev/null; then wait "$service_pid" || true; fail 'mount service exited before the mount became ready'; fi
  sleep 0.1
done
((ready)) || fail 'timed out waiting for the FUSE mount'

"$@"
