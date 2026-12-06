using System.Windows.Input;
using YhLibrary.Wpf.Input;

namespace YhLibrary.Wpf.Tests;

[TestClass]
public sealed class HotkeyTests
{
    [TestMethod]
    public void TryParse_ReadsModifiersAndKey()
    {
        Assert.IsTrue(Hotkey.TryParse("Ctrl+Alt+R", out var hk));
        Assert.AreEqual(ModifierKeys.Control | ModifierKeys.Alt, hk.Modifiers);
        Assert.AreEqual(Key.R, hk.Key);
    }

    [TestMethod]
    public void TryParse_IgnoresCaseAndSpaces()
    {
        Assert.IsTrue(Hotkey.TryParse(" control + shift + f5 ", out var hk));
        Assert.AreEqual(new Hotkey(ModifierKeys.Control | ModifierKeys.Shift, Key.F5), hk);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Ctrl+Alt")]
    [DataRow("Ctrl+NotAKey")]
    public void TryParse_RejectsInvalid(string? text) => Assert.IsFalse(Hotkey.TryParse(text, out _));

    [TestMethod]
    public void ToString_UsesFixedModifierOrder()
    {
        var hk = new Hotkey(ModifierKeys.Shift | ModifierKeys.Windows | ModifierKeys.Control | ModifierKeys.Alt, Key.T);
        Assert.AreEqual("Ctrl+Alt+Shift+Win+T", hk.ToString());
        Assert.IsTrue(Hotkey.TryParse(hk.ToString(), out var back));
        Assert.AreEqual(hk, back);
    }
}
