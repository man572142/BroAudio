using System;
using UnityEngine;

namespace Ami.Extension
{
    public partial class AudioSourceProxy
    {
        private readonly Action _onVolumeModified;

        internal AudioSourceProxy(AudioSource source, Action onVolumeModified) : this(source)
        {
            _onVolumeModified = onVolumeModified;
        }

        partial void OnVolumeModified() => _onVolumeModified?.Invoke();
    }
}