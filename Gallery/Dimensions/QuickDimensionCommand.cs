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
    /// <summary>DDQ：框选图形，按水平 / 垂直收集特征点，一次生成连续尺寸（可加总尺寸）</summary>
    public class QuickDimensionCommand
    {
        public void Run()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            if (!DimFactory.Prepare(doc, out DimContext ctx)) return;
            ObjectId[] ids = CadSelectionHelper.SelectEntities(ed, "\n选择要标注的图形: ");
            if (ids == null || ids.Length == 0) return;

            List<Point3d> points = CollectFeaturePoints(db, ids);
            if (points.Count < 2)
            {
                ed.WriteMessage("\n所选图形的特征点不足两个。");
                return;
            }

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            Matrix3d toUcs = ucs.Inverse();
            List<Point3d> local = points.Select(p => p.TransformBy(toUcs)).ToList();
            double width = local.Max(p => p.X) - local.Min(p => p.X);
            double height = local.Max(p => p.Y) - local.Min(p => p.Y);

            string dir = CadSelectionHelper.GetKeyword(ed,
                $"\n标注方向 [水平(H)/垂直(V)] <{(width >= height ? "水平" : "垂直")}>: ", "H V", width >= height ? "H" : "V");
            if (dir == null) return;
            bool horizontal = dir == "H";

            Vector3d xAxis = ucs.CoordinateSystem3d.Xaxis;
            Vector3d normal = ucs.CoordinateSystem3d.Zaxis;
            double rotation = Math.Atan2(xAxis.Y, xAxis.X) + (horizontal ? 0 : Math.PI / 2);
            Vector3d axis = DimChain.AxisDirection(rotation, normal);
            Vector3d perp = normal.CrossProduct(axis).GetNormal();

            Point3d origin = points[0];
            List<Point3d> sorted = DimChain.SortUnique(points, origin, axis, ctx.MergeTol);
            if (sorted.Count < 2)
            {
                ed.WriteMessage("\n该方向上没有可标注的距离。");
                return;
            }

            double minS = points.Min(p => (p - origin).DotProduct(perp));
            double maxS = points.Max(p => (p - origin).DotProduct(perp));
            DimSettings settings = DimSettingsStore.Current;
            bool total = settings.QuickTotal && sorted.Count > 2;
            double spacing = ctx.Paper(settings.BaselineSpacing);

            Func<Point3d, List<Dimension>> build = cursor =>
            {
                double s = (cursor - origin).DotProduct(perp);
                bool positive = s >= (minS + maxS) / 2;
                double footS = positive ? maxS : minS;
                List<Point3d> feet = sorted
                    .Select(p => origin + axis * DimChain.Parameter(p, origin, axis) + perp * footS)
                    .ToList();
                var dims = DimChain.Build(feet, (a, b) => (Dimension)DimFactory.Rotated(a, b, cursor, rotation, normal)).ToList();
                if (total)
                {
                    Point3d outer = cursor + perp * (positive ? spacing : -spacing);
                    dims.Add(DimFactory.Rotated(feet[0], feet[feet.Count - 1], outer, rotation, normal));
                }
                return dims;
            };

            Point3d start = origin + perp * (maxS + ctx.Paper(settings.AutoOffset));
            Point3d? dimLine = DimPlacement.DragPreview(ed, ctx, "\n指定尺寸线位置: ", start, c => build(c));
            if (dimLine == null)
            {
                ed.WriteMessage("\n已取消");
                return;
            }

            List<ObjectId> created = DimFactory.Commit(ctx, build(dimLine.Value));
            if (created != null) ed.WriteMessage($"\n[标注] 已生成 {created.Count} 个尺寸");
        }

        /// <summary>直线端点、多段线顶点、圆弧端点和圆心、圆心、块插入点（WCS）</summary>
        private static List<Point3d> CollectFeaturePoints(Database db, IEnumerable<ObjectId> ids)
        {
            var points = new List<Point3d>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    switch (tr.GetObject(id, OpenMode.ForRead))
                    {
                        case Line line:
                            points.Add(line.StartPoint);
                            points.Add(line.EndPoint);
                            break;
                        case Polyline pl:
                            for (int i = 0; i < pl.NumberOfVertices; i++) points.Add(pl.GetPoint3dAt(i));
                            break;
                        case Arc arc:
                            points.Add(arc.StartPoint);
                            points.Add(arc.EndPoint);
                            points.Add(arc.Center);
                            break;
                        case Circle circle:
                            points.Add(circle.Center);
                            break;
                        case BlockReference br:
                            points.Add(br.Position);
                            break;
                    }
                }
                tr.Commit();
            }
            return points;
        }
    }
}
