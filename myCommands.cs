// (C) 版权所有 2026
//
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

// 这一行不是必须的，但可以提高插件加载性能
[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.MyCommands))]

namespace AutoCAD_CSharp_plug_in
{
    // 当用户在当前文档中第一次调用命令时，
    // AutoCAD 会为每个文档创建这个类的实例。
    // 换句话说，这个类中的非静态数据，
    // 都是隐式属于【每个文档独立】的！
    public class MyCommands
    {
        // CommandMethod 特性可以应用于任何公共类的任何公共成员函数。
        // 该函数不能包含参数，也不能有返回值。
        // 如果方法是实例成员，则每个文档都会创建所属类的实例。
        // 如果成员是静态成员，则不会创建所属类的实例。
        //
        // 注意：CommandMethod 有重载形式，可以设置帮助ID和上下文菜单。

        // 标准模态命令（带本地化名称）
        [CommandMethod("MyGroup", "MyCommand", "MyCommandLocal", CommandFlags.Modal)]
        public void MyCommand() // 方法名可以任意设置
        {
            // 在这里编写你的命令代码
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed;
            if (doc != null)
            {
                ed = doc.Editor;
                ed.WriteMessage("你好，这是你的第一个命令。");
            }
        }

        // 支持预选对象的模态命令
        [CommandMethod("MyGroup", "MyPickFirst", "MyPickFirstLocal", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MyPickFirst() // 方法名可以任意设置
        {
            PromptSelectionResult result = Application.DocumentManager.MdiActiveDocument.Editor.GetSelection();
            if (result.Status == PromptStatus.OK)
            {
                // 存在已选中的实体
                // 在这里编写使用预选集的命令代码
            }
            else
            {
                // 没有选中任何实体
                // 在这里编写对应代码
            }
        }

        // 应用程序会话级命令（带本地化名称）
        [CommandMethod("MyGroup", "MySessionCmd", "MySessionCmdLocal", CommandFlags.Modal | CommandFlags.Session)]
        public void MySessionCmd() // 方法名可以任意设置
        {
            // 在这里编写你的命令代码
        }

        // LispFunction 与 CommandMethod 类似，但用于创建可被Lisp调用的函数。
        // 支持多种返回值类型，不只是字符串或整数。
        [LispFunction("MyLispFunction", "MyLispFunctionLocal")]
        public int MyLispFunction(ResultBuffer args) // 方法名可以任意设置
        {
            // 在这里编写你的命令代码

            // 向AutoCAD Lisp解释器返回一个值
            return 1;
        }
    }
}