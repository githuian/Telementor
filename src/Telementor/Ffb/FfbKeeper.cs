using System;
using Telementor.Telemetry;

namespace Telementor.Ffb
{
    /// <summary>
    /// Remembers iRacing's force feedback strength per car, and puts it back when that car is loaded.
    /// Strength is the sim's max force in Nm: lower is stronger. It learns a value when it changes while
    /// nothing else explains the change, and only ever sets one while the car stands in the pits or garage.
    /// Called from the telemetry and UI threads; the events are raised inside the lock, so handlers must not block.
    /// </summary>
    public sealed class FfbKeeper
    {
        /// <summary>After joining, getting in or out of the car, or a command, changes are the sim's and not the user's.</summary>
        internal const double SettleTime = 3; // s
        /// <summary>A new value must hold this long before it's saved, so a slider being dragged isn't.</summary>
        internal const double HoldTime = 1; // s
        internal const int MaxSends = 5;
        private const double SendInterval = 1; // s

        private readonly object _lock = new object();
        private readonly Settings _settings;
        private readonly Action<double> _send;

        private string? _car;
        private double? _known;     // the last value that was accounted for
        private double? _candidate; // a different one, not held long enough yet
        private double _candidateSince;
        private double _settleUntil;
        private bool? _onTrack;
        private bool _restore;
        private int _sends;
        private double _nextSend;

        public FfbKeeper(Settings settings, Action<double> send)
        {
            _settings = settings;
            _send = send;
        }

        /// <summary>A strength was saved for the car.</summary>
        public event Action<string, double>? Saved;
        /// <summary>The sim now uses the saved strength, after it was sent.</summary>
        public event Action<string, double>? Restored;
        /// <summary>The sim kept another strength although the saved one was sent several times.</summary>
        public event Action<string>? RestoreFailed;

        /// <summary>Forgets the car, for when the sim disconnects. Nothing happens until <see cref="SetCar"/>.</summary>
        public void Reset()
        {
            lock (_lock) Start(null);
        }

        public void SetCar(string carPath)
        {
            if (string.IsNullOrEmpty(carPath)) return;
            lock (_lock)
            {
                if (carPath != _car) Start(carPath);
            }
        }

        private void Start(string? car)
        {
            _car = car;
            _known = _candidate = null;
            _onTrack = null;
            BeginRestore();
        }

        private void BeginRestore()
        {
            _restore = true;
            _sends = 0;
            _nextSend = 0;
        }

        public void SetEnabled(bool on)
        {
            lock (_lock)
            {
                _settings.RememberFfbStrength = on;
                Start(_car);
            }
        }

        /// <summary>Saves the strength in use now for this car. False when it isn't known.</summary>
        public bool SaveCurrent()
        {
            lock (_lock)
            {
                if (_car == null || _known == null) return false;
                Save(_candidate ?? _known.Value);
                return true;
            }
        }

        /// <summary>
        /// Makes every saved car stronger or weaker. A car without a saved strength is saved as it is now, so it
        /// changes along with the others.
        /// </summary>
        public void SetScale(int percent)
        {
            lock (_lock)
            {
                if (_settings.RememberFfbStrength && _car != null && _known != null && _settings.GetFfbMaxForce(_car) == null)
                    Save(_known.Value);
                _settings.FfbScalePercent = percent;
                BeginRestore();
            }
        }

        public void Update(in TelemetryFrame f, double now)
        {
            lock (_lock)
            {
                // With force feedback off in the sim, another program drives the wheel: leave it alone.
                if (!_settings.RememberFfbStrength || _car == null || !f.FfbEnabled || !(f.FfbMaxForce > 0))
                {
                    _candidate = null;
                    return;
                }
                double nm = f.FfbMaxForce;

                if (_onTrack != f.IsOnTrack)
                {
                    // The sim may load its own value when you get in the car.
                    _onTrack = f.IsOnTrack;
                    _settleUntil = now + SettleTime;
                    BeginRestore();
                }
                _known ??= nm;

                if (_restore && !Restore(f, nm, now)) return;
                Learn(nm, now);
            }
        }

        /// <summary>False when this update is dealt with.</summary>
        private bool Restore(in TelemetryFrame f, double nm, double now)
        {
            var target = _settings.GetFfbMaxForce(_car);
            if (target == null)
            {
                _restore = false;
                return true;
            }
            if (Same(nm, target.Value))
            {
                _restore = false;
                _known = nm;
                _candidate = null;
                if (_sends > 0) Restored?.Invoke(_car!, nm);
                return false;
            }
            if (!Parked(f) || now < _nextSend) return true;
            if (_sends >= MaxSends)
            {
                _restore = false;
                _known = nm;
                Log.Info($"FFB strength for '{_car}' stayed at {nm:0.0} Nm after sending {target:0.0} Nm");
                // Out of the car the sim may just not be ready. Getting in tries again.
                if (f.IsOnTrack) RestoreFailed?.Invoke(_car!);
                return false;
            }
            Log.Info($"Setting FFB strength for '{_car}' from {nm:0.0} to {target:0.0} Nm");
            _sends++;
            _nextSend = now + SendInterval;
            _settleUntil = now + SettleTime;
            _send(target.Value);
            return false;
        }

        private void Learn(double nm, double now)
        {
            if (now < _settleUntil)
            {
                if (!Same(nm, _known!.Value) && _sends < MaxSends) _restore = true;
                _known = nm;
                _candidate = null;
                return;
            }
            if (Same(nm, _known!.Value))
            {
                _candidate = null;
                return;
            }
            if (_candidate == null || !Same(nm, _candidate.Value))
            {
                _candidate = nm;
                _candidateSince = now;
                return;
            }
            if (now - _candidateSince >= HoldTime) Save(nm);
        }

        private void Save(double nm)
        {
            _settings.SetFfbMaxForce(_car!, nm);
            _known = nm;
            _candidate = null;
            _restore = false;
            Log.Info($"Saved FFB strength {nm:0.0} Nm for '{_car}'");
            Saved?.Invoke(_car!, nm);
        }

        private static bool Parked(in TelemetryFrame f) =>
            Math.Abs(f.Speed) < 0.5 && (!f.IsOnTrack || f.OnPitRoad || f.TrackSurface == TrackSurface.InPitStall);

        private static bool Same(double a, double b) => Math.Abs(a - b) <= Math.Max(0.05, 0.005 * b);
    }
}
