// C# 10, .NET 10, X-Plane 11 scenery service, Linux FUSE 3 mount for CachyOS/Proton.
using System.Net;
using System.Globalization;
using FuseDotNet;
using OrthoStreamXP.Scenery;
using OrthoStreamXP.Textures;

namespace OrthoStreamXP;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Contains("--help", StringComparer.Ordinal))
        {
            Console.WriteLine("Usage: orthostreamxp-linux --source PACKAGE --cache CACHE --mountpoint MOUNT [--provider esri,bing] [--quality balanced|sharp|ultra|extra] [--workers N] [--udp-port PORT]");
            return 0;
        }
        try
        {
            var options = Parse(args);
            Directory.CreateDirectory(options.Mountpoint);
            var plan = new TexturePlan(options.Quality);
            var roots = new SceneryRoots(options.Source, options.Cache, null, plan);
            roots.RenameToCacheNames();
            var tiles = new TileSource(options.Provider, null, options.Workers);
            var builder = new TextureBuilder(tiles, Math.Clamp(Environment.ProcessorCount, 1, 8));
            var view = new ViewTracker();
            var streamer = new TextureStreamer(roots, builder, view, new PagingModel(),
                new StreamingOptions(6, 2, RamBudgetBytes: 512L << 20, BuildMemoryBytes: 384L << 20, MaxBuilds: 8));
            var overlay = new SceneryOverlay(roots, null, lazyTerrainListing: false, streamer: streamer);
            var position = new AircraftPositionListener([], new PositionOptions(options.UdpPort,
                new IPEndPoint(IPAddress.Loopback, 49000), 80, 0, 0), onCamera: view.Update);
            position.Start();
            using var fs = new SceneryFuseOperations(overlay, streamer, position, tiles);
            Console.WriteLine($"OrthoStreamXP mounted {options.Source} at {options.Mountpoint}; provider {options.Provider}. Keep this process running while X-Plane uses the package.");
            Fuse.Mount(fs, ["orthostreamxp-linux", "-f", "-s", "-o", "ro", options.Mountpoint]);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"OrthoStreamXP Linux mount failed: {ex.Message}");
            return 1;
        }
    }

    private static Options Parse(string[] args)
    {
        string? source = null, cache = null, mountpoint = null;
        string provider = "esri,bing";
        int quality = -1, workers = Math.Clamp(Environment.ProcessorCount, 2, 16), udpPort = 49001;
        for (int i = 0; i < args.Length; i++)
        {
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"Missing value after {args[i - 1]}");
            switch (args[i])
            {
                case "--source": source = Value(); break;
                case "--cache": cache = Value(); break;
                case "--mountpoint": mountpoint = Value(); break;
                case "--provider": provider = Value(); break;
                case "--quality": quality = Value() switch { "balanced" => -2, "sharp" => -1, "ultra" => 0, "extra" => 1, var q => throw new ArgumentException($"Unknown quality '{q}'") }; break;
                case "--workers": workers = int.Parse(Value(), CultureInfo.InvariantCulture); break;
                case "--udp-port": udpPort = int.Parse(Value(), CultureInfo.InvariantCulture); break;
                default: throw new ArgumentException($"Unknown option '{args[i]}'");
            }
        }
        if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source)) throw new ArgumentException("--source must name an existing scenery package folder");
        if (string.IsNullOrWhiteSpace(cache) || string.IsNullOrWhiteSpace(mountpoint)) throw new ArgumentException("--cache and --mountpoint are required");
        if (workers is < 1 or > 64 || udpPort is < 1024 or > 65535) throw new ArgumentException("workers must be 1–64 and UDP port must be 1024–65535");
        return new(Path.GetFullPath(source), Path.GetFullPath(cache), Path.GetFullPath(mountpoint), provider, quality, workers, udpPort);
    }

    private sealed record Options(string Source, string Cache, string Mountpoint, string Provider, int Quality, int Workers, int UdpPort);
}
