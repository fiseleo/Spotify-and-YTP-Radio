using System;
using System.Threading.Tasks;

namespace SpotifyAndYTPRadio
{
    public sealed class WindowsAudioVolumeController : IDisposable
    {
        private struct VolumeRequest
        {
            public StreamingProvider Provider;
            public float Volume;
            public bool Muted;
            public bool RestoreFirst;
        }

        private readonly WindowsMediaBridge _mediaBridge;
        private readonly object _sync = new object();
        private bool _hasPending;
        private bool _sending;
        private bool _pendingRestoreOnly;
        private bool _disposed;
        private VolumeRequest _pending;

        public WindowsAudioVolumeController(WindowsMediaBridge mediaBridge)
        {
            _mediaBridge = mediaBridge;
        }

        public void SetProviderVolume(StreamingProvider provider, float volume, bool muted, bool restorePreviousFirst = false)
        {
            if (_disposed || _mediaBridge == null || provider == StreamingProvider.None)
                return;

            var startLoop = false;
            lock (_sync)
            {
                var mergedRestore = restorePreviousFirst || (_hasPending && _pending.RestoreFirst) || _pendingRestoreOnly;
                _pendingRestoreOnly = false;
                _pending = new VolumeRequest
                {
                    Provider = provider,
                    Volume = Math.Max(0f, Math.Min(1f, volume)),
                    Muted = muted,
                    RestoreFirst = mergedRestore
                };
                _hasPending = true;
                if (!_sending)
                {
                    _sending = true;
                    startLoop = true;
                }
            }

            if (startLoop)
            {
                _ = Task.Run(DrainQueueAsync);
            }
        }

        public void RestoreAll()
        {
            if (_disposed || _mediaBridge == null)
                return;

            var startLoop = false;
            lock (_sync)
            {
                _hasPending = false;
                _pendingRestoreOnly = true;
                if (!_sending)
                {
                    _sending = true;
                    startLoop = true;
                }
            }

            if (startLoop)
            {
                _ = Task.Run(DrainQueueAsync);
            }
        }

        private async Task DrainQueueAsync()
        {
            while (true)
            {
                bool doRestoreOnly = false;
                VolumeRequest req = default;
                lock (_sync)
                {
                    if (_disposed)
                    {
                        _sending = false;
                        return;
                    }

                    if (_pendingRestoreOnly && !_hasPending)
                    {
                        doRestoreOnly = true;
                        _pendingRestoreOnly = false;
                    }
                    else if (_hasPending)
                    {
                        req = _pending;
                        _hasPending = false;
                    }
                    else
                    {
                        _sending = false;
                        return;
                    }
                }

                try
                {
                    if (doRestoreOnly)
                    {
                        await _mediaBridge.RestoreVolumeAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        await _mediaBridge.SetVolumeAsync(req.Provider, req.Volume, req.Muted, req.RestoreFirst).ConfigureAwait(false);
                    }
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_sync)
            {
                _hasPending = false;
                _pendingRestoreOnly = false;
            }
        }
    }
}
