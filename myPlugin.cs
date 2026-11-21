// (C) 版权所有 2026
//
using Autodesk.AutoCAD.Runtime;

// 这一行不是必须的，但可以提高插件加载性能
[assembly: ExtensionApplication(typeof(AutoCAD_CSharp_plug_in.MyPlugin))]

namespace AutoCAD_CSharp_plug_in
{
    // 这个类只会被 AutoCAD 实例化一次，并在整个软件运行期间保持有效。
    // 如果你不需要执行任何**一次性初始化**操作，可以删除这个类。
    public class MyPlugin : IExtensionApplication
    {

        void IExtensionApplication.Initialize()
        {
            // 在这里添加**只执行一次**的初始化代码
            // 一个常见的用途是：在这里设置一个回调函数，供非托管代码调用。
            // 
            // 实现方法：
            // 1. 在非托管代码中导出一个函数，该函数接收一个函数指针，并将传入的值保存到全局变量中。
            // 2. 在此方法中调用该导出函数，并传入委托（delegate）。
            // 3. 当非托管代码需要此托管模块的服务时，
            //    你只需调用 acrxLoadApp()，当 acrxLoadApp() 返回时，
            //    全局函数指针已经被初始化，指向 C# 委托。
            // 
            // 更多信息请参考：
            // http://msdn2.microsoft.com/en-US/library/5zwkzwf4(VS.85).aspx
            // http://msdn2.microsoft.com/en-US/library/44ey4b32(VS.85).aspx
            // http://msdn2.microsoft.com/en-US/library/7esfatk4.aspx
            // 以及一些现有的 AutoCAD 托管应用程序。

            // 在这里初始化你的插件应用程序
            try
            {
                Gallery.Commands.CommandRegistry.Initialize();
            }
            catch (System.Exception ex)
            {
                Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument?.Editor
                    .WriteMessage($"\n[筑梦] 注册命令失败：{ex.Message}");
            }

            Gallery.Update.UpdateService.Initialize();
        }

        void IExtensionApplication.Terminate()
        {
            // 在这里执行插件的清理工作
        }

    }

}