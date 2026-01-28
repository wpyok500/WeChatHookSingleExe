using EasyHook;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WeChatHookSingleExe
{
    public class Program : IEntryPoint
    {
        #region 全局配置
        private const string FAKE_VERSION = "4.1.6.25";
        private const string TARGET_DLL = "WeChatWin.dll";
        private const string WECHAT_PROC_NAME = "WeChat";

        private static IntPtr _fakeVersionPtr = IntPtr.Zero;
        private static LocalHook _verQueryHook;
        #endregion

        #region API 定义
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode, SetLastError = true)]
        private delegate bool VerQueryValueWDelegate(IntPtr pBlock, string lpSubBlock, out IntPtr lplpBuffer, out uint puLen);

        [DllImport("version.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool VerQueryValueW(IntPtr pBlock, string lpSubBlock, out IntPtr lplpBuffer, out uint puLen);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetModuleHandleEx(int dwFlags, IntPtr lpAddress, out IntPtr phModule);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetModuleFileName(IntPtr hModule, StringBuilder lpFilename, int nSize);
        #endregion

        static void Main(string[] args)
        {
            Console.Title = "WeChat Version Spoofer v3.1";
            Console.OutputEncoding = Encoding.UTF8;

            // A. 提权后模式：如果检测到命令行参数，说明是提权后的自己
            if (args.Length > 0 && int.TryParse(args[0], out int pid))
            {
                // 这里的 pid 是在普通权限阶段传进来的微信 PID
                RunAsInjector(pid);
                return;
            }

            // B. 启动器模式：寻找微信
            Process target = FindOrStartWeChat();
            if (target != null)
            {
                Console.WriteLine($"[+] 找到微信 (PID: {target.Id})");

                // 关键：检查当前是否已经是管理员
                if (!IsAdministrator())
                {
                    Console.WriteLine("[-] 权限不足，正在请求提权...");
                    // 将微信的 PID 作为参数传给“即将提权的自己”
                    ElevateSelf(target.Id);
                }
                else
                {
                    // 如果已经是管理员（比如手动右键运行），直接注入
                    RunAsInjector(target.Id);
                }
            }
            Console
        }

        #region 启动器与注入器逻辑 (同前)
        private static Process FindOrStartWeChat()
        {
            var procs = Process.GetProcessesByName(WECHAT_PROC_NAME);
            if (procs.Length > 0) return procs[0];

            string path = GetWeChatPath();
            if (string.IsNullOrEmpty(path)) return null;

            Process p = Process.Start(path);
            p.WaitForInputIdle(5000);
            return p;
        }

        private static string GetWeChatPath()
        {
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WeChat_Original.exe");
            if (File.Exists(local)) return local;
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Tencent\WeChat"))
            {
                var dir = key?.GetValue("InstallPath") as string;
                return !string.IsNullOrEmpty(dir) ? Path.Combine(dir, "WeChat.exe") : null;
            }
        }

        private static void ElevateAndInject(int pid)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Process.GetCurrentProcess().MainModule.FileName,
                    Arguments = pid.ToString(),
                    Verb = "runas",
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private static void RunAsInjector(int pid)
        {
            try
            {
                string dllPath = typeof(Program).Assembly.Location;
                RemoteHooking.Inject(pid, InjectionOptions.DoNotRequireStrongName, dllPath, dllPath, "WeChatHook", pid);
                Process.GetProcessById(pid).WaitForExit();
            }
            catch (Exception ex) { Console.WriteLine(ex.Message); }
        }
        #endregion

        #region Payload (核心拦截逻辑)

        public Program(RemoteHooking.IContext context, string channelName, int pid) { }

        public void Run(RemoteHooking.IContext context, string channelName, int pid)
        {
            try
            {
                // 1. 预分配伪造版本号内存（持久化，不释放直到进程结束）
                byte[] vBytes = Encoding.Unicode.GetBytes(FAKE_VERSION + "\0");
                _fakeVersionPtr = Marshal.AllocHGlobal(vBytes.Length);
                Marshal.Copy(vBytes, 0, _fakeVersionPtr, vBytes.Length);

                // 2. 安装 Hook
                _verQueryHook = LocalHook.Create(
                    LocalHook.GetProcAddress("version.dll", "VerQueryValueW"),
                    new VerQueryValueWDelegate(Hook_VerQueryValueW),
                    this);

                _verQueryHook.ThreadACL.SetExclusiveACL(new int[0]);
                RemoteHooking.WakeUpProcess();

                // 3. 阻塞等待微信关闭
                Process.GetProcessById(pid).WaitForExit();
            }
            catch { }
            finally
            {
                _verQueryHook?.Dispose();
                if (_fakeVersionPtr != IntPtr.Zero) Marshal.FreeHGlobal(_fakeVersionPtr);
            }
        }

        private static bool Hook_VerQueryValueW(IntPtr pBlock, string lpSubBlock, out IntPtr lplpBuffer, out uint puLen)
        {
            // A. 执行原始调用
            bool result = VerQueryValueW(pBlock, lpSubBlock, out lplpBuffer, out puLen);

            // B. 过滤逻辑：
            // 1. 原始查询必须成功 
            // 2. 路径必须包含 \\StringFileInfo（过滤掉二进制版本结构查询）
            if (result && !string.IsNullOrEmpty(lpSubBlock) &&
                lpSubBlock.StartsWith("\\StringFileInfo", StringComparison.OrdinalIgnoreCase))
            {
                // 3. 精准匹配版本字段
                if (lpSubBlock.EndsWith("FileVersion", StringComparison.OrdinalIgnoreCase) ||
                    lpSubBlock.EndsWith("ProductVersion", StringComparison.OrdinalIgnoreCase))
                {
                    // 4. 调用源验证（确保是微信核心模块在查询）
                    if (IsCallerFromWeChatWin())
                    {
                        lplpBuffer = _fakeVersionPtr;
                        puLen = (uint)FAKE_VERSION.Length;
                        return true;
                    }
                }
            }
            return result;
        }

        private static bool IsCallerFromWeChatWin()
        {
            try
            {
                // 1. 使用你 IDE 提示中存在的 ReturnAddress 属性
                IntPtr retAddr = HookRuntimeInfo.ReturnAddress;

                // 2. 只有在地址有效时才继续
                if (retAddr != IntPtr.Zero)
                {
                    // 3. 通过地址查询所属模块句柄 (使用 0x04 | 0x02 标志)
                    if (GetModuleHandleEx(0x00000004 | 0x00000002, retAddr, out IntPtr hMod))
                    {
                        StringBuilder sb = new StringBuilder(260);
                        GetModuleFileName(hMod, sb, sb.Capacity);

                        // 4. 这里的 TARGET_DLL 应该是 "WeChatWin.dll"
                        return Path.GetFileName(sb.ToString()).Equals(TARGET_DLL, StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                // 异常时返回 false，确保微信不会崩溃
            }
            return false;
        }

        #endregion
    }
}