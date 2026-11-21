using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;
using WinForms = System.Windows.Forms;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    /// <summary>下拉框里的分类选项（按层级缩进）</summary>
    public class CategoryOption
    {
        public int? Id { get; set; }
        public string Text { get; set; }

        public static List<CategoryOption> Build(BlockIndex index, string emptyText = null)
        {
            var list = new List<CategoryOption>();
            if (emptyText != null) list.Add(new CategoryOption { Id = null, Text = emptyText });
            list.AddRange(index.GetFlatTree().Select(t => new CategoryOption
            {
                Id = t.Item1.Id,
                Text = new string('　', t.Item2 * 2) + t.Item1.DisplayName,
            }));
            return list;
        }
    }

    /// <summary>以 AutoCAD 主窗口为父窗口显示对话框和消息框</summary>
    public static class DialogHelper
    {
        public const string Title = "筑梦装饰 - 图库管理器";

        private sealed class CadWindow : WinForms.IWin32Window
        {
            public IntPtr Handle => CadContext.MainWindowHandle;
        }

        private static readonly WinForms.IWin32Window Owner = new CadWindow();

        public static bool ShowDialog(Window window)
        {
            new WindowInteropHelper(window).Owner = CadContext.MainWindowHandle;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            return window.ShowDialog() == true;
        }

        public static void Info(string message) =>
            WinForms.MessageBox.Show(Owner, message, Title, WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Information);

        public static void Error(string message) =>
            WinForms.MessageBox.Show(Owner, message, Title, WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Error);

        public static bool Confirm(string message) =>
            WinForms.MessageBox.Show(Owner, message, Title, WinForms.MessageBoxButtons.OKCancel, WinForms.MessageBoxIcon.Question) == WinForms.DialogResult.OK;

        /// <summary>是 / 否 / 取消，取消返回 null</summary>
        public static bool? YesNoCancel(string message)
        {
            WinForms.DialogResult r = WinForms.MessageBox.Show(Owner, message, Title, WinForms.MessageBoxButtons.YesNoCancel, WinForms.MessageBoxIcon.Question);
            if (r == WinForms.DialogResult.Yes) return true;
            if (r == WinForms.DialogResult.No) return false;
            return null;
        }

        public static string PickFolder(string description, string initial = null)
        {
            using (var dlg = new WinForms.FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
            {
                if (!string.IsNullOrEmpty(initial) && System.IO.Directory.Exists(initial)) dlg.SelectedPath = initial;
                return dlg.ShowDialog(Owner) == WinForms.DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        public static string PickOpenFile(string filter, string initialFile = null)
        {
            using (var dlg = new WinForms.OpenFileDialog { Filter = filter, CheckFileExists = true })
            {
                if (!string.IsNullOrEmpty(initialFile)) dlg.FileName = initialFile;
                return dlg.ShowDialog(Owner) == WinForms.DialogResult.OK ? dlg.FileName : null;
            }
        }

        public static string PickSaveFile(string filter, string defaultName)
        {
            using (var dlg = new WinForms.SaveFileDialog { Filter = filter, FileName = defaultName, OverwritePrompt = true })
            {
                return dlg.ShowDialog(Owner) == WinForms.DialogResult.OK ? dlg.FileName : null;
            }
        }

        /// <summary>执行操作，异常时弹出错误框，返回是否成功</summary>
        public static bool Try(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (System.Exception ex)
            {
                Error(ex.Message);
                return false;
            }
        }
    }
}
