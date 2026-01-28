using EasyHook;
using System;
using System.Diagnostics;
using System.IO;

namespace Injector
{
    class Program
    {
        static void Main()
        {
            Console.WriteLine("WeChat Version Hook Injector");

            var procs = Process.GetProcessesByName("Weixin");
            if (procs.Length == 0)
            {
                Console.WriteLine("未找到微信进程");
                Console.ReadKey();
                return;
            }

            int pid = procs[0].Id;

            try
            {
                // 关键修改：使用泛型重载，直接指定钩子类类型，无需DLL路径
                RemoteHooking.Inject<VersionHookDll.VersionHook>(
                    pid,
                    InjectionOptions.Default,
                    null); // 无需传递DLL路径，泛型会自动处理

                Console.WriteLine("注入成功，版本已伪造");
            }
            catch (Exception ex)
            {
                Console.WriteLine("注入失败：" + ex.Message);
            }

            Console.ReadKey();
        }
    }
}
