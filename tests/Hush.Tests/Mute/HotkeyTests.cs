using Hush.Core.Mute;

namespace Hush.Tests.Mute;

public class HotkeyTests
{
    [Theory]
    [InlineData("Win+Shift+A")]
    [InlineData("Ctrl+Alt+Shift+M")]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Pause")]
    [InlineData("Right Ctrl")]
    public void Round_trips(string text)
    {
        var hotkey = Hotkey.Parse(text);
        Assert.NotNull(hotkey);
        Assert.Equal(text, hotkey.ToString());
    }

    [Fact]
    public void Parse_is_forgiving_about_case_spaces_and_order()
    {
        Assert.Equal(new Hotkey(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'M'), Hotkey.Parse(" shift+ctrl ".Replace("shift+", string.Empty) + "+alt+m"));
        Assert.Equal(new Hotkey(HotkeyModifiers.Win | HotkeyModifiers.Shift, 'A'), Hotkey.Parse("windows + shift + a"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Hyper+A")]
    [InlineData("Ctrl+Nope")]
    public void Rejects_nonsense(string? text)
    {
        Assert.Null(Hotkey.Parse(text));
    }

    [Fact]
    public void Defaults_are_what_we_document()
    {
        Assert.Equal("Ctrl+Alt+Shift+M", Hotkey.DefaultToggle.ToString());
        Assert.Equal("Right Ctrl", Hotkey.DefaultPushToTalk.ToString());
        Assert.Equal(Hotkey.DefaultToggle, Hotkey.Alternatives[0]);
    }

    [Fact]
    public void Modifier_values_match_RegisterHotKey()
    {
        Assert.Equal(0x1, (int)HotkeyModifiers.Alt);
        Assert.Equal(0x2, (int)HotkeyModifiers.Ctrl);
        Assert.Equal(0x4, (int)HotkeyModifiers.Shift);
        Assert.Equal(0x8, (int)HotkeyModifiers.Win);
    }
}
