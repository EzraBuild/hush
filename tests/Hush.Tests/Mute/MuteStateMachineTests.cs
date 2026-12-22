using Hush.Core.Mute;

namespace Hush.Tests.Mute;

public class MuteStateMachineTests
{
    private static MicDevice Mic(string id, bool muted = false, bool isDefault = false) => new(id, id.ToUpperInvariant(), muted, isDefault);

    /// <summary>Runs commands as if every device obeyed, like the real service does.</summary>
    private static void Obey(MuteStateMachine m, IEnumerable<SetMute> commands)
    {
        foreach (var c in commands)
        {
            m.Observed(c.DeviceId, c.Muted, byHush: true);
        }
    }

    private static MuteStateMachine Machine(MuteSettings? settings = null, params MicDevice[] devices)
    {
        var m = new MuteStateMachine(settings ?? new MuteSettings());
        Obey(m, m.SetDevices(devices));
        return m;
    }

    [Fact]
    public void Starts_by_observing_only()
    {
        var m = new MuteStateMachine(new MuteSettings());
        Assert.Empty(m.SetDevices([Mic("a"), Mic("b", muted: true)]));
        Assert.Null(m.Want);
        Assert.Equal(MicStatus.Live, m.Status);
    }

    [Fact]
    public void No_mic_is_its_own_state_and_toggling_is_harmless()
    {
        var m = Machine();
        Assert.Equal(MicStatus.NoMic, m.Status);
        Assert.Empty(m.Toggle());
        Assert.Equal(MicStatus.NoMic, m.Status);
    }

    [Fact]
    public void Toggle_mutes_every_mic_by_default()
    {
        var m = Machine(null, Mic("a", isDefault: true), Mic("b"));
        var commands = m.Toggle();
        Assert.Equal([new SetMute("a", true), new SetMute("b", true)], commands);
        Obey(m, commands);
        Assert.Equal(MicStatus.Muted, m.Status);
    }

    [Fact]
    public void Toggle_twice_unmutes()
    {
        var m = Machine(null, Mic("a"), Mic("b"));
        Obey(m, m.Toggle());
        var commands = m.Toggle();
        Assert.Equal([new SetMute("a", false), new SetMute("b", false)], commands);
        Obey(m, commands);
        Assert.Equal(MicStatus.Live, m.Status);
    }

