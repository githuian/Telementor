using System;
using System.Runtime.InteropServices;
using WF = System.Windows.Forms;

namespace Telementor.Overlay
{
    internal static class PopupMenu
    {
        /// <summary>
        /// Opens a menu at the mouse and gives it the focus; without that it wouldn't close on a click in another
        /// program. Windows only lets the program with the latest input take the focus, and a click that was caught
        /// by a hook doesn't count, so this sends a mouse event that does nothing first.
        /// </summary>
        public static void Show(WF.ContextMenuStrip menu)
        {
            var nothing = new NativeMethods.INPUT { Type = NativeMethods.INPUT_MOUSE };
            NativeMethods.SendInput(1, new[] { nothing }, Marshal.SizeOf<NativeMethods.INPUT>());
            NativeMethods.SetForegroundWindow(menu.Handle);
            menu.Show(WF.Cursor.Position);
            NativeMethods.SetForegroundWindow(menu.Handle); // the first time, the window wasn't visible yet
        }
    }
}
