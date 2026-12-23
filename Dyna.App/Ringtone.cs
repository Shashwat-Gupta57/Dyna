using System.IO;
using System.Windows.Media;
using NAudio.CoreAudioApi;

namespace Dyna.App;

/// <summary>
/// The user's own ringtone (<see cref="Settings.Ringtone"/>): any sound file, played over and over while a call rings in Dyna. Meanwhile the
/// calling app's own ring is muted (its audio sessions), and given back as soon as it stops ringing, so the call itself is heard.
/// </summary>
sealed class Ringtone
{
    MediaPlayer? player;
    int muted;

    /// <param name="process">The calling app's process, whose sound is muted while it rings; 0 for none.</param>
    public void Tick(Call? call, int process)
    {
        string? file = Settings.Current.Ringtone;
        bool ringing = call is { Stage: CallStage.Ringing } && file is not null && File.Exists(file);
        if (ringing == (player is not null)) return;
        if (ringing) Start(file!, process);
        else Stop();
    }

    void Start(string file, int process)
    {
        player = Play(file);
        if (process == 0) return;
        muted = process;
        Mute(process, true);
    }

    /// <summary>Over and over, until stopped. Also for trying it in the settings.</summary>
    internal static MediaPlayer Play(string file)
    {
        var player = new MediaPlayer();
        player.MediaEnded += (_, _) => { player.Position = TimeSpan.Zero; player.Play(); };
        player.Open(new Uri(file));
        player.Play();
        return player;
    }

    public void Stop()
    {
        player?.Stop();
        player?.Close();
        player = null;
        if (muted != 0) Mute(muted, false);
        muted = 0;
    }

    static void Mute(int process, bool mute) => Task.Run(() =>
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                        using (var session = sessions[i])
                            if (session.GetProcessID == process && session.SimpleAudioVolume.Mute != mute) session.SimpleAudioVolume.Mute = mute;
                }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException) { } // a device went away meanwhile
    });
}
