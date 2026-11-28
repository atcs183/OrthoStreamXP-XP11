# OrthoStreamXP XP11 for CachyOS + Proton

This branch ports OrthoStreamXP's scenery overlay and level-by-level texture streaming to a native Linux FUSE 3 service for X-Plane 11 running through Steam Proton. It reuses the upstream scenery and image pipeline, while replacing the Windows-only WinFsp mount with a Linux FUSE mount. X-Plane remains the Windows build; Proton reads the Linux-mounted package through its `Z:` host-filesystem mapping.

The existing WPF/WinFsp desktop application remains upstream code and is not included in this XP11 runtime. This port is a command-line streamer. The Global Scenery package-building page is unavailable: upstream's builder depends on `OrthoGlobalXP.Core.dll`, whose source was not present in the GPL repository and could not be built or verified for XP11. Use an existing compatible X-Plane 11 scenery package (for example, an Ortho4XP package) as the source.

## Requirements

- X-Plane 11.50+ Windows build installed through Steam and started with Proton.
- Linux x86-64, FUSE 3 (`libfuse3` and `fusermount3`), and an accessible `/dev/fuse`.
- A compatible X-Plane 11 orthophoto scenery package, an imagery provider connection, and writable cache storage.

FUSE must be permitted for your desktop user. A mount was confirmed from the user's desktop terminal using an empty source: the service exposed its `terrain` and `textures` directories, and the mount was cleanly unmounted. The development runner itself denies mount requests. A compatible Ortho4XP/AutoOrtho source package was not found in the installed scenery, so real scenery reads and Proton visibility still need verification with such a package.

## Build

```sh
dotnet publish src/OrthoStreamXP.LinuxMount/OrthoStreamXP.LinuxMount.csproj \
  -c Release -r linux-x64 --self-contained true -o publish/linux-x64
```

The self-contained build produces the `orthostreamxp-linux` launcher and its runtime files; no separate .NET runtime install is needed. FUSE 3 remains a host dependency. GitHub Actions builds this Linux service for each push.

## Start the mount

Keep the service running while X-Plane uses its mounted package:

```sh
./publish/linux-x64/orthostreamxp-linux \
  --source "/path/to/XP11-compatible-scenery-package" \
  --cache "$HOME/.cache/orthostreamxp-xp11" \
  --mountpoint "/path/to/X-Plane 11/Custom Scenery/OrthoStreamXP Streamed" \
  --provider esri,bing --quality sharp
```

The source package is mounted read-only. Generated photo textures and mip data are stored in the separate cache. Supported quality names are `balanced`, `sharp`, `ultra`, and `extra`; the default is `sharp`. The streamer listens for X-Plane's local UDP position updates on port 49001 to prioritize nearby texture detail.

Add `SCENERY_PACK Custom Scenery/OrthoStreamXP Streamed/` to `Custom Scenery/scenery_packs.ini` while the simulator is closed. Keep airport and overlay packages above it, and global scenery below it. To stop, unmount with `fusermount3 -u "/path/to/X-Plane 11/Custom Scenery/OrthoStreamXP Streamed"` and stop the service. Do not start X-Plane before the mount is ready.

## Steam Proton launch

Install and build the service first, then use the wrapper below as the Steam launch option. Replace the example paths with your package, cache, and X-Plane install paths. Steam's `%command%` expands to the game's Proton command:

```text
/path/to/OrthoStreamXP-XP11/tools/launch-xp11-proton.sh --app /path/to/orthostreamxp-linux --source /path/to/package --cache /path/to/cache --xplane-root "/path/to/X-Plane 11" -- %command%
```

The wrapper mounts the package under `Custom Scenery`, waits for FUSE to report the mount ready, runs Steam's original launch command, then unmounts when the simulator exits. Keep the `SCENERY_PACK` entry present in `scenery_packs.ini` as described above.

## Port scope and known limits

- Uses the upstream overlay resolver, terrain-file generation, DDS texture streaming, mip paging, cache, and scenery-package reader.
- The Linux adapter is read-only to X-Plane; the streamer writes only to its configured cache.
- The original Windows GUI, tray icon, built-in updater, and scenery-package builder are not part of this port.
- The first release requires a pre-existing compatible XP11 scenery package and manual `scenery_packs.ini` configuration.
- FUSE mount and unmount were confirmed on the user's desktop using an empty source. Runtime loading of a compatible orthophoto package in X-Plane 11 through Proton, imagery downloads, and in-flight texture reads remain unverified; no Ortho4XP/AutoOrtho package was found in the installed scenery.

## License and attribution

This work derives from [flysimdev/OrthoStreamXP](https://github.com/flysimdev/OrthoStreamXP) and remains under GPL-3.0. See [LICENSE](LICENSE). Third-party notices and imagery-provider terms from upstream still apply. Downloaded aerial imagery is not included or redistributed.
