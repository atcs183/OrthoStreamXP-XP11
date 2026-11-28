# XP11 Proton port notes

Upstream revision reviewed: `440d8154834769dcd756efcd024feb23fa5338de` from [flysimdev/OrthoStreamXP](https://github.com/flysimdev/OrthoStreamXP), GPL-3.0.

## Replaced host integration

The upstream application targets Windows, WPF and WinFsp. Proton translates Windows processes; it does not provide a Linux FUSE mount from a Windows WinFsp driver. The XP11 port therefore adds a native .NET 10 Linux service using FUSE 3 and `LTRData.FuseDotNet`. It reuses the scenery overlay, terrain resolution, tile pipeline, texture builder, progressive DDS mip streamer, and aircraft-position listener. `SceneryFuseOperations` adapts those reads to Linux FUSE callbacks and exposes the scenery package read-only to X-Plane.

Linux filesystems are case-sensitive while package paths from the Windows source were resolved case-insensitively. `SceneryRoots` now resolves existing source and cache components without case sensitivity on Linux, retaining native behavior on Windows.

The Steam wrapper launches the service before the original `%command%`, waits for the host mount to be ready, and unmounts on game exit. The mounted host path is expected to be available to Proton via its `Z:` drive mapping. The user confirmed a FUSE mount, directory listing and unmount from a desktop terminal using an empty source. Proton's `Z:` mapping and XP11 reads of actual orthophoto files remain unverified; no Ortho4XP/AutoOrtho package was found in the installed scenery.

## Excluded XP12/Windows components

- The WPF/WinForms desktop UI and WinFsp host were not ported; this deliverable is a CLI service.
- The Global Scenery builder depends on `OrthoGlobalXP.Core.dll`. Its source was unavailable and the builder targets XP12 Global Scenery, so the DLL/XML/build script were excluded from this repository. Use an existing compatible XP11 scenery package.
- Manual scenery order configuration is required in `Custom Scenery/scenery_packs.ini`; keep airport overlays above the streamed photo scenery and global scenery below it.
- The Linux project uses the built-in BC1 encoder fallback when the optional Windows ISPC DLL is unavailable.

## License and validation

The derivative remains GPL-3.0. The original license and notices remain in the repository; no imagery is distributed. The Linux service is published self-contained so users do not need a separate .NET runtime. Local self-contained Linux publish and GitHub Actions publish both succeeded. FUSE mount/read of the empty root/unmount were confirmed by the user. Package reads through Proton, X-Plane 11 scenery loading, imagery network traffic and flight behavior remain unverified.
