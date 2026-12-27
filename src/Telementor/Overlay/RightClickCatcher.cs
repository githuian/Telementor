using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Telementor.Overlay
{
    /// <summary>Decides which right button messages belong to the overlay.</summary>
    internal sealed class RightClickFilter
    {
        /// <summary>A press was caught, so its release has to be too.</summary>
        public bool Holding { get; private set; }

        /// <param name="over">The mouse is on the overlay, and nothing covers it there.</param>
        /// <param name="click">A whole click on the overlay has just ended.</param>
        /// <returns>True to keep the message from the window below.</returns>
        public bool Catch(int msg, bool over, out bool click)
        {
            click = false;
            if (msg == NativeMethods.WM_RBUTTONDOWN)
            {
                Holding = over;
                return over;
            }
            if (msg != NativeMethods.WM_RBUTTONUP || !Holding) return false;
            Holding = false;
            click = over;
            return true;
        }
    }

    /// <summary>
    /// Takes right-clicks on a click-through window and leaves everything else to the windows below, which
    /// Windows itself can't do per button. It needs a mouse hook. That's only there while the mouse is on the
    /// window, and has its own thread, so a busy overlay never holds up the mouse.
    /// </summary>
    internal sealed class RightClickCatcher : IDisposable
    {
        private const uint LookInterval = 30; // ms

        private readonly IntPtr _window;
        private readonly Action _clicked;
        private readonly RightClickFilter _filter = new RightClickFilter();
        private readonly NativeMethods.HookProc _proc; // kept here, or it's garbage collected while Windows uses it
        private readonly Thread _thread;
        private volatile bool _stop;
        private volatile bool _enabled = true;
        private IntPtr _hook;
        private bool _hookFailed;

        /// <param name="clicked">Called on the catcher's thread; must return at once.</param>
        public RightClickCatcher(IntPtr window, Action clicked)
        {
            _window = window;
            _clicked = clicked;
            _proc = OnMouse;
            _thread = new Thread(Run) { IsBackground = true, Name = "right-click catcher" };
            _thread.Start();
        }

        public bool Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join(1000);
        }

        private void Run()
        {
            try
            {
                while (!_stop)
                {
                    bool wanted = _filter.Holding || IsOver();
                    if (wanted && _hook == IntPtr.Zero) Hook();
                    else if (!wanted) Unhook();

                    // Windows calls the hook while this thread looks at its messages.
                    NativeMethods.MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, LookInterval, NativeMethods.QS_ALLINPUT, NativeMethods.MWMO_INPUTAVAILABLE);
                    while (NativeMethods.PeekMessageW(out _, IntPtr.Zero, 0, 0, NativeMethods.PM_REMOVE)) { }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Watching for right-clicks on the overlay stopped", ex);
            }
            finally
            {
                Unhook();
            }
        }

        private void Hook()
        {
            _hook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_MOUSE_LL, _proc, NativeMethods.GetModuleHandleW(null), 0);
            if (_hook != IntPtr.Zero || _hookFailed) return;
            _hookFailed = true;
            Log.Info($"Can't catch right-clicks on the locked overlay (Windows error {Marshal.GetLastWin32Error()})");
        }

        private void Unhook()
        {
            if (_hook == IntPtr.Zero) return;
            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            int msg = wParam.ToInt32();
            if (code >= 0 && (msg == NativeMethods.WM_RBUTTONDOWN || msg == NativeMethods.WM_RBUTTONUP))
            {
                bool caught = _filter.Catch(msg, IsOver(), out bool click);
                if (click) _clicked();
                if (caught) return new IntPtr(1);
            }
            return NativeMethods.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        private bool IsOver()
        {
            if (!_enabled || !NativeMethods.IsWindowVisible(_window)) return false;
            if (!NativeMethods.GetCursorPos(out var p) || !NativeMethods.GetWindowRect(_window, out var r)) return false;
            if (p.X < r.Left || p.X >= r.Right || p.Y < r.Top || p.Y >= r.Bottom) return false;

            // Click-through windows are skipped here, so this is the window below, unless something covers the overlay.
            IntPtr hit = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(p), NativeMethods.GA_ROOT);
            if (hit == IntPtr.Zero) return true;
            IntPtr above = _window;
            for (int i = 0; i < 500; i++)
            {
                above = NativeMethods.GetWindow(above, NativeMethods.GW_HWNDPREV);
                if (above == IntPtr.Zero) return true;
                if (above == hit) return false;
            }
            return true;
        }
    }
}
