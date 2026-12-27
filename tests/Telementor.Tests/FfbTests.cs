using System;
using System.Collections.Generic;
using System.IO;
using Telementor.Ffb;
using Telementor.Telemetry;
using Xunit;

namespace Telementor.Tests
{
    public sealed class FfbTests
    {
        /// <summary>A sim that takes the command, run at 60 updates/s.</summary>
        private sealed class Sim
        {
            public readonly Settings Settings = new Settings();
            public readonly FfbKeeper Keeper;
            public readonly List<double> Sent = new List<double>();
            public int Restored, Failed;
            public bool Obeys = true;
            public double Nm = 40;
            public TelemetryFrame Frame = new TelemetryFrame { FfbEnabled = true, TrackSurface = TrackSurface.NotInWorld };
            private double _now = 1000;

            public Sim()
            {
                Keeper = new FfbKeeper(Settings, nm => { Sent.Add(nm); if (Obeys) Nm = nm; });
                Keeper.Restored += (_, _) => Restored++;
                Keeper.RestoreFailed += _ => Failed++;
            }

            public void Run(double seconds)
            {
                for (double end = _now + seconds; _now < end; _now += 1 / 60.0)
                {
                    Frame.FfbMaxForce = (float)Nm;
                    Keeper.Update(Frame, _now);
                }
            }

            public void Join(string car, double nm)
            {
                Keeper.Reset();
                Garage();
                Nm = nm;
                Keeper.SetCar(car);
                Run(5);
            }

            public void Garage() { Frame.IsOnTrack = false; Frame.Speed = 0; Frame.TrackSurface = TrackSurface.NotInWorld; }
            public void PitStall() { Frame.IsOnTrack = true; Frame.Speed = 0; Frame.TrackSurface = TrackSurface.InPitStall; }
            public void Drive() { Frame.IsOnTrack = true; Frame.Speed = 50; Frame.TrackSurface = TrackSurface.OnTrack; }
        }

        [Fact]
        public void Is_on_by_default() => Assert.True(new Settings().RememberFfbStrength);

        [Fact]
        public void Leaves_a_car_without_a_saved_strength_alone()
        {
            var sim = new Sim();
            sim.Join("mx5", 40);
            sim.PitStall(); sim.Run(10);
            sim.Drive(); sim.Run(10);
            Assert.Empty(sim.Sent);
            Assert.Empty(sim.Settings.CarFfbMaxForce);
        }

        [Fact]
        public void Learns_a_change_while_driving_and_restores_it_next_time()
        {
            var sim = new Sim();
            sim.Join("mx5", 40);
            sim.Drive(); sim.Run(10);
            sim.Nm = 15; sim.Run(2);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);

            sim.Join("gt3", 15);
            sim.Drive(); sim.Run(10);
            sim.Nm = 50; sim.Run(2);

