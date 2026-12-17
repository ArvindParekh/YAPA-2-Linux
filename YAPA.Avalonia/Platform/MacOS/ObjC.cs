using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>
/// The Objective-C runtime and CoreFoundation, reached directly: just enough of AppKit, UserNotifications
/// and ApplicationServices for what YAPA needs, without a binding package.
/// </summary>
/// <remarks>
/// <c>objc_msgSend</c> is called through function pointers typed for each call, never as a variadic
/// function: on arm64 a variadic call puts arguments on the stack where the callee looks in registers.
/// Struct returns larger than two registers (CGRect) go through <c>objc_msgSend_stret</c> on x86_64,
/// which takes the same hidden result pointer the C# calling convention passes; arm64 has no _stret.
/// Everything that creates autoreleased objects runs inside <see cref="Pool"/>, because the threads
/// calling in (the journal's timer, the notifier) have no autorelease pool of their own.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe class ObjC
{
    public const string LibObjC = "/usr/lib/libobjc.A.dylib";
    public const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    public const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    public const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    private static readonly IntPtr ObjCLib = NativeLibrary.Load(LibObjC);
    private static readonly IntPtr CfLib = NativeLibrary.Load(CoreFoundation);
    private static readonly IntPtr MsgSend = NativeLibrary.GetExport(ObjCLib, "objc_msgSend");
    private static readonly IntPtr MsgSendStret = RuntimeInformation.ProcessArchitecture == Architecture.X64
        ? NativeLibrary.GetExport(ObjCLib, "objc_msgSend_stret")
        : MsgSend;

    private static readonly ConcurrentDictionary<string, IntPtr> Selectors = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, IntPtr> Classes = new(StringComparer.Ordinal);
    private static bool _appKitLoaded;

    [DllImport(LibObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC)] private static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(LibObjC)] private static extern void objc_autoreleasePoolPop(IntPtr pool);

    [DllImport(LibObjC)]
    public static extern IntPtr objc_allocateClassPair(IntPtr superclass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nint extraBytes);

    [DllImport(LibObjC)] public static extern void objc_registerClassPair(IntPtr cls);

    [DllImport(LibObjC)]
    public static extern byte class_addMethod(IntPtr cls, IntPtr selector, IntPtr implementation, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

    [DllImport(LibObjC)] public static extern IntPtr objc_getProtocol([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(LibObjC)] public static extern byte class_addProtocol(IntPtr cls, IntPtr protocol);

    [DllImport(CoreFoundation)] public static extern void CFRelease(IntPtr cf);
    [DllImport(CoreFoundation)] public static extern IntPtr CFRetain(IntPtr cf);
    [DllImport(CoreFoundation)] public static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);
    [DllImport(CoreFoundation)] public static extern nint CFArrayGetCount(IntPtr array);
    [DllImport(CoreFoundation)] public static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
    [DllImport(CoreFoundation)] public static extern byte CFBooleanGetValue(IntPtr boolean);
    [DllImport(CoreFoundation)] public static extern nuint CFGetTypeID(IntPtr cf);
    [DllImport(CoreFoundation)] public static extern nuint CFBooleanGetTypeID();
    [DllImport(CoreFoundation)] public static extern nuint CFNumberGetTypeID();
    [DllImport(CoreFoundation)] public static extern nuint CFStringGetTypeID();
    [DllImport(CoreFoundation)] private static extern byte CFNumberGetValue(IntPtr number, nint type, out long value);
    [DllImport(CoreFoundation)] private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);
    [DllImport(CoreFoundation)] private static extern nint CFStringGetLength(IntPtr text);
    [DllImport(CoreFoundation)] private static extern nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);
    [DllImport(CoreFoundation)] private static extern byte CFStringGetCString(IntPtr text, byte* buffer, nint size, uint encoding);

    [DllImport(CoreFoundation)]
    public static extern IntPtr CFDictionaryCreate(IntPtr allocator, IntPtr* keys, IntPtr* values, nint count, IntPtr keyCallbacks, IntPtr valueCallbacks);

    private const uint Utf8 = 0x08000100; // kCFStringEncodingUTF8
    private const nint SInt64Type = 4;     // kCFNumberSInt64Type

    /// <summary>A data symbol's address: CoreFoundation's exported constants (kCFBooleanTrue's storage, callback tables).</summary>
    public static IntPtr CfExport(string name) => NativeLibrary.GetExport(CfLib, name);

    public static IntPtr Class(string name)
    {
        EnsureAppKit();
        if (Classes.TryGetValue(name, out var known)) return known;
        // A class from a framework not loaded yet answers nil; that isn't remembered, so it's found once loaded.
        var cls = objc_getClass(name);
        if (cls != IntPtr.Zero) Classes[name] = cls;
        return cls;
    }

    public static IntPtr Sel(string name) => Selectors.GetOrAdd(name, sel_registerName);

    /// <summary>
    /// NSWorkspace, NSEvent and NSScreen live in AppKit, which Avalonia has loaded by the time anything
    /// asks; loading it here too keeps a caller that runs first (a test, the CLI) from getting nil classes.
    /// </summary>
    private static void EnsureAppKit()
    {
        if (_appKitLoaded) return;
        NativeLibrary.TryLoad(AppKit, out _);
        _appKitLoaded = true;
    }

    public static IntPtr Send(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector));

    public static IntPtr Send(IntPtr receiver, string selector, IntPtr a)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector), a);

    public static IntPtr Send(IntPtr receiver, string selector, IntPtr a, IntPtr b)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector), a, b);

    public static IntPtr Send(IntPtr receiver, string selector, IntPtr a, IntPtr b, IntPtr c)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector), a, b, c);

    public static IntPtr Send(IntPtr receiver, string selector, IntPtr a, IntPtr b, IntPtr c, IntPtr d)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector), a, b, c, d);

    /// <summary>For NSInteger/NSUInteger arguments (levels, masks, policies).</summary>
    public static IntPtr SendInt(IntPtr receiver, string selector, nint value)
        => ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)MsgSend)(receiver, Sel(selector), value);

    /// <summary>For an NSUInteger followed by an object (beginActivityWithOptions:reason:).</summary>
    public static IntPtr SendInt(IntPtr receiver, string selector, nint value, IntPtr b)
        => ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr, IntPtr>)MsgSend)(receiver, Sel(selector), value, b);

    /// <summary>For an object argument followed by an NSUInteger (actionWithIdentifier:title:options: and friends).</summary>
    public static IntPtr SendInt(IntPtr receiver, string selector, IntPtr a, IntPtr b, nint value)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nint, IntPtr>)MsgSend)(receiver, Sel(selector), a, b, value);

    public static IntPtr SendInt(IntPtr receiver, string selector, IntPtr a, IntPtr b, IntPtr c, nint value)
        => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, nint, IntPtr>)MsgSend)(receiver, Sel(selector), a, b, c, value);

    /// <summary>For an NSUInteger argument followed by a block (requestAuthorizationWithOptions:completionHandler:).</summary>
    public static void SendIntBlock(IntPtr receiver, string selector, nint value, IntPtr block)
        => ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr, void>)MsgSend)(receiver, Sel(selector), value, block);

    public static void SendBool(IntPtr receiver, string selector, bool value)
        => ((delegate* unmanaged<IntPtr, IntPtr, byte, void>)MsgSend)(receiver, Sel(selector), value ? (byte)1 : (byte)0);

    public static bool GetBool(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, byte>)MsgSend)(receiver, Sel(selector)) != 0;

    public static nint GetInt(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, nint>)MsgSend)(receiver, Sel(selector));

    public static double GetDouble(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, double>)MsgSend)(receiver, Sel(selector));

    public static CGPoint GetPoint(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, CGPoint>)MsgSend)(receiver, Sel(selector));

    public static CGRect GetRect(IntPtr receiver, string selector)
        => ((delegate* unmanaged<IntPtr, IntPtr, CGRect>)MsgSendStret)(receiver, Sel(selector));

    /// <summary>An autoreleased NSString; only valid inside the current <see cref="Pool"/>.</summary>
    public static IntPtr NSString(string text)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try { return Send(Class("NSString"), "stringWithUTF8String:", utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }

    /// <summary>A retained CFString kept for the life of the process (dictionary keys, attribute names).</summary>
    public static IntPtr CFStringConstant(string text) => CFStringCreateWithCString(IntPtr.Zero, text, Utf8);

    /// <summary>Text of an NSString or CFString (toll-free bridged); null for nil or anything else.</summary>
    public static string? ToText(IntPtr text)
    {
        if (text == IntPtr.Zero || CFGetTypeID(text) != CFStringGetTypeID()) return null;
        var size = CFStringGetMaximumSizeForEncoding(CFStringGetLength(text), Utf8) + 1;
        if (size > 1 << 20) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            return CFStringGetCString(text, (byte*)buffer, size, Utf8) != 0 ? Marshal.PtrToStringUTF8(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static long? ToLong(IntPtr number)
        => number != IntPtr.Zero && CFGetTypeID(number) == CFNumberGetTypeID() && CFNumberGetValue(number, SInt64Type, out var v) != 0 ? v : null;

    public static bool ToBool(IntPtr value)
    {
        if (value == IntPtr.Zero) return false;
        var type = CFGetTypeID(value);
        if (type == CFBooleanGetTypeID()) return CFBooleanGetValue(value) != 0;
        return type == CFNumberGetTypeID() && ToLong(value) is { } n && n != 0;
    }

    /// <summary>An autorelease pool for the current scope.</summary>
    public readonly struct Pool : IDisposable
    {
        private readonly IntPtr _pool;
        private Pool(IntPtr pool) => _pool = pool;
        public static Pool Push() => new(objc_autoreleasePoolPush());
        public void Dispose() { if (_pool != IntPtr.Zero) objc_autoreleasePoolPop(_pool); }
    }

    /// <summary>
    /// A block that lives for the whole process (a "global" block): the runtime never copies or frees one,
    /// so it can be handed to any API that takes a completion handler. <paramref name="invoke"/> takes the
    /// block pointer first, then the block's own arguments.
    /// </summary>
    public static IntPtr GlobalBlock(IntPtr invoke, string signature)
    {
        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(BlockLiteral);
        descriptor->Signature = Marshal.StringToCoTaskMemUTF8(signature);
        var block = (BlockLiteral*)NativeMemory.AllocZeroed((nuint)sizeof(BlockLiteral));
        block->Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock");
        block->Flags = BlockIsGlobal | BlockHasSignature;
        block->Invoke = invoke;
        block->Descriptor = (IntPtr)descriptor;
        return (IntPtr)block;
    }

    /// <summary>Calls a block someone handed us (a completion handler) with no arguments beyond itself.</summary>
    public static void InvokeBlock(IntPtr block)
    {
        if (block == IntPtr.Zero) return;
        ((delegate* unmanaged<IntPtr, void>)((BlockLiteral*)block)->Invoke)(block);
    }

    public static void InvokeBlock(IntPtr block, nint argument)
    {
        if (block == IntPtr.Zero) return;
        ((delegate* unmanaged<IntPtr, nint, void>)((BlockLiteral*)block)->Invoke)(block, argument);
    }

    private const int BlockIsGlobal = 1 << 28;
    private const int BlockHasSignature = 1 << 30;

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public IntPtr Isa;
        public int Flags;
        public int Reserved;
        public IntPtr Invoke;
        public IntPtr Descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
        public IntPtr Signature;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct CGPoint
{
    public double X;
    public double Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct CGRect
{
    public double X;
    public double Y;
    public double Width;
    public double Height;
}
