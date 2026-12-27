using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Telementor.Garage61;
using Telementor.Overlay;
using Telementor.Telemetry;
using Xunit;

namespace Telementor.Tests
{
    public sealed class OverlayViewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "telementor-view-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }

        private static TelemetryFrame Driving => new TelemetryFrame
        {
            SessionTime = 100, LapDistPct = 0.5f, Speed = 50, Throttle = 1, Brake = 1, Gear = 4, IsOnTrack = true,
            TrackSurface = TrackSurface.OnTrack, FfbEnabled = true, FfbMaxForce = 32.54f,
        };

        [Fact]
        public void Strength_text()
        {
            var s = new Settings();
            var f = Driving;
            Assert.Equal("FFB 32.5 Nm", OverlayView.FfbText(f, s));
            f.FfbEnabled = false;
            Assert.Null(OverlayView.FfbText(f, s));
            f = Driving;
            f.FfbMaxForce = 0;
            Assert.Null(OverlayView.FfbText(f, s));
            s.ShowFfbStrength = false;
            Assert.Null(OverlayView.FfbText(Driving, s));
        }

        /// <summary>Set TELEMENTOR_PICTURES to a folder to keep the pictures.</summary>
        [Theory]
        [InlineData(534, 116)] // a short overlay
        [InlineData(516, 236)] // the default size
        [InlineData(256, 116)] // the smallest
        public void Draws_the_strength(int width, int height)
        {
            byte[] with = Array.Empty<byte>(), without = Array.Empty<byte>();
            OnStaThread(() =>
            {
                with = Draw(width, height, show: true);
                without = Draw(width, height, show: false);
            });
            Assert.False(with.SequenceEqual(without));
        }

        private byte[] Draw(int width, int height, bool show)
        {
            var settings = Settings.Load(Path.Combine(_folder, "settings.json"));
            settings.LapsFolder = Path.Combine(_folder, "laps");
            settings.ShowFfbStrength = show;
            var app = new AppController(Dispatcher.CurrentDispatcher, settings,
                new Garage61Client(Path.Combine(_folder, "login.dat")), Path.Combine(_folder, "team"));
            app.OnConnectionChanged(true);
            app.OnFrame(Driving);

            var view = new OverlayView(app);
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(view);

            var folder = Environment.GetEnvironmentVariable("TELEMENTOR_PICTURES");
            if (show && !string.IsNullOrEmpty(folder))
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var file = File.Create(Path.Combine(folder, $"overlay-{width}x{height}.png"));
                png.Save(file);
            }
            var pixels = new byte[width * height * 4];
            bmp.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        private static void OnStaThread(Action action)
        {
            ExceptionDispatchInfo? error = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }
    }
}
