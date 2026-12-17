using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>
/// Desktop notifications in Notification Center, through UserNotifications: the macOS side of
/// <see cref="Linux.DBus.DBusNotifier"/>, with the same contract (one YAPA notification at a time,
/// buttons reported by key, never throws, never waits long).
/// </summary>
/// <remarks>
/// UserNotifications works only for a process inside an app bundle with an identifier; run any other way
/// (<c>dotnet run</c>, tests) <c>currentNotificationCenter</c> raises an Objective-C exception that would
/// take the process down, so outside a bundle, or until the person has answered the permission prompt,
/// notices go through <c>osascript</c>'s <c>display notification</c> instead (no buttons, attributed to
/// Script Editor). Whether a notice stays on screen is the person's choice in System Settings (Banners or
/// Alerts), so <see cref="DesktopNotification.Persistent"/> has no say here.
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed class MacNotifier : IDesktopNotifier
{
    private const string UserNotifications = "/System/Library/Frameworks/UserNotifications.framework/UserNotifications";
    private const string DefaultAction = "com.apple.UNNotificationDefaultActionIdentifier";
    private const string DismissAction = "com.apple.UNNotificationDismissActionIdentifier";
    private const nint AuthorizationOptions = (1 << 1) | (1 << 2); // UNAuthorizationOptionSound | Alert
    private const nint PresentBannerAndList = (1 << 4) | (1 << 3); // UNNotificationPresentationOptionBanner | List

    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(3);

    // The delegate's callbacks are static (they arrive from AppKit); they find the notifier here.
    private static MacNotifier? _current;

    private readonly object _gate = new();
    private readonly TaskCompletionSource<bool> _authorized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly HashSet<string> _categories = new(StringComparer.Ordinal);
    private IntPtr _center;
    private IntPtr _categorySet;
    private bool _tried;
    private string? _shownId;
    private IReadOnlyList<NotificationAction> _shownActions = [];
    private int _counter;
    private bool _disposed;

    public MacNotifier() => _current = this;

    public bool SupportsActions => _authorized.Task.IsCompletedSuccessfully && _authorized.Task.Result;

    public event Action<string>? ActionInvoked;

    public async Task ShowAsync(DesktopNotification notification)
    {
        if (_disposed || notification == null) return;
        try
        {
            if (Center() != IntPtr.Zero)
            {
                var answered = await Task.WhenAny(_authorized.Task, Task.Delay(AnswerWait)).ConfigureAwait(false) == _authorized.Task;
                if (answered && _authorized.Task.Result)
                {
                    Post(notification);
                    return;
                }
                if (answered)
                {
                    // Turned off for YAPA in System Settings: that's the person's answer for every route.
                    Trace.WriteLine("[notify] notifications are off for YAPA in System Settings");
                    return;
                }
            }
            await ScriptAsync(notification).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[notify] failed: {e.Message}");
        }
    }

    public Task DismissAsync()
    {
        lock (_gate)
        {
            if (_center == IntPtr.Zero || _shownId == null) return Task.CompletedTask;
            try
            {
                using var pool = ObjC.Pool.Push();
                Remove(_shownId);
            }
            catch (Exception e)
            {
                Trace.WriteLine($"[notify] dismiss failed: {e.Message}");
            }
            _shownId = null;
        }
        return Task.CompletedTask;
    }

    /// <summary>The notification center, set up on first use; zero when this process can't have one.</summary>
    private IntPtr Center()
    {
        lock (_gate)
        {
            if (_tried) return _center;
            _tried = true;
            using var pool = ObjC.Pool.Push();
            // An identifier isn't enough: run as `dotnet x.dll`, the main bundle is the SDK's folder, which has one.
            var bundle = ObjC.Send(ObjC.Class("NSBundle"), "mainBundle");
            var path = ObjC.ToText(ObjC.Send(bundle, "bundlePath")) ?? "";
            if (ObjC.Send(bundle, "bundleIdentifier") == IntPtr.Zero || !path.EndsWith(".app", StringComparison.Ordinal))
            {
                Trace.WriteLine("[notify] not running from YAPA 2.app: notices go through osascript");
                return IntPtr.Zero;
            }
            if (!NativeLibrary.TryLoad(UserNotifications, out _)) return IntPtr.Zero;
            var centerClass = ObjC.Class("UNUserNotificationCenter");
            if (centerClass == IntPtr.Zero) return IntPtr.Zero;

            _center = ObjC.Send(ObjC.Send(centerClass, "currentNotificationCenter"), "retain");
            ObjC.Send(_center, "setDelegate:", Delegate());
            _categorySet = ObjC.Send(ObjC.Send(ObjC.Class("NSMutableSet"), "alloc"), "init");
            ObjC.SendIntBlock(_center, "requestAuthorizationWithOptions:completionHandler:", AuthorizationOptions, AuthorizationBlock.Value);
            return _center;
        }
    }

    private void Post(DesktopNotification notification)
    {
        lock (_gate)
        {
            using var pool = ObjC.Pool.Push();
            var content = ObjC.Send(ObjC.Send(ObjC.Class("UNMutableNotificationContent"), "alloc"), "init");
            ObjC.Send(content, "setTitle:", ObjC.NSString(notification.Title));
            ObjC.Send(content, "setBody:", ObjC.NSString(notification.Body));
            ObjC.Send(content, "setThreadIdentifier:", ObjC.NSString("yapa2"));
            if (Category(notification.Actions) is { } category) ObjC.Send(content, "setCategoryIdentifier:", ObjC.NSString(category));

            // One at a time, as on Linux: the new notice replaces the last one rather than stacking.
            if (_shownId != null) Remove(_shownId);
            var id = $"yapa2-{++_counter}";
            var request = ObjC.Send(ObjC.Class("UNNotificationRequest"), "requestWithIdentifier:content:trigger:",
                ObjC.NSString(id), content, IntPtr.Zero);
            ObjC.Send(_center, "addNotificationRequest:withCompletionHandler:", request, IntPtr.Zero);
            ObjC.Send(content, "release");
            _shownId = id;
            _shownActions = notification.Actions;
        }
    }

    /// <summary>A category per set of buttons, registered the first time that set is used.</summary>
    private string? Category(IReadOnlyList<NotificationAction> actions)
    {
        var buttons = actions.Where(a => a.Key != "default").ToList();
        if (buttons.Count == 0) return null;
        var id = "yapa2." + string.Join(".", buttons.Select(b => b.Key));
        if (_categories.Add(id))
        {
            var list = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            foreach (var b in buttons)
                ObjC.Send(list, "addObject:", ObjC.SendInt(ObjC.Class("UNNotificationAction"), "actionWithIdentifier:title:options:",
                    ObjC.NSString(b.Key), ObjC.NSString(b.Label), 0));
            var category = ObjC.SendInt(ObjC.Class("UNNotificationCategory"), "categoryWithIdentifier:actions:intentIdentifiers:options:",
                ObjC.NSString(id), list, ObjC.Send(ObjC.Class("NSArray"), "array"), 0);
            ObjC.Send(_categorySet, "addObject:", category);
            ObjC.Send(_center, "setNotificationCategories:", _categorySet);
        }
        return id;
    }

    private void Remove(string id)
    {
        var ids = ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", ObjC.NSString(id));
        ObjC.Send(_center, "removeDeliveredNotificationsWithIdentifiers:", ids);
        ObjC.Send(_center, "removePendingNotificationRequestsWithIdentifiers:", ids);
    }

    private static async Task ScriptAsync(DesktopNotification notification)
    {
        // Text goes in as arguments, never into the script, so nothing in it can be read as AppleScript.
        var info = new ProcessStartInfo("/usr/bin/osascript")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var arg in new[] { "-e", "on run argv", "-e", "display notification (item 2 of argv) with title (item 1 of argv)", "-e", "end run",
                     notification.Title, notification.Body })
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info);
        if (process == null) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { try { process.Kill(); } catch (InvalidOperationException) { } }
    }

    private void OnResponse(string requestId, string action)
    {
        string? key;
        lock (_gate)
        {
            if (requestId != _shownId) return;
            key = action switch
            {
                DefaultAction => _shownActions.Any(a => a.Key == "default") ? "default" : null,
                DismissAction => null,
                _ => action,
            };
        }
        if (key != null) ThreadPool.QueueUserWorkItem(_ => ActionInvoked?.Invoke(key));
    }

    public void Dispose()
    {
        _disposed = true;
        if (ReferenceEquals(_current, this)) _current = null;
    }

    // ── Objective-C glue ────────────────────────────────────────────────────

    private static readonly Lazy<IntPtr> AuthorizationBlock = new(MakeAuthorizationBlock);

    private static unsafe IntPtr MakeAuthorizationBlock() => ObjC.GlobalBlock(
        (IntPtr)(delegate* unmanaged<IntPtr, byte, IntPtr, void>)&OnAuthorization,
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "v@?B@" : "v@?c@");

    private static IntPtr _delegate;

    /// <summary>An object answering UNUserNotificationCenterDelegate, made at runtime: the class has two methods.</summary>
    private static unsafe IntPtr Delegate()
    {
        if (_delegate != IntPtr.Zero) return _delegate;
        const string name = "YAPA2NotificationDelegate";
        var cls = ObjC.objc_allocateClassPair(ObjC.Class("NSObject"), name, 0);
        if (cls != IntPtr.Zero)
        {
            ObjC.class_addMethod(cls, ObjC.Sel("userNotificationCenter:didReceiveNotificationResponse:withCompletionHandler:"),
                (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&DidReceive, "v@:@@@?");
            ObjC.class_addMethod(cls, ObjC.Sel("userNotificationCenter:willPresentNotification:withCompletionHandler:"),
                (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&WillPresent, "v@:@@@?");
            if (ObjC.objc_getProtocol("UNUserNotificationCenterDelegate") is var protocol && protocol != IntPtr.Zero)
                ObjC.class_addProtocol(cls, protocol);
            ObjC.objc_registerClassPair(cls);
        }
        else cls = ObjC.Class(name);
        // Owned for the life of the process: the center holds its delegate weakly.
        return _delegate = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
    }

    [UnmanagedCallersOnly]
    private static void OnAuthorization(IntPtr block, byte granted, IntPtr error)
    {
        Trace.WriteLine(granted != 0 ? "[notify] allowed" : "[notify] not allowed");
        _current?._authorized.TrySetResult(granted != 0);
    }

    [UnmanagedCallersOnly]
    private static void DidReceive(IntPtr self, IntPtr selector, IntPtr center, IntPtr response, IntPtr completion)
    {
        try
        {
            using var pool = ObjC.Pool.Push();
            var action = ObjC.ToText(ObjC.Send(response, "actionIdentifier")) ?? "";
            var id = ObjC.ToText(ObjC.Send(ObjC.Send(ObjC.Send(response, "notification"), "request"), "identifier")) ?? "";
            _current?.OnResponse(id, action);
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[notify] response failed: {e.Message}");
        }
        finally
        {
            ObjC.InvokeBlock(completion);
        }
    }

    /// <summary>Shown even while YAPA is the active app, as the Linux notices are.</summary>
    [UnmanagedCallersOnly]
    private static void WillPresent(IntPtr self, IntPtr selector, IntPtr center, IntPtr notification, IntPtr completion)
        => ObjC.InvokeBlock(completion, PresentBannerAndList);
}
