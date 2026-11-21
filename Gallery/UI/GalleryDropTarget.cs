using System;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;
using WinForms = System.Windows.Forms;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    /// <summary>图库图块拖入绘图区时的放置处理：在落点直接插入</summary>
    internal class GalleryDropTarget : Autodesk.AutoCAD.Windows.DropTarget
    {
        public const string DataFormat = "ZhuMeng.Gallery.BlockIds";

        private readonly MainGalleryViewModel _viewModel;

        public GalleryDropTarget(MainGalleryViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override void OnDragEnter(WinForms.DragEventArgs e) => e.Effect = Accepts(e) ? WinForms.DragDropEffects.Copy : WinForms.DragDropEffects.None;

        public override void OnDragOver(WinForms.DragEventArgs e) => e.Effect = Accepts(e) ? WinForms.DragDropEffects.Copy : WinForms.DragDropEffects.None;

        public override void OnDrop(WinForms.DragEventArgs e)
        {
            try
            {
                if (!(e.Data?.GetData(DataFormat) is string[] ids) || ids.Length == 0) return;

                Document doc = CadContext.ActiveDocument;
                if (doc == null) return;

                Point3d? pt = ScreenToWorld(doc.Editor, e.X, e.Y);
                if (pt == null)
                {
                    CadContext.WriteMessage("[图库] 无法确定落点，请拖到绘图区内。");
                    return;
                }
                _viewModel.InsertAt(ids, pt.Value);
            }
            catch (Exception ex)
            {
                CadContext.WriteMessage($"[图库] 拖放插入失败：{ex.Message}");
            }
        }

        private static bool Accepts(WinForms.DragEventArgs e) => e.Data?.GetDataPresent(DataFormat) == true;

        /// <summary>屏幕坐标 → 鼠标下绘图视口的客户区坐标 → WCS，并投影到当前 UCS 的 XY 平面</summary>
        private static Point3d? ScreenToWorld(Editor ed, int screenX, int screenY)
        {
            var pt = new POINT { X = screenX, Y = screenY };
            IntPtr hwnd = WindowFromPoint(pt);
            if (hwnd == IntPtr.Zero || !ScreenToClient(hwnd, ref pt)) return null;

            Point3d wcs = ed.PointToWorld(new System.Windows.Point(pt.X, pt.Y));
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            Point3d local = wcs.TransformBy(ucs.Inverse());
            return new Point3d(local.X, local.Y, 0).TransformBy(ucs);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT point);
    }
}
