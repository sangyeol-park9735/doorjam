#if __WASM__
using System.Runtime.InteropServices.JavaScript;
#endif

namespace Doorjam;

/// <summary>A room travels as a web address on the web, and as plain text everywhere else.</summary>
public static partial class Link
{
#if __WASM__
    [JSImport("globalThis.doorjam.address")]
    private static partial string Address();

    [JSImport("globalThis.doorjam.query")]
    private static partial string Query();

    public static string? Incoming => Query();
    public static string To(Layout room) => $"{Address()}?room={room.Encode()}";
#else
    public static string? Incoming => Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.Contains("DJ1_", StringComparison.Ordinal));
    public static string To(Layout room) => room.Encode();
#endif
}
