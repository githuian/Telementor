using System;
using System.Runtime.InteropServices;

namespace Telementor.Telemetry
{
    /// <summary>Commands sent to the running sim, as irsdk_broadcastMsg does in the iRacing SDK.</summary>
    public static class IrsdkCommands
    {
        private const string MessageName = "IRSDK_BROADCASTMSG";
        private const int FfbCommand = 11;       // irsdk_BroadcastFFBCommand
        private const int FfbCommandMaxForce = 0; // irsdk_FFBCommand_MaxForce
        private static readonly IntPtr Broadcast = new IntPtr(0xFFFF);
        private static uint _message;

        /// <summary>Sets the force feedback max force. A lower value makes the wheel stronger.</summary>
        public static void SetFfbMaxForce(double nm)
        {
            if (_message == 0) _message = RegisterWindowMessageW(MessageName);
            if (_message == 0 || !SendNotifyMessageW(Broadcast, _message, FfbWParam, FfbLParam(nm)))
                Log.Info($"Sending the FFB strength to iRacing failed (Windows error {Marshal.GetLastWin32Error()})");
        }

        internal static IntPtr FfbWParam => new IntPtr(FfbCommand | FfbCommandMaxForce << 16);

        /// <summary>The SDK passes a float as 16.16 fixed point.</summary>
        internal static IntPtr FfbLParam(double nm) => new IntPtr((int)(nm * 65536));

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessageW(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SendNotifyMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
