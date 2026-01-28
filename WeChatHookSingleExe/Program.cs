// 项目类型：控制台应用
// 目标框架：.NET Framework 4.6+
// 平台：x64

using EasyHook;
using System;
using System.Diagnostics;
using System.IO;

namespace VersionHookInjector
{
    class Program
    {
        static void Main(string[] args)
        {
            try
            {

                // 获取目标进程ID或进程名
                string target = "Weixin";
                int processId;

                // 尝试解析为进程ID
                if (!int.TryParse(target, out processId))
                {
                    // 如果不是数字，则按进程名查找
                    Process[] processes = Process.GetProcessesByName(target);
                    if (processes.Length == 0)
                    {
                        Console.WriteLine($"错误：未找到名为 \"{target}\" 的进程！");
                        return;
                    }
                    else if (processes.Length > 1)
                    {
                        Console.WriteLine($"找到多个名为 \"{target}\" 的进程，ID 列表：");
                        foreach (var p in processes)
                        {
                            Console.WriteLine($"  - {p.Id} ({p.MainWindowTitle})");
                        }
                        Console.WriteLine("请使用进程ID来指定具体的进程！");
                        return;
                    }
                    processId = processes[0].Id;
                }

                // 获取钩子DLL的路径（与注入器同目录）
                string hookDllPath = typeof(VersionHookDll.VersionHook).Assembly.Location;
                if (!File.Exists(hookDllPath))
                {
                    Console.WriteLine($"错误：未找到钩子DLL文件 \"{hookDllPath}\"！");
                    Console.WriteLine("请确保 VersionHookDll.dll 与注入器程序在同一目录下。");
                    return;
                }

                // 执行注入
                Console.WriteLine($"正在将钩子注入进程 {processId} ...");

                // 使用 EasyHook 注入
                RemoteHooking.Inject(
                    processId,               // 目标进程ID
                    InjectionOptions.Default, // 注入选项
                    null,             // 钩子DLL路径
                    hookDllPath,             // 32位钩子DLL路径（这里我们只做x64，所以填同一个）
                    ""                     // 传递给钩子的参数（你的钩子不需要额外参数）
                );

                Console.WriteLine("注入成功！钩子已生效。");
                Console.WriteLine("按任意键退出...");
                Console.ReadKey();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"注入失败：{ex.Message}");
                Console.WriteLine("详细错误信息：");
                Console.WriteLine(ex.ToString());
                Console.WriteLine("按任意键退出...");
                Console.ReadKey();
            }
        }

        /// <summary>
        /// 显示使用说明
        /// </summary>
        static void ShowUsage()
        {
            Console.WriteLine("VersionHook 注入器");
            Console.WriteLine("用法：VersionHookInjector.exe <进程ID|进程名>");
            Console.WriteLine("示例：");
            Console.WriteLine("  VersionHookInjector.exe 12345          // 注入到进程ID为12345的进程");
            Console.WriteLine("  VersionHookInjector.exe notepad       // 注入到名为notepad的进程");
            Console.WriteLine();
            Console.WriteLine("按任意键退出...");
            Console.ReadKey();
        }
    }
}