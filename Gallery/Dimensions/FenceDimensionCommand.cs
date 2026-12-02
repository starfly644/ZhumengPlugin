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
    /// <summary>DDXX：画一条拉线，取它与图形的全部交点，沿拉线方向生成连续尺寸</summary>
    public class FenceDimensionCommand
    {
        private const double OrthoTol = 0.5 * Math.PI / 180;

        public void Run()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            if (!DimFactory.Prepare(doc, out DimContext ctx)) return;

            PromptPointResult r1 = ed.GetPoint(new PromptPointOptions("\n指定拉线起点: "));
            if (r1.Status != PromptStatus.OK) return;
            var o2 = new PromptPointOptions("\n指定拉线终点: ") { UseBasePoint = true, BasePoint = r1.Value, UseDashedLine = true };
            PromptPointResult r2 = ed.GetPoint(o2);
            if (r2.Status != PromptStatus.OK) return;

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            Point3d a = r1.Value.TransformBy(ucs);
            Point3d b = r2.Value.TransformBy(ucs);
            if (a.DistanceTo(b) < DimChain.Tol) return;

            PromptSelectionResult sel = ed.SelectFence(new Point3dCollection { r1.Value, r2.Value });
            if (sel.Status != PromptStatus.OK)
            {
                ed.WriteMessage("\n拉线没有穿过任何图形。");
                return;
            }

            List<Point3d> hits = Intersections(db, sel.Value.GetObjectIds(), a, b);
            Vector3d axis = (b - a).GetNormal();
            List<Point3d> points = DimChain.SortUnique(hits, a, axis, ctx.MergeTol);
            if (points.Count < 2)
            {
                ed.WriteMessage("\n交点不足两个。");
                return;
            }

            Vector3d ucsX = ucs.CoordinateSystem3d.Xaxis;
            Vector3d ucsY = ucs.CoordinateSystem3d.Yaxis;
            Vector3d normal = ucs.CoordinateSystem3d.Zaxis;
            double ucsAngle = Math.Atan2(ucsX.Y, ucsX.X);
            double angX = axis.GetAngleTo(ucsX);
            double angY = axis.GetAngleTo(ucsY);
            double? rotation = null;
            if (Math.Min(angX, Math.PI - angX) < OrthoTol) rotation = ucsAngle;
            else if (Math.Min(angY, Math.PI - angY) < OrthoTol) rotation = ucsAngle + Math.PI / 2;

            Func<Point3d, IEnumerable<Dimension>> build = cursor => DimChain.Build(points, (p, q) =>
                rotation.HasValue
                    ? (Dimension)DimFactory.Rotated(p, q, cursor, rotation.Value, normal)
                    : DimFactory.Aligned(p, q, cursor, normal)).ToList();

            Point3d? dimLine = DimPlacement.DragPreview(ed, ctx, "\n指定尺寸线位置: ", a, build);
            if (dimLine == null)
            {
                ed.WriteMessage("\n已取消");
                return;
            }
            List<ObjectId> created = DimFactory.Commit(ctx, build(dimLine.Value));
            if (created != null) ed.WriteMessage($"\n[标注] 已生成 {created.Count} 个尺寸");
        }

        private static List<Point3d> Intersections(Database db, IEnumerable<ObjectId> ids, Point3d a, Point3d b)
        {
            var hits = new List<Point3d>();
            using (var fence = new Line(a, b))
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Curve curve)) continue;
                    var pts = new Point3dCollection();
                    try
                    {
                        fence.IntersectWith(curve, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    foreach (Point3d p in pts) hits.Add(p);
                }
                tr.Commit();
            }
            return hits;
        }
    }
}
