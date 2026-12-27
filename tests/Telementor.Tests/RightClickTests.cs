using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Telementor.Overlay;
using Xunit;
using WF = System.Windows.Forms;

namespace Telementor.Tests
{
    public sealed class RightClickTests
    {
        private const int Move = 0x200, LeftDown = 0x201, LeftUp = 0x202, Down = 0x204, Up = 0x205;

        [Fact]
        public void Catches_a_whole_click_on_the_overlay()
        {
            var f = new RightClickFilter();
            Assert.True(f.Catch(Down, true, out bool click));
            Assert.False(click);
            Assert.True(f.Holding);
            Assert.True(f.Catch(Up, true, out click));
            Assert.True(click);
            Assert.False(f.Holding);
        }

        [Fact]
        public void Leaves_other_clicks_alone()
        {
            var f = new RightClickFilter();
            foreach (int msg in new[] { Move, LeftDown, LeftUp, Up }) Assert.False(f.Catch(msg, true, out _));
            Assert.False(f.Catch(Down, false, out _));
            Assert.False(f.Catch(Up, true, out bool click)); // pressed elsewhere: the other window needs the release
            Assert.False(click);
        }

        [Fact]
        public void Dragging_off_the_overlay_is_no_click_but_the_release_is_still_caught()
        {
            var f = new RightClickFilter();
            Assert.True(f.Catch(Down, true, out _));
            Assert.True(f.Catch(Up, false, out bool click));
            Assert.False(click);
        }

        /// <summary>A layered click-through window, like the locked overlay.</summary>
        private sealed class ClickThrough : WF.Form
        {
            protected override bool ShowWithoutActivation => true;
            protected override WF.CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x20 | 0x80000 | 0x08000000 | 0x8; // transparent, layered, no activate, topmost
                    return p;
                }
            }
        }

        /// <summary>
        /// The real mouse on real windows. It takes over the mouse for about two seconds, so it only runs on the build
        /// machine, or with TELEMENTOR_REAL_MOUSE set.
        /// </summary>
        [Fact]
        public void Real_right_clicks_open_the_menu_and_do_not_reach_the_window_below()
        {
            if (Environment.GetEnvironmentVariable("CI") == null && Environment.GetEnvironmentVariable("TELEMENTOR_REAL_MOUSE") == null) return;
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try { RealClicks(); }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.True(error == null, error?.ToString());
        }

        private static void RealClicks()
        {
            GetCursorPos(out var before);
            int belowLeft = 0, belowRight = 0, clicks = 0;
            using var below = new WF.Form
            {
                FormBorderStyle = WF.FormBorderStyle.None, StartPosition = WF.FormStartPosition.Manual, TopMost = true, ShowInTaskbar = false,
                Bounds = new System.Drawing.Rectangle(200, 200, 400, 300),
            };
            below.MouseDown += (_, e) => { if (e.Button == WF.MouseButtons.Left) belowLeft++; else if (e.Button == WF.MouseButtons.Right) belowRight++; };
            using var overlay = new ClickThrough
            {
                FormBorderStyle = WF.FormBorderStyle.None, StartPosition = WF.FormStartPosition.Manual, TopMost = true, ShowInTaskbar = false,
                Bounds = new System.Drawing.Rectangle(200, 200, 200, 300), Opacity = 0.7,
            };
            using var menu = new WF.ContextMenuStrip();
            menu.Items.Add("One");
            menu.Items.Add("Two");
            below.Show();
            overlay.Show();
            overlay.Bounds = new System.Drawing.Rectangle(200, 200, 200, 300);
            using var catcher = new RightClickCatcher(overlay.Handle, () => overlay.BeginInvoke(new Action(() =>
            {
                clicks++;
                PopupMenu.Show(menu);
            })));
            try
            {
                Click(300, 300, right: true);
                Assert.Equal((1, 0), (clicks, belowRight));
                Assert.True(menu.Visible);
                Assert.Equal(menu.Handle, GetForegroundWindow());

                Click(230, 450, right: false); // beside the menu: closes it
                Assert.False(menu.Visible);

                int left = belowLeft;
                Click(300, 300, right: false);
                Assert.Equal(left + 1, belowLeft); // the left button still goes through

                Click(500, 300, right: true); // beside the overlay
                Assert.Equal((1, 1), (clicks, belowRight));

                catcher.Enabled = false; // unlocked: the overlay handles it by itself
                Click(300, 300, right: true);
                Assert.Equal((1, 2), (clicks, belowRight));
                catcher.Enabled = true;

                below.BringToFront(); // now it covers the overlay
                Click(300, 300, right: true);
                Assert.Equal((1, 3), (clicks, belowRight));
            }
            finally
            {
                SetCursorPos(before.X, before.Y);
            }
        }

        private static void Click(int x, int y, bool right)
        {
            SetCursorPos(x, y);
            Pump(120);
            mouse_event(right ? 0x08u : 0x02u, 0, 0, 0, UIntPtr.Zero);
            Pump(50);
            mouse_event(right ? 0x10u : 0x04u, 0, 0, 0, UIntPtr.Zero);
            Pump(150);
        }

        private static void Pump(int ms)
        {
            for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(5)) WF.Application.DoEvents();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X, Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    }
}
