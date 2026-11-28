// C# 10, .NET 10, X-Plane 11 scenery service, Linux FUSE 3 read-only mount for CachyOS/Proton.
using System.Collections.Concurrent;
using FuseDotNet;
using FuseDotNet.Extensions;
using LTRData.Extensions.Native.Memory;
using OrthoStreamXP.Scenery;

namespace OrthoStreamXP;

internal sealed class SceneryFuseOperations(SceneryOverlay overlay, TextureStreamer streamer, IDisposable positionListener, IDisposable tileSource) : IFuseOperations
{
    private const PosixFileMode DirMode = PosixFileMode.Directory | PosixFileMode.OwnerAll | PosixFileMode.GroupReadExecute | PosixFileMode.OthersReadExecute;
    private const PosixFileMode FileEntryMode = PosixFileMode.Regular | PosixFileMode.OwnerRead | PosixFileMode.GroupRead | PosixFileMode.OthersRead;

    public PosixResult GetAttr(ReadOnlyNativeMemory<byte> fileNamePtr, out FuseFileStat stat, ref FuseFileInfo fileInfo)
    {
        stat = default;
        try
        {
            string path = FuseHelper.GetString(fileNamePtr);
            VirtualPath virtualPath = VirtualPath.Parse(path);
            if (overlay.IsDirectory(virtualPath))
            {
                stat.st_mode = DirMode;
                stat.st_nlink = 2;
            }
            else
            {
                OpenFile opened = OpenPath(path);
                stat.st_mode = FileEntryMode;
                stat.st_nlink = 1;
                stat.st_size = opened.Length;
                opened.Dispose();
            }
            stat.st_atim = stat.st_mtim = stat.st_ctim = stat.st_birthtim = TimeSpec.Now();
            return PosixResult.Success;
        }
        catch (Exception ex) { return Failure(ex); }
    }

    public PosixResult OpenDir(ReadOnlyNativeMemory<byte> fileNamePtr, ref FuseFileInfo fileInfo) => PosixResult.Success;

    public PosixResult ReadDir(ReadOnlyNativeMemory<byte> fileNamePtr, out IEnumerable<FuseDirEntry> entries, ref FuseFileInfo fileInfo, long offset, FuseReadDirFlags flags)
    {
        try
        {
            string path = FuseHelper.GetString(fileNamePtr);
            var items = overlay.List(VirtualPath.Parse(path));
            var names = new List<(string Name, bool Directory)> { (".", true), ("..", true) };
            names.AddRange(items.Select(item => (item.Name, item is DirectoryInfo)));
            entries = names.Skip(checked((int)Math.Clamp(offset, 0, names.Count))).Select((item, index) =>
                new FuseDirEntry(item.Name, offset + index + 1, 0,
                    new FuseFileStat { st_mode = item.Directory ? DirMode : FileEntryMode }));
            return PosixResult.Success;
        }
        catch (Exception ex) { entries = []; return Failure(ex); }
    }

    public PosixResult Open(ReadOnlyNativeMemory<byte> fileNamePtr, ref FuseFileInfo fileInfo)
    {
        try
        {
            OpenFile opened = OpenPath(FuseHelper.GetString(fileNamePtr));
            fileInfo.Context = opened;
            return PosixResult.Success;
        }
        catch (Exception ex) { return Failure(ex); }
    }

    public PosixResult Read(ReadOnlyNativeMemory<byte> fileNamePtr, NativeMemory<byte> buffer, long position, out int readLength, ref FuseFileInfo fileInfo)
    {
        readLength = 0;
        try
        {
            if (fileInfo.Context is not OpenFile opened) return PosixResult.EBADF;
            Span<byte> target = buffer.Span;
            if (opened.Streamed is { } texture)
                readLength = streamer.Read(texture, opened.Cursor, position, target).Bytes;
            else if (opened.Night is { } night)
                readLength = night.Read(opened.Cursor, position, target);
            else if (opened.Content is { } bytes)
            {
                if (position < bytes.Length)
                {
                    readLength = (int)Math.Min(target.Length, bytes.Length - position);
                    bytes.AsSpan((int)position, readLength).CopyTo(target);
                }
            }
            else if (opened.File is { } file)
            {
                lock (opened.Gate)
                {
                    file.Position = position;
                    readLength = file.Read(target);
                }
            }
            return PosixResult.Success;
        }
        catch (Exception ex) { return Failure(ex); }
    }

