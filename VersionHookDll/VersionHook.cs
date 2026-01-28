// 项目类型：类库
// 目标框架：.NET Framework 4.6+
// 平台：x64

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

        private static IntPtr _fakeStringPtr;
        private static IntPtr _fakeFixedInfoPtr;
        private static uint _fakeStringLen;

        private LocalHook _verQueryHook;
        private LocalHook _getInfoHook;
        private LocalHook _getSizeHook;
        public VersionHook()
        {
        }

        public VersionHook(RemoteHooking.IContext context,string channelName)
        {
        }
        public void Run(RemoteHooking.IContext context, string channelName)
        {
            System.IO.File.WriteAllText(
                @"C:\temp\inject_ok.txt",
                "Run Injected OK"
            );
            InstallHooks();
            RemoteHooking.WakeUpProcess();
            Thread.Sleep(Timeout.Infinite);
        }

        void InstallHooks()
        {
            _verQueryHook = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "VerQueryValueW"),
                new VerQueryValueDelegate(Hook_VerQueryValueW),
                this);

            _getInfoHook = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "GetFileVersionInfoW"),
                new GetFileVersionInfoDelegate(Hook_GetFileVersionInfoW),
                this);

            _getSizeHook = LocalHook.Create(
                LocalHook.GetProcAddress("version.dll", "GetFileVersionInfoSizeW"),
                new GetFileVersionInfoSizeDelegate(Hook_GetFileVersionInfoSizeW),
                this);

            _verQueryHook.ThreadACL.SetExclusiveACL(new int[] { 0 });
            _getInfoHook.ThreadACL.SetExclusiveACL(new int[] { 0 });
            _getSizeHook.ThreadACL.SetExclusiveACL(new int[] { 0 });
        }

        #region WinAPI & Delegates

        [DllImport("version.dll", CharSet = CharSet.Unicode)]
        static extern bool VerQueryValueW(
            IntPtr block, string subBlock, out IntPtr buffer, out uint len);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate bool VerQueryValueDelegate(
            IntPtr block, string subBlock, out IntPtr buffer, out uint len);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate bool GetFileVersionInfoDelegate(
            string file, uint handle, uint len, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        delegate uint GetFileVersionInfoSizeDelegate(
            string file, out uint handle);

        #endregion

        uint Hook_GetFileVersionInfoSizeW(string file, out uint handle)
        {
            handle = 0;
            System.IO.File.WriteAllText(
                @"C:\temp\inject_ok.txt",
                "Hook_GetFileVersionInfoSizeW Injected OK"
            );
            return 4096;
        }

        bool Hook_GetFileVersionInfoW(string file, uint handle, uint len, IntPtr data)
        {
            if (data != IntPtr.Zero)
                Marshal.WriteInt32(data, unchecked((int)0xFEEF04BD));
            System.IO.File.WriteAllText(
                @"C:\temp\inject_ok.txt",
                "Hook_GetFileVersionInfoW Injected OK"
            );
            return true;
        }

        bool Hook_VerQueryValueW(
            IntPtr block, string subBlock, out IntPtr buffer, out uint len)
        {
            buffer = IntPtr.Zero;
            len = 0;

            if (subBlock.Contains("FileVersion") || subBlock.Contains("ProductVersion"))
            {
                EnsureFakeString();
                buffer = _fakeStringPtr;
                len = _fakeStringLen;
                return true;
            }

            if (subBlock == @"\")
            {
                EnsureFixedInfo();
                buffer = _fakeFixedInfoPtr;
                len = (uint)Marshal.SizeOf(typeof(VS_FIXEDFILEINFO));
                return true;
            }
            System.IO.File.WriteAllText(
                @"C:\temp\inject_ok.txt",
                "Hook_VerQueryValueW Injected OK"
            );
            return VerQueryValueW(block, subBlock, out buffer, out len);
        }

        static void EnsureFakeString()
        {
            if (_fakeStringPtr != IntPtr.Zero) return;

            byte[] buf = Encoding.Unicode.GetBytes(FakeVersion + "\0");
            _fakeStringLen = (uint)(FakeVersion.Length + 1);
            _fakeStringPtr = Marshal.AllocHGlobal(buf.Length);
            Marshal.Copy(buf, 0, _fakeStringPtr, buf.Length);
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
