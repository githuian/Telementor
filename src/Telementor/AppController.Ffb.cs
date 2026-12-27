using System;
using Telementor.Ffb;
using Telementor.Telemetry;

namespace Telementor
{
    /// <summary>The force feedback strength kept per car.</summary>
    public sealed partial class AppController
    {
        private readonly FfbKeeper _ffb;

        /// <summary>Follows the real sim only: the demo car has no wheel to set.</summary>
        private void StartFfb()
        {
            _live.ConnectionChanged += _ => _ffb.Reset();
            _live.SessionInfoChanged += s => _ffb.SetCar(s.CarPath);
            _live.FrameReceived += f => _ffb.Update(f, Now);

            _ffb.Saved += (_, _) => Ui(() =>
            {
                Settings.Save();
                _tray?.Refresh();
            });
            _ffb.Restored += (_, nm) => Ui(() =>
                _tray?.Notify("FFB strength set", $"iRacing's max force is now {nm:0.0} Nm, as saved for this car."));
            _ffb.RestoreFailed += _ => Ui(() =>
                _tray?.Notify("Couldn't set the FFB strength", "iRacing kept its own strength for this car. Set it in iRacing instead."));
        }

        public void SetRememberFfbStrength(bool on)
        {
            _ffb.SetEnabled(on);
            Settings.Save();
        }

        public void SetShowFfbStrength(bool show)
        {
            Settings.ShowFfbStrength = show;
            Settings.Save();
        }

        public void SaveFfbStrengthNow()
        {
            if (!_ffb.SaveCurrent())
                _tray?.Notify("FFB strength not known yet", "Join a session in iRacing first, with its force feedback on.");
        }

        public void SetFfbScale(int percent)
        {
            _ffb.SetScale(percent);
            Settings.Save();
            _tray?.Notify($"FFB strength for all cars: {Settings.FfbScale}%",
                "It changes once you're stopped in the pits or garage. Cars without a saved strength aren't affected.");
        }
    }
}
