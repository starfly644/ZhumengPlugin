using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>打断：点取位置 / 所选图形之间的交点 / 临时线与所选图形的交点</summary>
    public class BreakCurve
    {
        private const string TypeFilter = "LINE,LWPOLYLINE,POLYLINE,CIRCLE,ARC,RAY,XLINE";

        public void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            List<ObjectId> ids = SelectCurves(ed);
            if (ids == null) return;

            int broken = 0, pieces = 0;
            try
            {
                while (true)
                {
                    var ppo = new PromptPointOptions("");
                    ppo.SetMessageAndKeywords("\n指定打断位置或 [交点(J)/画线(L)] <结束>: ", "J L");
                    ppo.AllowNone = true;
                    PromptPointResult ppr = ed.GetPoint(ppo);

                    if (ppr.Status == PromptStatus.OK)
                    {
                        Point3d pt = ppr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                        int count = BreakAtPoint(ed, db, ids, pt, out int n);
                        if (count == 0) ed.WriteMessage("\n该点处没有可打断的图形（可能在端点上）。");
                        broken += count;
                        pieces += n;
                        continue;
                    }
                    if (ppr.Status == PromptStatus.Keyword)
                    {
                        Dictionary<ObjectId, List<Point3d>> points = ppr.StringResult == "J"
                            ? CollectMutualIntersections(db, ids)
                            : CollectTempLineIntersections(ed, db, ids);
                        if (points == null) { ed.WriteMessage("\n已取消"); break; }
                        BreakAll(db, points, ref broken, ref pieces);
                        break;
                    }
                    if (ppr.Status != PromptStatus.None) ed.WriteMessage("\n已取消");
                    break;
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }

            ed.WriteMessage(broken == 0 ? "\n没有图形被打断。" : $"\n已打断 {broken} 个图形，生成 {pieces} 段。");
        }

        private static List<ObjectId> SelectCurves(Editor ed)
        {
            var opt = new PromptSelectionOptions { MessageForAdding = "\n请选择需要打断的图形: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TypeFilter) });
            PromptSelectionResult res = ed.GetSelection(opt, filter);
            if (res.Status != PromptStatus.OK) return null;
            return res.Value.GetObjectIds().ToList();
        }

        /// <summary>
        /// 在指定点打断：经过该点的所选图形全部打断；都不经过时，打断离该点最近的图形（取垂足）。
        /// 新线段替换 ids 中的原图形，返回被打断的图形数。
        /// </summary>
        private static int BreakAtPoint(Editor ed, Database db, List<ObjectId> ids, Point3d pt, out int pieces)
        {
            const double onCurveTol = 1e-6;
            pieces = 0;
            Vector3d viewDir = ed.GetCurrentView().ViewDirection;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var hits = new List<KeyValuePair<Curve, Point3d>>();
                Curve nearest = null;
                Point3d nearestPt = Point3d.Origin;
                double nearestDist = double.MaxValue;
                foreach (ObjectId id in ids)
                {
                    if (id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Curve c)) continue;
                    Point3d on;
                    try { on = c.GetClosestPointTo(pt, viewDir, false); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                    double d = ProjectedDistance(on, pt, viewDir);
                    if (d < onCurveTol) hits.Add(new KeyValuePair<Curve, Point3d>(c, on));
                    if (d < nearestDist) { nearestDist = d; nearest = c; nearestPt = on; }
                }
                if (hits.Count == 0 && nearest != null) hits.Add(new KeyValuePair<Curve, Point3d>(nearest, nearestPt));

                int count = 0;
                foreach (KeyValuePair<Curve, Point3d> hit in hits)
                {
                    ObjectId oldId = hit.Key.ObjectId;
                    List<ObjectId> created = CurveBreaker.Break(tr, hit.Key, new[] { hit.Value });
                    if (created == null) continue;
                    ids.Remove(oldId);
                    ids.AddRange(created);
                    pieces += created.Count;
                    count++;
                }
                tr.Commit();
                return count;
            }
        }

        private static Dictionary<ObjectId, List<Point3d>> CollectMutualIntersections(Database db, List<ObjectId> ids)
        {
            var result = new Dictionary<ObjectId, List<Point3d>>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                List<Curve> curves = ids.Where(id => !id.IsErased)
                                        .Select(id => tr.GetObject(id, OpenMode.ForRead) as Curve)
                                        .Where(c => c != null).ToList();
                for (int i = 0; i < curves.Count; i++)
                {
                    for (int j = i + 1; j < curves.Count; j++)
                    {
                        var pts = new Point3dCollection();
                        try { curves[i].IntersectWith(curves[j], Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero); }
                        catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                        foreach (Point3d p in pts)
                        {
                            AddPoint(result, curves[i].ObjectId, p);
                            AddPoint(result, curves[j].ObjectId, p);
                        }
                    }
                }
                tr.Commit();
            }
            return result;
        }

        // 用户按 Esc 时返回 null
        private static Dictionary<ObjectId, List<Point3d>> CollectTempLineIntersections(Editor ed, Database db, List<ObjectId> ids)
        {
            PromptPointResult r1 = ed.GetPoint("\n指定打断线第一点: ");
            if (r1.Status != PromptStatus.OK) return null;
            var ppo = new PromptPointOptions("\n指定打断线第二点: ") { UseBasePoint = true, BasePoint = r1.Value };
            PromptPointResult r2 = ed.GetPoint(ppo);
            if (r2.Status != PromptStatus.OK) return null;

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            var result = new Dictionary<ObjectId, List<Point3d>>();
            using (var cutter = new Line(r1.Value.TransformBy(ucs), r2.Value.TransformBy(ucs)))
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    if (id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Curve c)) continue;
                    var pts = new Point3dCollection();
                    try { cutter.IntersectWith(c, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                    foreach (Point3d p in pts) AddPoint(result, id, p);
                }
                tr.Commit();
            }
            return result;
        }

        private static void BreakAll(Database db, Dictionary<ObjectId, List<Point3d>> points, ref int broken, ref int pieces)
        {
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (KeyValuePair<ObjectId, List<Point3d>> kv in points)
                {
                    if (!(tr.GetObject(kv.Key, OpenMode.ForRead) is Curve c)) continue;
                    List<ObjectId> created = CurveBreaker.Break(tr, c, kv.Value);
                    if (created == null) continue;
                    broken++;
                    pieces += created.Count;
                }
                tr.Commit();
            }
        }

        private static void AddPoint(Dictionary<ObjectId, List<Point3d>> map, ObjectId id, Point3d p)
        {
            if (!map.TryGetValue(id, out List<Point3d> list)) map[id] = list = new List<Point3d>();
            list.Add(p);
        }

        private static double ProjectedDistance(Point3d a, Point3d b, Vector3d viewDir)
        {
            Vector3d v = a - b;
            Vector3d n = viewDir.GetNormal();
            return (v - n.MultiplyBy(v.DotProduct(n))).Length;
        }
    }

    internal static class CurveBreaker
    {
        private const double PointTol = 1e-6;

        /// <summary>
        /// 在给定点处打断曲线：新线段加入原图形所在空间并删除原图形，返回新线段的 ObjectId。
        /// 没有有效的打断点时返回 null。封闭图形只有一个打断点时在该点断开，结果仍是一段。
        /// </summary>
        public static List<ObjectId> Break(Transaction tr, Curve curve, IEnumerable<Point3d> points)
        {
            List<double> pars = ToParameters(curve, points);
            if (pars.Count == 0) return null;

            List<Curve> parts = Split(curve, pars);
            if (parts.Count == 0) return null;

            var space = (BlockTableRecord)tr.GetObject(curve.OwnerId, OpenMode.ForWrite);
            var ids = new List<ObjectId>();
            foreach (Curve part in parts)
            {
                part.SetPropertiesFrom(curve);
                ids.Add(space.AppendEntity(part));
                tr.AddNewlyCreatedDBObject(part, true);
            }
            curve.UpgradeOpen();
            curve.Erase();
            return ids;
        }

        // 投影到曲线上转成参数，排序去重；开放曲线去掉端点，封闭曲线把终点参数并到起点
        private static List<double> ToParameters(Curve curve, IEnumerable<Point3d> points)
        {
            bool closed = curve.Closed;
            var onCurve = new List<KeyValuePair<double, Point3d>>();
            foreach (Point3d p in points)
            {
                Point3d on;
                double par;
                try
                {
                    on = curve.GetClosestPointTo(p, false);
                    par = curve.GetParameterAtPoint(on);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    continue;
                }
                if (IsAtEnd(curve, on, closed)) continue;
                if (closed && IsNear(curve, curve.EndParam, on)) par = curve.StartParam;
                onCurve.Add(new KeyValuePair<double, Point3d>(par, on));
            }

            var result = new List<double>();
            Point3d? last = null;
            foreach (KeyValuePair<double, Point3d> kv in onCurve.OrderBy(kv => kv.Key))
            {
                if (last.HasValue && last.Value.DistanceTo(kv.Value) < PointTol) continue;
                result.Add(kv.Key);
                last = kv.Value;
            }
            return result;
        }

        private static bool IsAtEnd(Curve curve, Point3d on, bool closed)
        {
            if (closed || curve is Xline) return false;
            if (IsNear(curve, curve.StartParam, on)) return true;
            return !(curve is Ray) && IsNear(curve, curve.EndParam, on);
        }

        private static bool IsNear(Curve curve, double param, Point3d p)
        {
            try
            {
                return curve.GetPointAtParameter(param).DistanceTo(p) < PointTol;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                return false;
            }
        }

        private static List<Curve> Split(Curve curve, List<double> pars)
        {
            // 圆单点断开：起止角都在该点的整圆弧
            if (curve is Circle circle && pars.Count == 1)
            {
                Vector3d xAxis = Vector3d.XAxis.TransformBy(Matrix3d.PlaneToWorld(circle.Normal));
                Vector3d dir = circle.GetPointAtParameter(pars[0]) - circle.Center;
                double angle = xAxis.GetAngleTo(dir, circle.Normal);
                return new List<Curve> { new Arc(circle.Center, circle.Normal, circle.Radius, angle, angle + 2 * Math.PI - 1e-9) };
            }

            DBObjectCollection objs = curve.GetSplitCurves(new DoubleCollection(pars.ToArray()));
            var list = new List<Curve>();
            foreach (DBObject obj in objs)
            {
                if (obj is Curve c) list.Add(c);
                else obj.Dispose();
            }

            // 封闭多段线还会在起点顶点处多断一次，把首尾两段接回去
            if (curve.Closed && list.Count == pars.Count + 1 && list[0] is Polyline first && list[list.Count - 1] is Polyline last)
            {
                try
                {
                    last.JoinEntity(first);
                    // 接成环后 JoinEntity 会自动设为闭合，需要改回开放并补上回到起点的顶点
                    if (last.Closed)
                    {
                        Point2d start = last.GetPoint2dAt(0);
                        last.Closed = false;
                        last.AddVertexAt(last.NumberOfVertices, start, 0, 0, 0);
                    }
                    first.Dispose();
                    list.RemoveAt(0);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    // 接不上时保留多出的一段
                }
            }
            return list;
        }
    }
}
