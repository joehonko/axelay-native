using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>
/// Replaces a whole texture's texels without stalling (M5 step 10b). MonoGame DesktopGL's <c>Texture2D.SetData</c> ends every
/// upload with <c>glFinish</c>, so the processor waits for the graphics card on each call: 0.7-2 ms per call measured on the
/// user's laptop (Intel UHD, 144 Hz), five or six calls per picture, which made a picture take longer than one refresh and
/// let driver hiccups stall the game. Here the data goes to <c>glTexSubImage2D</c> directly (the texture's own GL name and
/// formats read from MonoGame's fields), and the previously bound texture is bound again so MonoGame's state stays right.
/// If anything is missing (another MonoGame version or back end) it falls back to <c>SetData</c>.
/// </summary>
public static class TextureUpload
{
    private const int Texture2DTarget = 0x0DE1, TextureBinding2D = 0x8069;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void BindTextureFn(int target, int texture);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate void GetIntegervFn(int name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void TexSubImage2DFn(int target, int level, int x, int y, int width, int height, int format, int type, IntPtr pixels);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GL_GetProcAddress([MarshalAs(UnmanagedType.LPStr)] string proc);

    private static readonly FieldInfo? GlTexture = Field("glTexture"), GlFormat = Field("glFormat"), GlType = Field("glType");
    private static BindTextureFn? _bind;
    private static GetIntegervFn? _getInteger;
    private static TexSubImage2DFn? _subImage;
    private static bool _tried;

    /// <summary>True once the direct path is in use (false: MonoGame's <c>SetData</c>).</summary>
    public static bool Direct => _subImage != null;

    /// <summary>Replaces all texels of <paramref name="texture"/> (level 0) with <paramref name="data"/>.</summary>
    public static void Set<T>(Texture2D texture, T[] data) where T : struct
    {
        if (!_tried) Load();
        if (_subImage == null || GlTexture?.GetValue(texture) is not int name || name <= 0
            || data.Length != texture.Width * texture.Height)
        {
            texture.SetData(data);
            return;
        }
        int format = System.Convert.ToInt32(GlFormat!.GetValue(texture)), type = System.Convert.ToInt32(GlType!.GetValue(texture));
        _getInteger!(TextureBinding2D, out int previous);
        _bind!(Texture2DTarget, name);
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try { _subImage(Texture2DTarget, 0, 0, 0, texture.Width, texture.Height, format, type, pin.AddrOfPinnedObject()); }
        finally { pin.Free(); }
        _bind(Texture2DTarget, previous);
    }

    private static FieldInfo? Field(string name) =>
        typeof(Texture).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? typeof(Texture2D).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

    private static void Load()
    {
        _tried = true;
        if (GlTexture == null || GlFormat == null || GlType == null) return;
        try
        {
            if (!OperatingSystem.IsWindows()) NativeLibrary.SetDllImportResolver(typeof(TextureUpload).Assembly, ResolveSdl);
            T? Proc<T>(string name) where T : Delegate =>
                SDL_GL_GetProcAddress(name) is var p && p != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<T>(p) : null;
            var bind = Proc<BindTextureFn>("glBindTexture");
            var get = Proc<GetIntegervFn>("glGetIntegerv");
            var sub = Proc<TexSubImage2DFn>("glTexSubImage2D");
            if (bind == null || get == null || sub == null) return;
            (_bind, _getInteger, _subImage) = (bind, get, sub);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { }
    }

    /// <summary>
    /// On Linux and macOS the SDL library MonoGame loads is not called "SDL2" (M17 step 1): map the name to the file names
    /// SDL ships under, so the direct path finds the same library (already loaded by MonoGame, so the same handle).
    /// </summary>
    private static IntPtr ResolveSdl(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != "SDL2") return IntPtr.Zero;
        string[] candidates = OperatingSystem.IsMacOS()
            ? ["libSDL2-2.0.0.dylib", "libSDL2.dylib"]
            : ["libSDL2-2.0.so.0", "libSDL2-2.0.so", "libSDL2.so"];
        foreach (var file in candidates)
            if (NativeLibrary.TryLoad(file, assembly, path, out var handle)) return handle;
        return IntPtr.Zero;
    }
}