    private OpenFile OpenPath(string path)
    {
        OverlayEntry entry = overlay.Open(path);
        if (entry.Streamed is { } texture) return new(texture.Layout.Length, texture, null, null, null);
        if (entry.Night is { } night) return new(night.Layout.Length, null, night, null, null);
        if (entry.Content is { } bytes) return new(bytes.LongLength, null, null, bytes, null);
        string backing = entry.Backing ?? overlay.Resolve(path);
        var file = System.IO.File.Open(backing, System.IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new(file.Length, null, null, null, file);
    }

    private static PosixResult Failure(Exception ex) => ex switch
    {
        NtStatusException { Status: NtStatus.AccessDenied } => PosixResult.EACCES,
        NtStatusException => PosixResult.ENOENT,
        FileNotFoundException or DirectoryNotFoundException => PosixResult.ENOENT,
        UnauthorizedAccessException => PosixResult.EACCES,
        _ => PosixResult.EIO,
    };

    public void Init(ref FuseConnInfo fuse_conn_info) { }
    public PosixResult Access(ReadOnlyNativeMemory<byte> fileNamePtr, PosixAccessMode mask) => PosixResult.Success;
    public PosixResult StatFs(ReadOnlyNativeMemory<byte> fileNamePtr, out FuseVfsStat statvfs) { statvfs = default; return PosixResult.Success; }
    public PosixResult FSyncDir(ReadOnlyNativeMemory<byte> fileNamePtr, bool datasync, ref FuseFileInfo fileInfo) => PosixResult.Success;
    public PosixResult ReadLink(ReadOnlyNativeMemory<byte> fileNamePtr, NativeMemory<byte> target) => PosixResult.ENOENT;
    public PosixResult ReleaseDir(ReadOnlyNativeMemory<byte> fileNamePtr, ref FuseFileInfo fileInfo) => PosixResult.Success;
    public PosixResult Link(ReadOnlyNativeMemory<byte> from, ReadOnlyNativeMemory<byte> to) => PosixResult.EROFS;
    public PosixResult MkDir(ReadOnlyNativeMemory<byte> fileNamePtr, PosixFileMode mode) => PosixResult.EROFS;
    public PosixResult Release(ReadOnlyNativeMemory<byte> fileNamePtr, ref FuseFileInfo fileInfo)
    {
        (fileInfo.Context as OpenFile)?.Dispose();
        fileInfo.Context = null;
        return PosixResult.Success;
    }
    public PosixResult RmDir(ReadOnlyNativeMemory<byte> fileNamePtr) => PosixResult.EROFS;
    public PosixResult FSync(ReadOnlyNativeMemory<byte> fileNamePtr, bool datasync, ref FuseFileInfo fileInfo) => PosixResult.Success;
    public PosixResult Unlink(ReadOnlyNativeMemory<byte> fileNamePtr) => PosixResult.EROFS;
    public PosixResult Write(ReadOnlyNativeMemory<byte> fileNamePtr, ReadOnlyNativeMemory<byte> buffer, long position, out int writtenLength, ref FuseFileInfo fileInfo) { writtenLength = 0; return PosixResult.EROFS; }
    public PosixResult SymLink(ReadOnlyNativeMemory<byte> from, ReadOnlyNativeMemory<byte> to) => PosixResult.EROFS;
    public PosixResult Flush(ReadOnlyNativeMemory<byte> fileNamePtr, ref FuseFileInfo fileInfo) => PosixResult.Success;
    public PosixResult Rename(ReadOnlyNativeMemory<byte> from, ReadOnlyNativeMemory<byte> to) => PosixResult.EROFS;
    public PosixResult Truncate(ReadOnlyNativeMemory<byte> fileNamePtr, long size) => PosixResult.EROFS;
    public PosixResult UTime(ReadOnlyNativeMemory<byte> fileNamePtr, TimeSpec atime, TimeSpec mtime, ref FuseFileInfo fileInfo) => PosixResult.EROFS;
    public PosixResult Create(ReadOnlyNativeMemory<byte> fileNamePtr, int mode, ref FuseFileInfo fileInfo) => PosixResult.EROFS;
    public PosixResult IoCtl(ReadOnlyNativeMemory<byte> fileNamePtr, int cmd, nint arg, ref FuseFileInfo fileInfo, FuseIoctlFlags flags, nint data) => PosixResult.ENOSYS;
    public PosixResult ChMod(NativeMemory<byte> fileNamePtr, PosixFileMode mode) => PosixResult.EROFS;
    public PosixResult ChOwn(NativeMemory<byte> fileNamePtr, int uid, int gid) => PosixResult.EROFS;
    public PosixResult FAllocate(NativeMemory<byte> fileNamePtr, FuseAllocateMode mode, long offset, long length, ref FuseFileInfo fileInfo) => PosixResult.EROFS;

    public void Dispose()
    {
        positionListener.Dispose();
        streamer.Dispose();
        tileSource.Dispose();
    }

    private sealed class OpenFile(long length, StreamedTexture? streamed, NightTexture? night, byte[]? content, FileStream? file) : IDisposable
    {
        public long Length { get; } = length;
        public StreamedTexture? Streamed { get; } = streamed;
        public NightTexture? Night { get; } = night;
        public byte[]? Content { get; } = content;
        public FileStream? File { get; } = file;
        public ReadCursor Cursor { get; } = new();
        public object Gate { get; } = new();
        public void Dispose() => File?.Dispose();
    }
}