    [Fact]
    public void Default_only_target_leaves_other_mics_alone()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("b"));
        Assert.Equal([new SetMute("a", true)], m.Toggle());
    }

    [Fact]
    public void Live_if_any_mic_in_use_is_live_even_if_the_default_is_muted()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("b"));
        Obey(m, m.Toggle());
        m.SetInUse(new HashSet<string> { "b" }); // Discord records from the second mic (commands not run yet)
        Assert.Equal(MicStatus.Live, m.Status);
    }

    [Fact]
    public void Default_only_still_mutes_a_mic_an_app_is_recording_from()
    {
        // Review finding: the key did nothing while Zoom used a live non-default mic.
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", muted: true, isDefault: true), Mic("usb"));
        m.SetInUse(new HashSet<string> { "usb" });
        Assert.Equal(MicStatus.Live, m.Status);
        var commands = m.Toggle();
        Assert.Contains(new SetMute("usb", true), commands);
        Obey(m, commands);
        Assert.Equal(MicStatus.Muted, m.Status);
    }

    [Fact]
    public void An_app_picking_up_another_mic_while_you_are_muted_gets_muted_too()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("usb"));
        Obey(m, m.Toggle());
        Assert.Equal([new SetMute("usb", true)], m.SetInUse(new HashSet<string> { "usb" }));
    }

    [Fact]
    public void Outside_unmute_of_a_mic_in_use_is_fought_even_if_not_targeted()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("usb"));
        Obey(m, m.SetInUse(new HashSet<string> { "usb" }));
        Obey(m, m.Toggle());
        var (commands, notice) = m.Observed("usb", false, byHush: false);
        Assert.Equal(MuteNotice.ReMuted, notice);
        Assert.Equal([new SetMute("usb", true)], commands);
    }

    [Fact]
    public void A_failed_mute_shows_live_and_the_next_press_tries_again()
    {
        var m = Machine(null, Mic("a"));
        var first = m.Toggle();
        Assert.Equal([new SetMute("a", true)], first);
        // The device refused: nothing observed.
        Assert.Equal(MicStatus.Live, m.Status);
        Assert.Equal([new SetMute("a", true)], m.Toggle());
    }

    [Fact]
    public void Another_app_unmuting_is_undone_when_keep_muted_is_on()
    {
        var m = Machine(null, Mic("a"));
        Obey(m, m.Toggle());
        var (commands, notice) = m.Observed("a", muted: false, byHush: false);
        Assert.Equal([new SetMute("a", true)], commands);
        Assert.Equal(MuteNotice.ReMuted, notice);
        Assert.True(m.Want);
    }

    [Fact]
    public void Another_app_unmuting_is_followed_when_keep_muted_is_off()
    {
        var m = Machine(new MuteSettings(KeepMuted: false), Mic("a"), Mic("b"));
        Obey(m, m.Toggle());
        var (commands, notice) = m.Observed("a", muted: false, byHush: false);
        Assert.Equal(MuteNotice.UnmutedElsewhere, notice);
        Assert.Equal([new SetMute("b", false)], commands);
        Assert.False(m.Want);
    }

    [Fact]
    public void An_outside_mute_is_adopted_everywhere()
    {
        var m = Machine(null, Mic("a"), Mic("b"));
        var (commands, notice) = m.Observed("a", muted: true, byHush: false); // headset mute button
        Assert.Equal(MuteNotice.MutedElsewhere, notice);
        Assert.Equal([new SetMute("b", true)], commands);
        Assert.True(m.Want);
    }

    [Fact]
    public void Our_own_changes_raise_no_notice()
    {
        var m = Machine(null, Mic("a"));
        var commands = m.Toggle();
        var (more, notice) = m.Observed("a", true, byHush: true);
        Assert.Single(commands);
        Assert.Empty(more);
        Assert.Equal(MuteNotice.None, notice);
    }

    [Fact]
    public void A_mic_plugged_in_while_muted_is_muted_too()
    {
        var m = Machine(null, Mic("a"));
        Obey(m, m.Toggle());
        var commands = m.SetDevices([Mic("a", muted: true), Mic("headset")]);
        Assert.Equal([new SetMute("headset", true)], commands);
    }

    [Fact]
    public void A_new_default_mic_is_muted_when_only_the_default_is_targeted()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("b"));
        Obey(m, m.Toggle());
        // Bluetooth headset switches profile: a new endpoint becomes the default.
        var commands = m.SetDevices([Mic("a", muted: true), Mic("b"), Mic("bt-hfp", isDefault: true)]);
        Assert.Equal([new SetMute("bt-hfp", true)], commands);
    }

    [Fact]
    public void Device_changes_before_any_key_press_change_nothing()
    {
        var m = Machine(null, Mic("a"));
        Assert.Empty(m.SetDevices([Mic("a"), Mic("b")]));
    }

    [Fact]
    public void Push_to_talk_starts_muted_and_is_live_only_while_held()
    {
        var m = Machine(new MuteSettings(Mode: MuteMode.PushToTalk), Mic("a"));
        Assert.Equal(MicStatus.Muted, m.Status);
        var down = m.KeyDown();
        Assert.Equal([new SetMute("a", false)], down);
        Obey(m, down);
        Assert.Empty(m.KeyDown()); // key repeat
        var up = m.KeyUp();
        Assert.Equal([new SetMute("a", true)], up);
        Obey(m, up);
        Assert.Equal(MicStatus.Muted, m.Status);
    }

    [Fact]
    public void Push_to_mute_mutes_only_while_held()
    {
        var m = Machine(new MuteSettings(Mode: MuteMode.PushToMute), Mic("a"));
        var down = m.KeyDown();
        Assert.Equal([new SetMute("a", true)], down);
        Obey(m, down);
        Assert.Equal([new SetMute("a", false)], m.KeyUp());
    }

    [Fact]
    public void Switching_to_push_to_talk_mutes_right_away()
    {
        var m = Machine(null, Mic("a"));
        Assert.Equal([new SetMute("a", true)], m.ChangeSettings(new MuteSettings(Mode: MuteMode.PushToTalk)));
    }

    [Fact]
    public void Switching_to_push_to_mute_does_not_unmute()
    {
        var m = Machine(null, Mic("a"));
        Obey(m, m.Toggle());
        Assert.Empty(m.ChangeSettings(new MuteSettings(Mode: MuteMode.PushToMute)));
        Assert.Equal(MicStatus.Muted, m.Status);
    }

    [Fact]
    public void Push_to_talk_then_push_to_mute_goes_live()
    {
        // Review finding: the push-to-talk mute carried over into push-to-mute, whose resting state is live.
        var m = Machine(new MuteSettings(Mode: MuteMode.PushToTalk), Mic("a"));
        Assert.Equal(MicStatus.Muted, m.Status);
        var commands = m.ChangeSettings(new MuteSettings(Mode: MuteMode.PushToMute));
        Assert.Equal([new SetMute("a", false)], commands);
    }

    [Fact]
    public void A_held_key_does_not_survive_a_mode_change()
    {
        var m = Machine(new MuteSettings(Mode: MuteMode.PushToTalk), Mic("a"));
        Obey(m, m.KeyDown());
        Obey(m, m.ChangeSettings(new MuteSettings(Mode: MuteMode.PushToMute))); // hook recreated while held
        Assert.False(m.KeyHeld);
        Assert.Equal([new SetMute("a", true)], m.KeyDown()); // not ignored as a repeat
    }

    [Fact]
    public void Release_gives_back_only_what_hush_changed()
    {
        // Review finding: quitting push-to-talk unmuted a webcam mic the user had muted themselves.
        var m = new MuteStateMachine(new MuteSettings(Mode: MuteMode.PushToTalk));
        Obey(m, m.SetDevices([Mic("headset"), Mic("webcam", muted: true)]));
        Assert.Equal(MicStatus.Muted, m.Status);
        Assert.Equal([new SetMute("headset", false)], m.Release());
    }

    [Fact]
    public void Release_after_talking_still_restores_the_original_state()
    {
        var m = new MuteStateMachine(new MuteSettings(Mode: MuteMode.PushToTalk));
        Obey(m, m.SetDevices([Mic("a"), Mic("b", muted: true)]));
        Obey(m, m.KeyDown()); // talking: Hush unmutes both, including the user's muted b
        Obey(m, m.KeyUp());
        Obey(m, m.KeyDown());
        Assert.Equal([new SetMute("b", true)], m.Release()); // a is already live as it was; b goes back to muted
    }

    [Fact]
    public void Release_is_empty_when_hush_never_changed_anything()
    {
        var m = Machine(null, Mic("a"), Mic("b", muted: true));
        Assert.Empty(m.Release());
    }

    [Fact]
    public void A_mic_you_muted_yourself_is_not_unmuted_when_an_app_picks_it_up()
    {
        // Second review: SetInUse pushed in-use mics to "live" when you were live.
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("webcam", muted: true));
        Obey(m, m.SetMuted(false)); // you're live on the default mic
        Assert.Empty(m.SetInUse(new HashSet<string> { "webcam" }));
    }

    [Fact]
    public void An_in_use_mic_hush_muted_is_unmuted_again_with_you()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("usb"));
        Obey(m, m.SetInUse(new HashSet<string> { "usb" }));
        Obey(m, m.Toggle()); // mutes a and usb
        Assert.Equal([new SetMute("a", false), new SetMute("usb", false)], m.Toggle());
    }

    [Fact]
    public void Muting_a_side_mic_yourself_does_not_mute_everything()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("webcam"));
        Obey(m, m.SetInUse(new HashSet<string> { "webcam" }));
        Obey(m, m.SetMuted(false));
        var (commands, notice) = m.Observed("webcam", muted: true, byHush: false);
        Assert.Empty(commands);
        Assert.Equal(MuteNotice.None, notice);
        Assert.False(m.Want);
    }

    [Fact]
    public void Release_respects_a_change_you_made_yourself_later()
    {
        // Second review: _before went stale after the user changed the mic outside Hush.
        var m = Machine(null, Mic("a"), Mic("b"));
        Obey(m, m.Toggle());            // Hush mutes a and b (before: live)
        Obey(m, m.Toggle());            // Hush unmutes both
        m.Observed("b", muted: true, byHush: false); // you mute b in Windows: adopted everywhere
        Assert.DoesNotContain(m.Release(), c => c.DeviceId == "b" && !c.Muted); // b stays muted on quit
    }

    [Fact]
    public void Release_forgets_mics_that_went_away()
    {
        var m = new MuteStateMachine(new MuteSettings(Mode: MuteMode.PushToTalk));
        Obey(m, m.SetDevices([Mic("a"), Mic("bt")]));
        Obey(m, m.SetDevices([Mic("a", muted: true)])); // headset disconnected
        Obey(m, m.SetDevices([Mic("a", muted: true), Mic("bt")])); // back, live: no record of "before" any more
        Assert.Equal([new SetMute("a", false)], m.Release().Where(c => c.DeviceId == "a").ToList());
    }

    [Fact]
    public void Push_keys_do_nothing_in_toggle_mode()
    {
        var m = Machine(null, Mic("a"));
        Assert.Empty(m.KeyDown());
        Assert.Empty(m.KeyUp());
    }

    [Fact]
    public void Widening_the_target_mutes_the_rest()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("b"));
        Obey(m, m.Toggle());
        Assert.Equal([new SetMute("b", true)], m.ChangeSettings(new MuteSettings(Target: MuteTarget.AllMics)));
    }

    [Fact]
    public void Unknown_devices_in_notifications_are_ignored()
    {
        var m = Machine(null, Mic("a"));
        var (commands, notice) = m.Observed("gone", false, false);
        Assert.Empty(commands);
        Assert.Equal(MuteNotice.None, notice);
    }

    [Fact]
    public void Outside_changes_to_untargeted_mics_are_recorded_but_not_fought()
    {
        var m = Machine(new MuteSettings(Target: MuteTarget.DefaultMic), Mic("a", isDefault: true), Mic("b", muted: true));
        Obey(m, m.Toggle());
        var (commands, notice) = m.Observed("b", false, false);
        Assert.Empty(commands);
        Assert.Equal(MuteNotice.None, notice);
        Assert.False(m.Devices.Single(d => d.Id == "b").Muted);
    }
}
