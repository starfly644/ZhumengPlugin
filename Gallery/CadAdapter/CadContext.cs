using System;
using System.Threading.Tasks;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.CadAdapter
{
    /// <summary>
    /// 非模态面板与 CAD 之间的桥梁：面板按钮处于"应用程序上下文"，
    /// 需要交互（取点、选择、Jig）的操作必须切到"命令上下文"执行。
    /// </summary>
    public static class CadContext
    {
        public static Document ActiveDocument => AcApp.DocumentManager.MdiActiveDocument;

        public static IntPtr MainWindowHandle => AcApp.MainWindow.Handle;

        public static string CurrentUserName => Environment.UserName;

        /// <summary>在命令上下文中执行 action（自动锁文档、可以交互），失败时把错误写到命令行</summary>
        public static void RunInCommandContext(Action<Document> action)
        {
            Document doc = ActiveDocument;
            if (doc == null) return;

            DocumentCollection dm = AcApp.DocumentManager;
            if (dm.IsApplicationContext)
            {
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                dm.ExecuteInCommandContextAsync(_ =>
                {
                    SafeRun(doc, action);
                    return Task.CompletedTask;
                }, null);
            }
            else
            {
                SafeRun(doc, action);
            }
        }

        /// <summary>在应用程序上下文中加锁执行非交互的数据库修改</summary>
        public static T RunLocked<T>(Func<Document, T> func)
        {
            Document doc = ActiveDocument;
            if (doc == null) return default(T);
            using (doc.LockDocument()) return func(doc);
        }

        public static void RunLocked(Action<Document> action)
        {
            RunLocked<object>(doc => { action(doc); return null; });
        }

        public static void WriteMessage(string message)
        {
            ActiveDocument?.Editor.WriteMessage("\n" + message);
        }

        /// <summary>临时切换 WorkingDatabase，处理后台数据库（ReadDwgFile 打开的图）时需要</summary>
        public static IDisposable UseWorkingDatabase(Database db) => new WorkingDatabaseScope(db);

        private static void SafeRun(Document doc, Action<Document> action)
        {
            try
            {
                action(doc);
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex) when (ex.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.UserBreak)
            {
                doc.Editor.WriteMessage("\n已取消");
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage($"\n[图库] 错误：{ex.Message}");
            }
        }

        private sealed class WorkingDatabaseScope : IDisposable
        {
            private readonly Database _previous;

            public WorkingDatabaseScope(Database db)
            {
                _previous = HostApplicationServices.WorkingDatabase;
                HostApplicationServices.WorkingDatabase = db;
            }

            public void Dispose() => HostApplicationServices.WorkingDatabase = _previous;
        }
    }
}
