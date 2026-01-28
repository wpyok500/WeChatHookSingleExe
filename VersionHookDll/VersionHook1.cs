using EasyHook;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace Injector
{
    class Program
    {
        static void Main()
        {
            Console.WriteLine("===== 微信版本伪造注入器 =====");

            // 1. 校验运行平台（必须x64，否则注入失败）
            if (Environment.Is64BitProcess)
                Console.WriteLine("当前运行平台：x64（符合要求）");
            else
            {
                Console.WriteLine("错误：请将项目平台设置为x64，微信是64位进程！");
                Console.ReadKey();
                return;
            }

            // 2. 查找微信进程
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName("Weixin");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取进程失败：{ex.Message}");
                Console.ReadKey();
                return;
            }

            if (procs.Length == 0)
            {
                Console.WriteLine("未找到微信进程，请先启动微信！");
                Console.ReadKey();
                return;
            }

            int pid = procs[0].Id;
            Console.WriteLine($"找到微信进程，PID：{pid}");

            // 3. 获取钩子类所在程序集路径（项目引用方式）
            string dllPath = string.Empty;
            try
            {
                // 通过项目引用的类直接获取程序集路径
                dllPath = typeof(VersionHookDll.VersionHook).Assembly.Location;

                // 校验DLL是否存在
                if (!File.Exists(dllPath))
                {
                    Console.WriteLine($"钩子程序集不存在：{dllPath}");
                    Console.ReadKey();
                    return;
                }
                Console.WriteLine($"钩子DLL路径：{dllPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取钩子程序集路径失败：{ex.Message}");
                Console.ReadKey();
                return;
            }

            // 4. 执行注入（管理员权限提示）
            try
            {
                Console.WriteLine("正在注入...（若失败请以管理员身份运行）");
                RemoteHooking.Inject(
                    pid,
                    InjectionOptions.Default,
                    dllPath,       // 注入的DLL路径
                    dllPath,       // 传递给钩子的参数（这里复用路径）
                    null);         // 额外参数

                Console.WriteLine("✅ 注入成功！微信版本已被伪造为 4.2.0.0");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ 注入失败：{ex.Message}");
                // 打印内部异常（EasyHook的真实错误原因通常在InnerException）
                if (ex.InnerException != null)
                    Console.WriteLine($"   详细原因：{ex.InnerException.Message}");

                // 常见错误提示
                Console.WriteLine("\n常见解决方法：");
                Console.WriteLine("1. 以管理员身份运行本程序");
                Console.WriteLine("2. 确保微信是64位版本（绝大多数微信都是）");
                Console.WriteLine("3. 确保EasyHook版本与钩子项目一致");
            }

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}
