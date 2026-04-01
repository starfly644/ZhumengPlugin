// (C) Copyright 2026 by  
//
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using System;

// This line is not mandatory, but improves loading performances
// 这条代码用于提高装载性能
[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.MyCommands))]

namespace AutoCAD_CSharp_plug_in
{
    // This class is instantiated by AutoCAD for each document when
    // a command is called by the user the first time in the context
    // of a given document. In other words, non static data in this class
    // is implicitly per-document!
    // 当用户在给定文档的上下文中首次调用命令时， 
    // AutoCAD 会为每个文档实例化此类。换言之，此类中的非静态数据 
    // 是隐式地针对每个文档的！
    public class MyCommands
    {
        // The CommandMethod attribute can be applied to any public  member 
        // function of any public class.
        // The function should take no arguments and return nothing.
        // If the method is an intance member then the enclosing class is 
        // intantiated for each document. If the member is a static member then
        // the enclosing class is NOT intantiated.
        // CommandMethod 属性可以应用于任何公共类的任何公共成员函数。
        // 该函数应不接受任何参数，也不返回任何值。
        // 如果方法是实例成员，则每个文档都会实例化其所在的类。 
        // 如果成员是静态成员，则不会实例化其所在的类。
        //
        // NOTE: CommandMethod has overloads where you can provide helpid and
        // context menu.
        // 注意：CommandMethod 有多个重载方法，你可以在其中提供 helpid 和上下文菜单。

        // Modal Command with localized name
        // 带有本地化名称的模态命令
        [CommandMethod("MyGroup", "MyCommand", "MyCommandLocal", CommandFlags.Modal)]
        public void MyCommand() // This method can have any name 这个方法可以命名为任何名称
        {
            // Put your command code here
            // 将你的命令代码放在这里
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed;
            if (doc != null)
            {
                ed = doc.Editor;
                ed.WriteMessage("Hello, this is your first command.");

            }
        }

        // Modal Command with pickfirst selection
        [CommandMethod("MyGroup", "MyPickFirst", "MyPickFirstLocal", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MyPickFirst() // This method can have any name
        {
            PromptSelectionResult result = Application.DocumentManager.MdiActiveDocument.Editor.GetSelection();
            if (result.Status == PromptStatus.OK)
            {
                // There are selected entities
                // Put your command using pickfirst set code here
            }
            else
            {
                // There are no selected entities
                // Put your command code here
            }
        }

        // Application Session Command with localized name
        [CommandMethod("MyGroup", "MySessionCmd", "MySessionCmdLocal", CommandFlags.Modal | CommandFlags.Session)]
        public void MySessionCmd() // This method can have any name
        {
            // Put your command code here
        }

        // LispFunction is similar to CommandMethod but it creates a lisp 
        // callable function. Many return types are supported not just string
        // or integer.
        [LispFunction("MyLispFunction", "MyLispFunctionLocal")]
        public int MyLispFunction(ResultBuffer args) // This method can have any name
        {
            // Put your command code here

            // Return a value to the AutoCAD Lisp Interpreter
            return 1;
        }

    }

}
