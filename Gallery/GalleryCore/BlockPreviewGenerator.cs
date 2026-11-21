using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    /// <summary>
    /// 生成图块缩略图。主路径是自绘线框（白底深色线，风格统一、可用于后台数据库）；
    /// 线框为空（例如只有填充）时，对当前图中的块定义退回 AutoCAD 内部的块预览。
    /// 必须在 UI（STA）线程调用。
    /// </summary>
    public class BlockPreviewGenerator
    {
        public const int Size = 256;
        private const int Margin = 12;
        private const int SegmentBudget = 60000;
        private const int MaxDepth = 8;

        private static readonly Brush LineBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)));

        /// <summary>当前图中的块定义</summary>
        public BitmapSource FromBlockDefinition(Database db, ObjectId blockDefId)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(blockDefId, OpenMode.ForRead);
                var ids = new List<ObjectId>();
                foreach (ObjectId id in btr) ids.Add(id);

                BitmapSource image = RenderWireframe(tr, ids);
                if (image == null) image = FromAutoCadPreview(btr);
                tr.Commit();
                return image;
            }
        }

        /// <summary>当前图中选中的一组图元</summary>
        public BitmapSource FromEntities(Database db, IEnumerable<ObjectId> ids)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                BitmapSource image = RenderWireframe(tr, ids);
                tr.Commit();
                return image;
            }
        }

        /// <summary>库中或磁盘上的 DWG 文件（取模型空间内容），失败时退回文件自带的预览图</summary>
        public BitmapSource FromDwgFile(string path) => FromDwgFile(path, out _);

        /// <param name="units">同时读出文件的 INSUNITS</param>
        public BitmapSource FromDwgFile(string path, out int units)
        {
            using (Database db = CadBlockHelper.OpenSideDatabase(path))
            using (CadContext.UseWorkingDatabase(db))
            {
                units = (int)db.Insunits;
                BitmapSource image;
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                    var ids = new List<ObjectId>();
                    foreach (ObjectId id in ms) ids.Add(id);
                    image = RenderWireframe(tr, ids);
                    tr.Commit();
                }

                if (image == null && db.ThumbnailBitmap != null)
                {
                    using (System.Drawing.Bitmap bmp = db.ThumbnailBitmap) image = FromGdiBitmap(bmp);
                }
                return image;
            }
        }

        public static void SavePng(BitmapSource image, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (FileStream fs = File.Create(path)) encoder.Save(fs);
        }

        // ---------------------------------------------------------------- AutoCAD 内部预览

        private static BitmapSource FromAutoCadPreview(BlockTableRecord btr)
        {
            try
            {
                ImageSource src = Autodesk.AutoCAD.Windows.Data.CMLContentSearchPreviews.GetBlockTRThumbnail(btr);
                return src == null ? null : Compose(src, Brushes.Black);
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        private static BitmapSource FromGdiBitmap(System.Drawing.Bitmap bmp)
        {
            IntPtr hBitmap = bmp.GetHbitmap();
            try
            {
                BitmapSource src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return Compose(src, Brushes.Black);
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        /// <summary>把任意尺寸的图像居中缩放到固定尺寸画布上</summary>
        private static BitmapSource Compose(ImageSource src, Brush background)
        {
            double w = src.Width, h = src.Height;
            if (w <= 0 || h <= 0) return null;

            double k = Math.Min(Size / w, Size / h);
            var rect = new Rect((Size - w * k) / 2, (Size - h * k) / 2, w * k, h * k);

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(background, null, new Rect(0, 0, Size, Size));
                dc.DrawImage(src, rect);
            }
            return Render(visual);
        }

        private static BitmapSource Render(Visual visual)
        {
            var rtb = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private static T Freeze<T>(T f) where T : Freezable
        {
            f.Freeze();
            return f;
        }

        // ---------------------------------------------------------------- 线框渲染

        private BitmapSource RenderWireframe(Transaction tr, IEnumerable<ObjectId> ids)
        {
            var paths = new List<Point3d[]>();
            int budget = SegmentBudget;

            foreach (ObjectId id in ids)
            {
                if (budget <= 0) break;
                if (id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                if (!ent.Visible) continue;
                Collect(ent, paths, 0, ref budget);
            }

            return DrawPaths(paths);
        }

        private static void Collect(Entity ent, List<Point3d[]> paths, int depth, ref int budget)
        {
            if (budget <= 0 || depth > MaxDepth) return;

            try
            {
                switch (ent)
                {
                    case AttributeDefinition _:
                    case DBText _:
                    case MText _:
                    case Hatch _:
                    case DBPoint _:
                        return;

                    case Line line:
                        Add(paths, new[] { line.StartPoint, line.EndPoint }, ref budget);
                        return;

                    case Polyline pl:
                        Add(paths, SamplePolyline(pl), ref budget);
                        return;

                    case Arc _:
                    case Circle _:
                    case Ellipse _:
                    case Spline _:
                        Add(paths, SampleCurve((Curve)ent, 48), ref budget);
                        return;
                }

                // 块参照、标注、多线、二维/三维多段线、面域等：炸开后递归
                using (var parts = new DBObjectCollection())
                {
                    ent.Explode(parts);
                    foreach (DBObject obj in parts)
                    {
                        if (obj is Entity child) Collect(child, paths, depth + 1, ref budget);
                    }
                    foreach (DBObject obj in parts) obj.Dispose();
                }
            }
            catch (System.Exception)
            {
                // 个别图元（代理对象、无法炸开的实体）不影响整体预览
            }
        }

        private static Point3d[] SamplePolyline(Polyline pl)
        {
            var pts = new List<Point3d>();
            int segments = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
            pts.Add(pl.GetPoint3dAt(0));
            for (int i = 0; i < segments; i++)
            {
                int steps = Math.Abs(pl.GetBulgeAt(i)) > 1e-9 ? 16 : 1;
                for (int k = 1; k <= steps; k++)
                    pts.Add(pl.GetPointAtParameter(i + (double)k / steps));
            }
            return pts.ToArray();
        }

        private static Point3d[] SampleCurve(Curve curve, int steps)
        {
            double sp = curve.StartParam, ep = curve.EndParam;
            var pts = new Point3d[steps + 1];
            for (int k = 0; k <= steps; k++)
                pts[k] = curve.GetPointAtParameter(sp + (ep - sp) * k / steps);
            return pts;
        }

        private static void Add(List<Point3d[]> paths, Point3d[] pts, ref int budget)
        {
            if (pts == null || pts.Length < 2) return;
            paths.Add(pts);
            budget -= pts.Length - 1;
        }

        private static BitmapSource DrawPaths(List<Point3d[]> paths)
        {
            if (paths.Count == 0) return null;

            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (Point3d[] path in paths)
            {
                foreach (Point3d p in path)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                }
            }

            double w = maxX - minX, h = maxY - minY;
            if (w < 1e-9 && h < 1e-9) return null;

            double k = (Size - 2 * Margin) / Math.Max(w, h);
            double offX = (Size - w * k) / 2, offY = (Size - h * k) / 2;
            Point Map(Point3d p) => new Point(offX + (p.X - minX) * k, Size - offY - (p.Y - minY) * k);

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                foreach (Point3d[] path in paths)
                {
                    ctx.BeginFigure(Map(path[0]), false, false);
                    var rest = new List<Point>(path.Length - 1);
                    for (int i = 1; i < path.Length; i++) rest.Add(Map(path[i]));
                    ctx.PolyLineTo(rest, true, false);
                }
            }
            geometry.Freeze();

            var pen = new Pen(LineBrush, 1.0);
            pen.Freeze();

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, Size, Size));
                dc.DrawGeometry(null, pen, geometry);
            }
            return Render(visual);
        }
    }
}
