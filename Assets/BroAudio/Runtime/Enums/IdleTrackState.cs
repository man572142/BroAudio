namespace Ami.BroAudio.Runtime
{
    /// <summary>
    /// What an idle mixer track rests at, which is where a sound can start on it without moving it.
    /// <para>
    /// The order matters: the shipped mixer authors its tracks in it, and <see cref="EffectRouted"/> comes last because
    /// dominator tracks, which have no effect send, stop before it.
    /// </para>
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