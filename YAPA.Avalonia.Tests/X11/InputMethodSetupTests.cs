using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Platform.Linux;

namespace YAPA.Avalonia.Tests.X11;

/// <summary>Which input method Avalonia would pick, so YAPA only steers it away from IBus's portal.</summary>
[TestClass]
public class InputMethodSetupTests
{
    private static string? Resolve(params (string Name, string Value)[] vars)
    {
        var env = new Dictionary<string, string>();
        foreach (var (name, value) in vars) env[name] = value;
        return InputMethodSetup.Resolve(n => env.GetValueOrDefault(n));
    }

    [TestMethod]
    public void GNOME_on_X11_resolves_to_IBus() =>
        Assert.AreEqual("ibus", Resolve(("QT_IM_MODULE", "ibus"), ("XMODIFIERS", "@im=ibus")));

    [TestMethod]
    public void XMODIFIERS_alone_names_the_method() =>
        Assert.AreEqual("fcitx", Resolve(("XMODIFIERS", "@im=fcitx@other")));

    [TestMethod]
    public void None_before_anything_else_means_none() =>
        Assert.IsNull(Resolve(("GTK_IM_MODULE", "none"), ("QT_IM_MODULE", "ibus"), ("XMODIFIERS", "@im=ibus")));

    [TestMethod]
    public void GTK_wins_over_Qt() =>
        Assert.AreEqual("fcitx5", Resolve(("GTK_IM_MODULE", "fcitx5"), ("QT_IM_MODULE", "ibus")));

    [TestMethod]
    public void Nothing_configured_is_nothing() => Assert.IsNull(Resolve());
}
