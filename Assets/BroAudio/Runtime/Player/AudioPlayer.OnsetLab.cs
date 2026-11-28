namespace Ami.BroAudio.Runtime
{
    public partial class AudioPlayer
    {
        /// <summary>
        /// TEMPORARY onset-lab switch, never commit. False is the shipped routing (level on the mixer track, pooled
        /// tracks parked at -80 dB); true is the split-volume fix (level on AudioSource.volume, tracks rest at 0 dB).
        /// BroAudioOnsetLab flips it between scenarios and re-parks the free tracks to match.
        /// </summary>
        public static bool LabSplitVolume;
    }
}
