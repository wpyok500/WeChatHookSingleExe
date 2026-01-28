using System;
using System.Threading;
using EasyHook;

namespace VersionHookDll
{
    public class DemoInjection : IEntryPoint
    {
        // 构造函数：签名必须匹配 Inject 传入参数
        public DemoInjection(
            RemoteHooking.IContext context,
            string channelName // 即使不用，也必须有
        )
        {
        }

        // Run：经典 EasyHook API
        public void Run(RemoteHooking.IContext context,string channelName)
        {
            System.IO.File.WriteAllText(
                @"C:\temp\inject_ok.txt",
                "Injected OK"
            );

            Thread.Sleep(Timeout.Infinite);
        }
    }
}
