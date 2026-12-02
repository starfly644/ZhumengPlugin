using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>DDZ：点房间内部自动标注边界；DDZZ：选闭合多段线逐边标注。尺寸线都在多边形外侧</summary>
    public class RoomDimensionCommand
    {
        private const double OrthoTol = 0.5 * Math.PI / 180;

        /// <summary>DDZ</summary>
        public void RunRoom()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            if (!DimFactory.Prepare(doc, out DimContext ctx)) return;

            bool outerOnly = false;
            while (true)
            {
                var ppo = new PromptPointOptions("");
                ppo.SetMessageAndKeywords(
                    $"\n点取房间内部一点 [{(outerOnly ? "当前：仅外框" : "当前：全部边")}] [仅外框(W)/全部边(A)]: ", "W A");
                PromptPointResult res = ed.GetPoint(ppo);
                if (res.Status == PromptStatus.Keyword)
                {
                    outerOnly = res.StringResult == "W";
                    continue;
                }
                if (res.Status != PromptStatus.OK) return;

                List<Polyline> loops = TraceLoops(ed, res.Value);
                if (loops.Count == 0)
                {
                    ed.WriteMessage("\n未找到闭合边界。");
                    continue;
                }
                try
                {
                    IEnumerable<Polyline> use = outerOnly
                        ? new[] { loops.OrderByDescending(l => Math.Abs(l.Area)).First() }
                        : (IEnumerable<Polyline>)loops;
                    DimensionLoops(ed, ctx, use);
                }
                finally
                {
                    foreach (Polyline pl in loops) pl.Dispose();
                }
            }
        }

        /// <summary>DDZZ</summary>
        public void RunPolylines()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            if (!DimFactory.Prepare(doc, out DimContext ctx)) return;

            var opt = new PromptSelectionOptions { MessageForAdding = "\n选择闭合多段线: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") });
            PromptSelectionResult sel = ed.GetSelection(opt, filter);
            if (sel.Status != PromptStatus.OK) return;

            var loops = new List<Polyline>();
            int open = 0;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in sel.Value.GetObjectIds())
                {
                    var pl = (Polyline)tr.GetObject(id, OpenMode.ForRead);
                    if (!IsClosed(pl))
                    {
                        open++;
                        continue;
                    }
                    loops.Add((Polyline)pl.Clone());
                }
                tr.Commit();
            }
            if (open > 0) ed.WriteMessage($"\n跳过 {open} 条未闭合的多段线。");
            try
            {
                DimensionLoops(ed, ctx, loops);
            }
            finally
            {
                foreach (Polyline pl in loops) pl.Dispose();
            }
        }

        private static bool IsClosed(Polyline pl) =>
            pl.Closed || (pl.NumberOfVertices > 2 && pl.GetPoint3dAt(0).DistanceTo(pl.GetPoint3dAt(pl.NumberOfVertices - 1)) < DimChain.Tol);

        private static List<Polyline> TraceLoops(Editor ed, Point3d seed)
        {
            var loops = new List<Polyline>();
            DBObjectCollection objs;
            try
            {
                objs = ed.TraceBoundary(seed, true);
            }
            catch (Exception)
            {
                return loops;
            }
            foreach (DBObject o in objs)
            {
                if (o is Polyline pl && pl.NumberOfVertices > 2) loops.Add(pl);
                else o.Dispose();
            }
            return loops;
        }

        private static void DimensionLoops(Editor ed, DimContext ctx, IEnumerable<Polyline> loops)
        {
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            Vector3d ucsX = ucs.CoordinateSystem3d.Xaxis;
            Vector3d ucsY = ucs.CoordinateSystem3d.Yaxis;
            Vector3d ucsZ = ucs.CoordinateSystem3d.Zaxis;
            double ucsAngle = Math.Atan2(ucsX.Y, ucsX.X);
            double offset = ctx.Paper(DimSettingsStore.Current.AutoOffset);

            var dims = new List<Dimension>();
            int arcs = 0;
            foreach (Polyline pl in loops)
            {
                int n = pl.NumberOfVertices;
                if (!pl.Closed && pl.GetPoint3dAt(0).DistanceTo(pl.GetPoint3dAt(n - 1)) < DimChain.Tol) n--;
                bool ccw = SignedArea(pl, n) > 0;
                Vector3d plNormal = pl.Normal;

                for (int i = 0; i < n; i++)
                {
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9)
                    {
                        arcs++;
                        continue;
                    }
                    Point3d a = pl.GetPoint3dAt(i);
                    Point3d b = pl.GetPoint3dAt((i + 1) % n);
                    Vector3d d = b - a;
                    if (d.Length < DimChain.Tol) continue;

                    // 逆时针时外侧在边的右手边
                    Vector3d outward = d.CrossProduct(plNormal).GetNormal();
                    if (!ccw) outward = outward.Negate();
                    Point3d dimLine = a + d * 0.5 + outward * offset;

                    double angX = d.GetAngleTo(ucsX);
                    double angY = d.GetAngleTo(ucsY);
                    if (Math.Min(angX, Math.PI - angX) < OrthoTol)
                        dims.Add(DimFactory.Rotated(a, b, dimLine, ucsAngle, ucsZ));
                    else if (Math.Min(angY, Math.PI - angY) < OrthoTol)
                        dims.Add(DimFactory.Rotated(a, b, dimLine, ucsAngle + Math.PI / 2, ucsZ));
                    else
                        dims.Add(DimFactory.Aligned(a, b, dimLine, ucsZ));
                }
            }

            if (dims.Count == 0)
            {
                ed.WriteMessage("\n没有可标注的直线边。");
                return;
            }
            List<ObjectId> created = DimFactory.Commit(ctx, dims);
            if (created == null) return;
            ed.WriteMessage($"\n[标注] 已生成 {created.Count} 个尺寸" + (arcs > 0 ? $"，跳过 {arcs} 段圆弧" : ""));
        }

        /// <summary>多段线自身平面内的有向面积，正值为逆时针</summary>
        private static double SignedArea(Polyline pl, int n)
        {
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                Point2d p = pl.GetPoint2dAt(i);
                Point2d q = pl.GetPoint2dAt((i + 1) % n);
                sum += p.X * q.Y - q.X * p.Y;
            }
            return sum / 2;
        }
    }
}