            sim.Join("mx5", 50);
            Assert.Equal(new[] { 15.0 }, sim.Sent);
            Assert.Equal(1, sim.Restored);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);
            Assert.Equal(50, sim.Settings.CarFfbMaxForce["gt3"]);
        }

        [Fact]
        public void Does_not_save_a_slider_on_the_move()
        {
            var sim = new Sim();
            sim.Join("mx5", 40);
            for (int i = 0; i < 20; i++) { sim.Nm -= 1; sim.Run(0.2); }
            Assert.Empty(sim.Settings.CarFfbMaxForce);
            sim.Run(2);
            Assert.Equal(20, sim.Settings.CarFfbMaxForce["mx5"]);
        }

        [Fact]
        public void Never_sends_while_on_track()
        {
            var sim = new Sim();
            sim.Settings.SetFfbMaxForce("mx5", 15);
            sim.Drive();
            sim.Keeper.SetCar("mx5");
            sim.Run(10);
            sim.Frame.Speed = 0; sim.Run(10); // stopped, but on the track
            Assert.Empty(sim.Sent);
            sim.PitStall(); sim.Run(1);
            Assert.Equal(new[] { 15.0 }, sim.Sent);
        }

        [Fact]
        public void Puts_it_back_when_the_sim_loads_its_own_value_on_getting_in()
        {
            var sim = new Sim();
            sim.Settings.SetFfbMaxForce("mx5", 15);
            sim.Join("mx5", 40);
            sim.PitStall(); sim.Run(1);
            sim.Nm = 40; sim.Run(5);
            Assert.Equal(15, sim.Nm);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);
        }

        [Fact]
        public void Gives_up_when_the_sim_does_not_obey_and_keeps_the_saved_value()
        {
            var sim = new Sim { Obeys = false };
            sim.Settings.SetFfbMaxForce("mx5", 15);
            sim.Join("mx5", 40);
            sim.PitStall(); sim.Run(60);
            Assert.InRange(sim.Sent.Count, 1, 2 * FfbKeeper.MaxSends);
            Assert.Equal(1, sim.Failed);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);
        }

        [Fact]
        public void Does_not_use_the_old_car_until_the_new_one_is_known()
        {
            var sim = new Sim();
            sim.Settings.SetFfbMaxForce("mx5", 15);
            sim.Join("mx5", 15);
            sim.Keeper.Reset();
            sim.Nm = 40; sim.Run(10);
            Assert.Empty(sim.Sent);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void Does_nothing_when_turned_off_or_without_force_feedback(bool remember, bool ffb)
        {
            var sim = new Sim();
            sim.Settings.SetFfbMaxForce("mx5", 15);
            sim.Settings.RememberFfbStrength = remember;
            sim.Frame.FfbEnabled = ffb;
            sim.Join("mx5", 40);
            sim.Nm = 30; sim.Run(10);
            Assert.Empty(sim.Sent);
            Assert.Equal(15, sim.Settings.CarFfbMaxForce["mx5"]);
        }

        [Fact]
        public void Scale_moves_every_car_and_survives_a_new_change()
        {
            var sim = new Sim();
            sim.Settings.SetFfbMaxForce("gt3", 50);
            sim.Join("mx5", 20); // not saved yet: joins in with what it has now
            sim.Keeper.SetScale(125);
            sim.Run(5);
            Assert.Equal(16, sim.Nm, 3);
            Assert.Equal(40, sim.Settings.GetFfbMaxForce("gt3")!.Value, 3);

            sim.Nm = 24; sim.Run(3); // changed by hand at 125%
            Assert.Equal(24, sim.Settings.GetFfbMaxForce("mx5")!.Value, 3);
            sim.Keeper.SetScale(100); sim.Run(5);
            Assert.Equal(30, sim.Nm, 3);
        }

        [Fact]
        public void Strength_has_a_limit()
        {
            var s = new Settings { FfbScalePercent = 9000 };
            s.CarFfbMaxForce = new Dictionary<string, double> { ["a"] = 13, ["b"] = 0.1, ["c"] = -5, ["d"] = double.NaN };
            Assert.Equal(10, s.GetFfbMaxForce("a")!.Value, 3);
            Assert.Equal(Settings.MinFfbMaxForce, s.GetFfbMaxForce("b"));
            Assert.Null(s.GetFfbMaxForce("c"));
            Assert.Null(s.GetFfbMaxForce("d"));
        }

        [Fact]
        public void Settings_file_keeps_the_strengths()
        {
            string dir = Path.Combine(Path.GetTempPath(), "telementor-ffb-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(dir, "settings.json");
                var s = Settings.Load(path);
                s.SetFfbMaxForce("mx5", 15.5);
                s.FfbScalePercent = 110;
                s.RememberFfbStrength = false;
                s.Save();
                var again = Settings.Load(path);
                Assert.Equal(15.5 / 1.1, again.GetFfbMaxForce("mx5")!.Value, 2);
                Assert.False(again.RememberFfbStrength);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        }

        [Fact]
        public void Command_is_packed_as_the_sdk_does()
        {
            Assert.Equal(new IntPtr(11), IrsdkCommands.FfbWParam);
            Assert.Equal(new IntPtr(0x000F8000), IrsdkCommands.FfbLParam(15.5));
        }

        [Fact]
        public void Reads_the_strength_from_telemetry()
        {
            var layout = new VarLayout
            {
                SteeringWheelMaxForceNm = new VarAccessor(0, IrsdkVarType.Float),
                SteeringFFBEnabled = new VarAccessor(4, IrsdkVarType.Bool),
            };
            var rec = new byte[5];
            BitConverter.GetBytes(32.5f).CopyTo(rec, 0);
            Assert.Equal(32.5f, layout.Read(rec).FfbMaxForce);
            Assert.False(layout.Read(rec).FfbEnabled);
        }
    }
}
