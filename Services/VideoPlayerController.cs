using System;
using LibVLCSharp.Shared;

namespace PlayerTvPC.Services
{
    public class VideoPlayerController : IDisposable
    {
        private LibVLC? _vlcInstance; 
        private MediaPlayer? _mediaPlayer;
        private bool _disposed = false;

        // Propiedades de estado para sincronizar con el UI
        public bool IsFullscreen { get; private set; }
        public bool IsInitialized { get; private set; }

        public VideoPlayerController(string vlcPath)
        {
            if (string.IsNullOrEmpty(vlcPath)) throw new ArgumentException("Ruta VLC es requerida.", nameof(vlcPath));
            
            try
            {
                Core.Initialize(vlcPath);
            }
            catch
            {
                // Core puede ya estar inicializado globalmente
            }

            _vlcInstance = new LibVLC("--network-caching=1500", "--avcodec-hw=any"); 
            _mediaPlayer = new MediaPlayer(_vlcInstance);
            IsInitialized = true;
        }

        public void SetFullscreenState(bool isFullScreen)
        {
            if (IsFullscreen == isFullScreen) return;
            this.IsFullscreen = isFullScreen;
        }

        public void LoadAndPlayVideo(string videoPath)
        {
            if (_disposed) throw new ObjectDisposedException("El controlador de VideoPlayer ha sido desechado.");
            if (string.IsNullOrWhiteSpace(videoPath)) return;

            try
            {
                if (_mediaPlayer != null && _vlcInstance != null)
                {
                    _mediaPlayer.Stop();
                    using var media = new Media(_vlcInstance, videoPath, FromType.FromPath);
                    _mediaPlayer.Play(media);
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("VideoPlayerController.LoadAndPlayVideo", ex);
            }
        }

        public void Pause()
        {
            if (_disposed) throw new ObjectDisposedException("El controlador de VideoPlayer ha sido desechado.");
            try { _mediaPlayer?.Pause(); }
            catch (Exception ex) { App.LogCrash("VideoPlayerController.Pause", ex); }
        }

        public void Play()
        {
            if (_disposed) throw new ObjectDisposedException("El controlador de VideoPlayer ha sido desechado.");
            try { _mediaPlayer?.Play(); }
            catch (Exception ex) { App.LogCrash("VideoPlayerController.Play", ex); }
        }

        public void Stop()
        {
            if (_disposed) throw new ObjectDisposedException("El controlador de VideoPlayer ha sido desechado.");
            try { _mediaPlayer?.Stop(); }
            catch (Exception ex) { App.LogCrash("VideoPlayerController.Stop", ex); }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    if (_mediaPlayer != null)
                    {
                        try { _mediaPlayer.Stop(); } catch { }
                        _mediaPlayer.Dispose();
                        _mediaPlayer = null;
                    }

                    if (_vlcInstance != null)
                    {
                        _vlcInstance.Dispose();
                        _vlcInstance = null;
                    }

                    IsInitialized = false;
                }

                _disposed = true;
            }
        }
    }
}
