namespace Ami.BroAudio.Runtime
{
    /// <summary>
    /// What an idle mixer track rests at, which is where a sound can start on it without moving it.
    /// </summary>
    public enum IdleTrackState
    {
        /// <summary>At full volume, with its effect send muted.</summary>
        Dry,
        /// <summary>Muted, along with its effect send.</summary>
        Silent,
        /// <summary>Muted, with its effect send at full volume.</summary>
        EffectRouted,
    }
}