using EasyHook;
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace VersionHookDll
{
    public class VersionHook : IEntryPoint
    {
        public const string FakeVersion = "4.2.0.0";

        private static IntPtr _fakeStringPtr = IntPtr.Zero;
        private static uint _fakeStringLen = 0;
        private static IntPtr _fakeFixedInfoPtr = IntPtr.Zero;

        private LocalHook _hookVerQuery;
        private LocalHook _hookGetInfo;
        private LocalHook _hookGetSize;

        public VersionHook(RemoteHooking.IContext InContext,String InChannelName) { }

        public void Run(RemoteHooking.IContext InContext,String InChannelName)
        {
            InstallHooks();
            RemoteHooking.WakeUpProcess();
            Thread.Sleep(Timeout.Infinite);
        }

        #region WinAPI

        [DllImport("version.dll", CharSet = CharSet.Unicode)]
        static extern bool VerQueryValueW(
            IntPtr pBlock,
            string lpSubBlock,
            out IntPtr lplpBuffer,
            out uint puLen);

        [DllImport("version.dll", CharSet = CharSet.Unicode)]
        static extern bool GetFileVersionInfoW(
            string lptstrFilename,
            uint dwHandle,
            uint dwLen,
            IntPtr lpData);

        [DllImport("version.dll", CharSet = CharSet.Unicode)]
        static extern uint GetFileVersionInfoSizeW(
            string lptstrFilename,
            out uint lpdwHandle);

        #endregion

        #region Delegates

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate bool VerQueryValueDelegate(
            IntPtr pBlock,
            string lpSubBlock,
            out IntPtr lplpBuffer,
            out uint puLen);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate bool GetFileVersionInfoDelegate(
            string file, uint handle, uint len, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate uint GetFileVersionInfoSizeDelegate(
            string file, out uint handle);

        #endregion

        private void InstallHooks()
        {
            _hookVerQuery = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "VerQueryValueW"),
                new VerQueryValueDelegate(Hook_VerQueryValueW),
                this);

            _hookGetInfo = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "GetFileVersionInfoW"),
                new GetFileVersionInfoDelegate(Hook_GetFileVersionInfoW),
                this);

            _hookGetSize = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "GetFileVersionInfoSizeW"),
                new GetFileVersionInfoSizeDelegate(Hook_GetFileVersionInfoSizeW),
                this);
        }

        #region Hook Implementations

        uint Hook_GetFileVersionInfoSizeW(string file, out uint handle)
        {
            handle = 0;
            return 4096;
        }

        bool Hook_GetFileVersionInfoW(string file, uint handle, uint len, IntPtr data)
        {
            if (data != IntPtr.Zero && len >= 4)
            {
                Marshal.WriteInt32(data, unchecked((int)0xFEEF04BD)); // VS_VERSION_INFO
            }
            return true;
        }


        bool Hook_VerQueryValueW(
            IntPtr pBlock,
            string lpSubBlock,
            out IntPtr lplpBuffer,
            out uint puLen)
        {
            lplpBuffer = IntPtr.Zero;
            puLen = 0;

            // StringFileInfo（语言无关）
            if (lpSubBlock.Contains("FileVersion") ||
                lpSubBlock.Contains("ProductVersion"))
            {
                EnsureFakeString();
                lplpBuffer = _fakeStringPtr;
                puLen = _fakeStringLen;
                return true;
            }

            // VS_FIXEDFILEINFO
            if (lpSubBlock == @"\")
            {
                EnsureFixedInfo();
                lplpBuffer = _fakeFixedInfoPtr;
                puLen = (uint)Marshal.SizeOf(typeof(VS_FIXEDFILEINFO));
                return true;
            }

            return VerQueryValueW(pBlock, lpSubBlock, out lplpBuffer, out puLen);
        }

        #endregion

        #region Helpers

        static void EnsureFakeString()
        {
            if (_fakeStringPtr != IntPtr.Zero) return;

            byte[] data = Encoding.Unicode.GetBytes(FakeVersion + "\0");
            _fakeStringLen = (uint)(FakeVersion.Length + 1);

            _fakeStringPtr = Marshal.AllocHGlobal(data.Length);
            Marshal.Copy(data, 0, _fakeStringPtr, data.Length);
        }

        static void EnsureFixedInfo()
        {
            if (_fakeFixedInfoPtr != IntPtr.Zero) return;

            var info = new VS_FIXEDFILEINFO
            {
                dwSignature = 0xFEEF04BD,
                dwStrucVersion = 0x10000,
                dwFileVersionMS = MakeMS(),
                dwFileVersionLS = MakeLS(),
                dwProductVersionMS = MakeMS(),
                dwProductVersionLS = MakeLS(),
                dwFileFlagsMask = 0x3F,
                dwFileOS = 0x40004,
                dwFileType = 1
            };

            _fakeFixedInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf(info));
            Marshal.StructureToPtr(info, _fakeFixedInfoPtr, false);
        }

        static uint MakeMS()
        {
            var v = FakeVersion.Split('.');
            return ((uint)ushort.Parse(v[0]) << 16) | ushort.Parse(v[1]);
        }

        static uint MakeLS()
        {
            var v = FakeVersion.Split('.');
            return ((uint)ushort.Parse(v[2]) << 16) | ushort.Parse(v[3]);
        }

        #endregion
    }

    [StructLayout(LayoutKind.Sequential)]
    struct VS_FIXEDFILEINFO
    {
        public uint dwSignature;
        public uint dwStrucVersion;
        public uint dwFileVersionMS;
        public uint dwFileVersionLS;
        public uint dwProductVersionMS;
        public uint dwProductVersionLS;
        public uint dwFileFlagsMask;
        public uint dwFileFlags;
        public uint dwFileOS;
        public uint dwFileType;
        public uint dwFileSubtype;
        public uint dwFileDateMS;
        public uint dwFileDateLS;
    }
}
