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
            string dllPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "VersionHookDll.dll");

            try
            {
                RemoteHooking.Inject(
                    pid,
                    InjectionOptions.Default,
                    dllPath,
                    dllPath,
                    null);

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
