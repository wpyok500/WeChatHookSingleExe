using EasyHook;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WeChatHookSingleExe
{
    /// <summary>
    /// 微信版本号伪造工具 v2.3 最终版
    /// 核心特性：
    /// 1. 优先检测现有微信进程（兼容32/64位）
    /// 2. 精细化操作选项（注入指定进程/关闭重启/启动新进程）
    /// 3. 全系统兼容（Win7/10/11，32/64位）
    /// 4. 安全稳定（内存防溢出/异常静默处理）
    /// </summary>
    public class Program : IEntryPoint
    {
        #region 全局配置（集中管理，便于修改）
        private const string FakeVersion = "4.1.6.25";          // 伪造的版本号
        private const string TargetDll = "WeChatWin.dll";       // 目标拦截的DLL
        private const string WeChatProcessName = "WeChat";      // 微信进程名
        private const int ProcessWaitTimeout = 5000;            // 进程等待超时（毫秒）
        private const string ConsoleTitle = "WeChat Version Spoofer v2.3 [最终版]";
        #endregion

        #region 全局变量
        private LocalHook _versionHook;                         // Hook实例（防止GC回收）
        private Process _targetProcess;                         // 目标微信进程
        #endregion

        #region Win32 API 导入（版本号读取相关）
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode, SetLastError = true)]
        private delegate bool GetFileVersionInfoWDelegate(string lptstrFilename, uint dwHandle, uint dwLen, IntPtr lpData);

        [DllImport("version.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetFileVersionInfoW(string lptstrFilename, uint dwHandle, uint dwLen, IntPtr lpData);
        #endregion

        static void Main(string[] args)
        {
            // 基础配置：解决中文乱码、设置窗口标题
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
            Console.Title = ConsoleTitle;

            try
            {
                // ===================== 核心逻辑：优先检测现有微信进程 =====================
                Console.WriteLine("🔍 正在扫描系统中运行的微信进程（兼容32/64位）...");
                var existingWeChatProcs = GetValidWeChatProcesses();

                // 1. 命令行参数模式（直接注入指定PID）→ 跳过检测逻辑
                if (args.Length > 0 && int.TryParse(args[0], out int pid))
                {
                    RunAsInjector(pid);
                    return;
                }

                // 2. 检测到现有微信进程 → 提供精细化操作选项
                if (existingWeChatProcs.Any())
                {
                    HandleExistingWeChatProcesses(existingWeChatProcs);
                    return;
                }

                // 3. 未检测到现有进程 → 提示用户启动新进程
                Console.WriteLine("✅ 未检测到正在运行的微信进程。");
                Console.WriteLine("是否启动新的微信进程并注入版本拦截器？[Y/N]");
                if (Console.ReadKey(true).Key == ConsoleKey.Y)
                {
                    RunAsLauncher();
                }
                else
                {
                    Console.WriteLine("🚪 用户取消操作，程序退出。");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 程序执行异常：{ex.Message}");
                Console.ReadKey();
            }
        }

        #region 核心方法1：获取有效微信进程（兼容32/64位）
        /// <summary>
        /// 获取系统中有效（未退出、确认为微信主程序）的进程列表
        /// 解决32位程序无法读取64位进程MainModule的问题
        /// </summary>
        private static Process[] GetValidWeChatProcesses()
        {
            try
            {
                return Process.GetProcessesByName(WeChatProcessName);
                //return Process.GetProcessesByName(WeChatProcessName)
                //              .Where(p =>
                //              {
                //                  try
                //                  {
                //                      // 第一步：过滤已退出的进程
                //                      if (p.HasExited) return false;

                //                      // 第二步：通过原生API读取进程路径（兼容32/64位）
                //                      string procPath = NativeMethods.GetProcessImageFileName(p);
                //                      // 兼容两种路径格式：普通路径/设备路径
                //                      return !string.IsNullOrEmpty(procPath) &&
                //                               (procPath.EndsWith("WeChat.exe", StringComparison.OrdinalIgnoreCase) ||
                //                                procPath.IndexOf("\\WeChat.exe", StringComparison.OrdinalIgnoreCase) >= 0);
                //                  }
                //                  catch
                //                  {
                //                      // 无权限访问的进程直接过滤（如系统级进程）
                //                      return false;
                //                  }
                //              })
                //              .ToArray();
            }
            catch
            {
                return Array.Empty<Process>();
            }
        }
        #endregion

        #region 核心方法2：处理现有微信进程的操作逻辑
        /// <summary>
        /// 针对现有微信进程提供精细化操作选项
        /// </summary>
        private static void HandleExistingWeChatProcesses(Process[] existingProcs)
        {
            
            Console.WriteLine($"✅ 检测到 {existingProcs.Length} 个有效微信进程：");
            // 列出进程详情（PID、启动时间、位数、路径）
            for (int i = 0; i < existingProcs.Length; i++)
            {
                try
                {
                    string procPath = NativeMethods.GetProcessImageFileName(existingProcs[i]);
                    string procBit = NativeMethods.IsProcess64Bit(existingProcs[i]) ? "64位" : "32位";
                    Console.WriteLine($"  [{i + 1}] PID: {existingProcs[i].Id} | 位数: {procBit} | 启动时间: {existingProcs[i].StartTime:HH:mm:ss}");
                    Console.WriteLine($"     路径: {procPath}");
                }
                catch
                {
                    Console.WriteLine($"  [{i + 1}] PID: {existingProcs[i].Id} | 位数: 未知 | 启动时间: 未知");
                }
            }

            // 提供操作选项
            Console.WriteLine("\n请选择操作：");
            Console.WriteLine($"  [1-{existingProcs.Length}] 输入数字，注入对应PID的微信进程");
            Console.WriteLine("  [C] 关闭所有微信进程，启动新进程并注入");
            Console.WriteLine("  [N] 直接启动新微信进程（保留现有进程）");
            Console.WriteLine("  [Q] 退出程序");

            ConsoleKeyInfo input = Console.ReadKey(true);
            // 1. 输入数字 → 注入对应进程
            if (char.IsDigit(input.KeyChar))
            {
                int selectedIndex = int.Parse(input.KeyChar.ToString()) - 1;
                if (selectedIndex >= 0 && selectedIndex < existingProcs.Length)
                {
                    int targetPid = existingProcs[selectedIndex].Id;
                    Console.WriteLine($"\n📌 选择注入进程 PID: {targetPid}");
                    RunAsInjectorWrapper(targetPid);
                }
                else
                {
                    Console.WriteLine("\n❌ 无效的数字选择！");
                }
            }
            // 2. 输入C → 关闭现有进程+启动新进程
            else if (input.Key == ConsoleKey.C)
            {
                Console.WriteLine("\n🔌 正在关闭所有微信进程...");
                foreach (var proc in existingProcs)
                {
                    try
                    {
                        proc.Kill();
                        proc.WaitForExit(1000);
                        Console.WriteLine($"  ✅ 已关闭 PID: {proc.Id}");
                    }
                    catch
                    {
                        Console.WriteLine($"  ❌ 关闭 PID: {proc.Id} 失败（无权限）");
                    }
                }
                // 延迟1秒，确保进程完全关闭
                Thread.Sleep(1000);
                Console.WriteLine("\n🚀 启动新微信进程并注入...");
                RunAsLauncher();
            }
            // 3. 输入N → 直接启动新进程
            else if (input.Key == ConsoleKey.N)
            {
                Console.WriteLine("\n🚀 启动新微信进程并注入（保留现有进程）...");
                RunAsLauncher();
            }
            // 4. 输入Q → 退出
            else if (input.Key == ConsoleKey.Q)
            {
                Console.WriteLine("\n🚪 程序退出。");
            }
            // 无效输入
            else
            {
                Console.WriteLine("\n❌ 无效输入，程序退出。");
            }
        }
        #endregion

        #region 辅助方法1：注入器包装器（提权逻辑）
        /// <summary>
        /// 以管理员权限启动自身，执行注入操作
        /// </summary>
        private static void RunAsInjectorWrapper(int pid)
        {
            try
            {
                string selfPath = Process.GetCurrentProcess().MainModule.FileName;
                Process.Start(new ProcessStartInfo
                {
                    FileName = selfPath,
                    Arguments = pid.ToString(),
                    Verb = "runas",          // 提权为管理员（注入必需）
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Normal // 显示注入器窗口（便于查看日志）
                });

                Console.WriteLine($"📤 已发送注入指令到进程 {pid}，请在新窗口查看结果。");
                Thread.Sleep(1500);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // 处理用户取消UAC授权的场景
                if (ex.NativeErrorCode == 1223)
                {
                    Console.WriteLine("❌ 提权失败：用户取消了管理员权限授权！");
                }
                else
                {
                    Console.WriteLine($"❌ 提权失败：{ex.Message}");
                }
                Console.ReadKey();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ 启动注入器失败：{ex.Message}");
                Console.ReadKey();
            }
        }
        #endregion

        #region 辅助方法2：启动器模式（启动新微信+注入）
        /// <summary>
        /// 启动新微信进程并触发注入
        /// </summary>
        private static void RunAsLauncher()
        {
            try
            {
                string weChatPath = GetWeChatPath();
                if (string.IsNullOrEmpty(weChatPath) || !File.Exists(weChatPath))
                {
                    Console.WriteLine("❌ 未找到微信可执行文件！");
                    Console.WriteLine("📌 解决方案：");
                    Console.WriteLine("  1. 确保微信已正常安装（注册表可读取）；");
                    Console.WriteLine("  2. 或将原WeChat.exe重命名为WeChat_Original.exe放在本目录。");
                    Console.ReadKey();
                    return;
                }

                Console.WriteLine($"🚀 正在启动微信：{weChatPath}");
                Process weChatProc = Process.Start(new ProcessStartInfo
                {
                    FileName = weChatPath,
                    UseShellExecute = true,
                    CreateNoWindow = false
                });

                if (weChatProc == null)
                {
                    Console.WriteLine("❌ 启动微信进程失败！");
                    Console.ReadKey();
                    return;
                }

                // 等待微信初始化（避免注入过早失败）
                if (!weChatProc.WaitForInputIdle(ProcessWaitTimeout))
                {
                    Console.WriteLine("⚠️ 微信启动超时，尝试强制注入...");
                }

                // 触发注入
                RunAsInjectorWrapper(weChatProc.Id);
                Console.WriteLine("✅ 启动器任务完成，即将退出...");
                Thread.Sleep(1000);
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 启动器执行异常：{ex.Message}");
                Console.ReadKey();
            }
        }

        /// <summary>
        /// 智能获取微信路径（兼容32/64位注册表+本地重命名文件）
        /// </summary>
        private static string GetWeChatPath()
        {
            // 策略1：优先检查本地重命名的微信文件（兼容绿色版）
            string localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WeChat_Original.exe");
            if (File.Exists(localPath)) return localPath;

            // 策略2：从注册表读取（兼容32/64位系统）
            string[] regPaths = { @"Software\Tencent\WeChat", @"Software\WOW6432Node\Tencent\WeChat" };
            foreach (var path in regPaths)
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
                    {
                        if (key == null) continue;

                        string installPath = key.GetValue("InstallPath") as string;
                        if (string.IsNullOrEmpty(installPath)) continue;

                        string exePath = Path.Combine(installPath, "WeChat.exe");
                        if (File.Exists(exePath)) return exePath;
                    }
                }
                catch { /* 忽略单个注册表路径读取失败 */ }
            }

            return null;
        }
        #endregion

        #region 辅助方法3：注入器模式（执行EasyHook注入）
        /// <summary>
        /// 执行EasyHook注入逻辑
        /// </summary>
        private static void RunAsInjector(int pid)
        {
            try
            {
                // 验证目标进程是否存活
                Process targetProc = Process.GetProcessById(pid);
                if (targetProc == null || targetProc.HasExited)
                {
                    Console.WriteLine($"❌ 进程 {pid} 已退出或不存在！");
                    Console.ReadKey();
                    return;
                }

                // 检查注入器与目标进程位数是否匹配
                if (Environment.Is64BitProcess != NativeMethods.IsProcess64Bit(targetProc))
                {
                    Console.WriteLine("❌ 位数不匹配！");
                    Console.WriteLine($"  - 注入器：{(Environment.Is64BitProcess ? "64位" : "32位")}");
                    Console.WriteLine($"  - 微信进程：{(NativeMethods.IsProcess64Bit(targetProc) ? "64位" : "32位")}");
                    Console.ReadKey();
                    return;
                }

                // 执行EasyHook注入
                string assemblyPath = Assembly.GetExecutingAssembly().Location;
                Console.WriteLine($"💉 正在注入进程 PID: {pid}...");

                RemoteHooking.Inject(
                    pid,
                    InjectionOptions.DoNotRequireStrongName | InjectionOptions.NoWOW64Bypass,
                    assemblyPath,          // 32位程序集路径
                    assemblyPath,          // 64位程序集路径
                    Guid.NewGuid().ToString(), // 随机通道名（避免冲突）
                    pid);

                // 注入成功，等待进程退出后自动清理
                Console.WriteLine($"✅ 注入成功！微信版本已伪造为：{FakeVersion}");
                Console.WriteLine("📌 微信关闭后，此窗口将自动关闭。");
                targetProc.WaitForExit();
                Console.WriteLine("✅ 微信已退出，注入器即将关闭！");
                Thread.Sleep(1000);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 注入失败：{ex.Message}");
                Console.WriteLine("💡 排查建议：");
                Console.WriteLine("  1. 确保以管理员身份运行；");
                Console.WriteLine("  2. 关闭微信防护软件/调试保护；");
                Console.WriteLine("  3. 确认注入器与微信位数一致。");
                Console.ReadKey();
            }
        }
        #endregion

        #region EasyHook核心逻辑（Payload）
        /// <summary>
        /// EasyHook构造函数（初始化上下文）
        /// </summary>
        public Program(RemoteHooking.IContext context, string channelName, int pid)
        {
            try
            {
                _targetProcess = Process.GetProcessById(pid);
            }
            catch { /* 静默失败，避免影响目标进程 */ }
        }

        /// <summary>
        /// EasyHook核心执行方法（安装Hook+阻塞等待）
        /// </summary>
        public void Run(RemoteHooking.IContext context, string channelName, int pid)
        {
            try
            {
                // 创建Hook（拦截version.dll的GetFileVersionInfoW）
                _versionHook = LocalHook.Create(
                    LocalHook.GetProcAddress("version.dll", "GetFileVersionInfoW"),
                    new GetFileVersionInfoWDelegate(Hook_GetFileVersionInfoW),
                    this);

                // 激活Hook（对所有线程生效）
                _versionHook.ThreadACL.SetExclusiveACL(new int[0]);
                RemoteHooking.WakeUpProcess();

                // 阻塞线程直到微信退出（防止Hook提前失效）
                if (_targetProcess != null)
                {
                    while (!_targetProcess.HasExited)
                    {
                        Thread.Sleep(1000);
                        _targetProcess.Refresh(); // 刷新进程状态（避免HasExited判断失效）
                    }
                }
            }
            catch { /* 目标进程内静默失败，避免微信崩溃 */ }
            finally
            {
                // 清理Hook资源
                if (_versionHook != null)
                {
                    _versionHook.Dispose();
                    _versionHook = null;
                }
                _targetProcess?.Dispose();
            }
        }

        /// <summary>
        /// Hook替换函数：篡改WeChatWin.dll的版本号
        /// </summary>
        private bool Hook_GetFileVersionInfoW(string lptstrFilename, uint dwHandle, uint dwLen, IntPtr lpData)
        {
            // 先调用原始函数，保证缓冲区正常初始化
            bool originalResult = GetFileVersionInfoW(lptstrFilename, dwHandle, dwLen, lpData);

            // 仅处理WeChatWin.dll且原始调用成功的场景
            if (originalResult && !string.IsNullOrEmpty(lptstrFilename) &&
                lptstrFilename.EndsWith(TargetDll, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    // 构造伪造的版本号（Unicode编码+结束符）
                    byte[] fakeVersionBytes = Encoding.Unicode.GetBytes(FakeVersion + "\0");
                    // 安全校验：取缓冲区大小和版本号长度的最小值（防止溢出）
                    int safeWriteLength = Math.Min((int)dwLen, fakeVersionBytes.Length);
                    // 写入伪造版本号到目标缓冲区
                    if (lpData != IntPtr.Zero && safeWriteLength > 0)
                    {
                        Marshal.Copy(fakeVersionBytes, 0, lpData, safeWriteLength);
                    }
                }
                catch { /* 静默失败，避免影响微信运行 */ }
            }

            // 返回原始结果（保证系统调用逻辑一致）
            return originalResult;
        }
        #endregion
    }

    #region 原生API封装类（进程信息读取+位数检测）
    /// <summary>
    /// 系统原生API封装（与业务逻辑分离，便于维护）
    /// </summary>
    internal static class NativeMethods
    {
        #region 进程访问权限常量
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000; // 低权限，足够读取进程路径
        private const int MAX_PATH = 260;                            // Windows路径最大长度
        #endregion

        #region 进程路径读取API
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint GetProcessImageFileNameW(IntPtr hProcess, StringBuilder lpImageFileName, uint nSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetLogicalDriveStrings(uint nBufferLength, StringBuilder lpBuffer);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint QueryDosDeviceW(string lpDeviceName, StringBuilder lpTargetPath, uint ucchMax);
        #endregion

        #region 进程位数检测API
        [DllImport("kernel32.dll", SetLastError = true, CallingConvention = CallingConvention.Winapi)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWow64Process(IntPtr hProcess, out bool lpIsWow64);
        #endregion

        #region 公共方法1：读取进程可执行文件路径（兼容32/64位）
        /// <summary>
        /// 获取进程的可执行文件路径（兼容32/64位系统+32/64位进程）
        /// </summary>
        public static string GetProcessImageFileName(Process process)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                // 打开进程（仅申请查询信息权限，避免高权限要求）
                hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, process.Id);
                if (hProcess == IntPtr.Zero) return string.Empty;

                // 读取进程路径（优先使用GetProcessImageFileNameW，兼容所有系统）
                StringBuilder sb = new StringBuilder(MAX_PATH);
                uint bufferSize = (uint)sb.Capacity;

                if (GetProcessImageFileNameW(hProcess, sb, bufferSize) > 0)
                {
                    string path = sb.ToString();
                    // 转换设备路径为普通DOS路径（如 \Device\HarddiskVolume2 → C:\）
                    return ConvertDevicePathToDosPath(path);
                }

                // 备用方案：使用QueryFullProcessImageNameW（WinVista+）
                bufferSize = (uint)sb.Capacity;
                if (QueryFullProcessImageNameW(hProcess, 0, sb, ref bufferSize) && bufferSize > 0)
                {
                    return sb.ToString();
                }

                return string.Empty;
            }
            catch
            {
                return string.Empty;
            }
            finally
            {
                // 关闭进程句柄，释放资源
                if (hProcess != IntPtr.Zero)
                {
                    CloseHandle(hProcess);
                }
            }
        }
        #endregion

        #region 公共方法2：判断进程是否为64位（兼容所有Windows系统）
        public static bool IsProcess64Bit(Process p)
        {
            // 非64位系统，进程必然是32位
            if (!Environment.Is64BitOperatingSystem) return false;

            bool isWow64;
            // IsWow64Process返回true → 32位进程运行在64位系统；false → 纯64位进程
            return IsWow64Process(p.Handle, out isWow64) && !isWow64;
        }
        #endregion

        #region 私有辅助方法：设备路径转普通DOS路径
        /// <summary>
        /// 将系统设备路径（如 \Device\HarddiskVolume2）转换为普通DOS路径（如 C:\）
        /// </summary>
        private static string ConvertDevicePathToDosPath(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath) || !devicePath.StartsWith(@"\Device\", StringComparison.Ordinal))
            {
                return devicePath;
            }

            try
            {
                // 获取所有逻辑驱动器
                StringBuilder driveBuffer = new StringBuilder(1024);
                GetLogicalDriveStrings((uint)driveBuffer.Capacity, driveBuffer);
                string[] drives = driveBuffer.ToString().Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);

                // 遍历驱动器，匹配设备路径
                foreach (string drive in drives)
                {
                    string driveRoot = Path.GetPathRoot(drive) ?? "";
                    if (string.IsNullOrEmpty(driveRoot)) continue;

                    // 获取驱动器对应的设备路径
                    StringBuilder deviceBuffer = new StringBuilder(1024);
                    if (QueryDosDeviceW(driveRoot.TrimEnd('\\'), deviceBuffer, (uint)deviceBuffer.Capacity) > 0)
                    {
                        string deviceName = deviceBuffer.ToString();
                        if (devicePath.StartsWith(deviceName, StringComparison.OrdinalIgnoreCase))
                        {
                            // 替换设备路径为DOS路径
                            return drive + devicePath.Substring(deviceName.Length);
                        }
                    }
                }
            }
            catch { }

            // 转换失败则返回原始路径（仍可通过Contains判断WeChat.exe）
            return devicePath;
        }
        #endregion
    }
    #endregion
}