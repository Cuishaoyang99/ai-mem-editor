using System.Media;

namespace GameMemTool.Services;

public static class ModFeedbackSoundService
{
    public static void PlaySuccess() => SystemSounds.Asterisk.Play();

    public static void PlayFailure() => SystemSounds.Hand.Play();
}
