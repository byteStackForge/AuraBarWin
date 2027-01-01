namespace AuraBarWin.Core.Audio;

public static class SpectrumVolumeGainPolicy
{
    public static float ResolveGain(bool linkWithSystemVolume, bool isMuted, float masterVolumeScalar)
    {
        if (!linkWithSystemVolume)
        {
            return 1.0f;
        }

        if (isMuted)
        {
            return 0.0f;
        }

        return Math.Clamp(masterVolumeScalar, 0.0f, 1.0f);
    }
}
