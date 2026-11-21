using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using System.Collections.Generic;

// 注册命令类（只需1次）
[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.FinalSurface))]

namespace AutoCAD_CSharp_plug_in
{
    public class FinalSurface
    {
        private static double _lastOffset = 10;
        private static string _lastLayer = "NEW-完成面";
        private static bool _lastInside = true;

        [CommandMethod("awcm", CommandFlags.Modal)]
        public void DrawFinalSurface()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            if (!PromptOffset(ed, out double offset)) return;
            if (!PromptLayer(ed, out string layerName)) return;
            List<Point3d> pts = PromptPoints(ed);
            if (pts == null) return;
            if (!PromptDirection(ed, out bool inside)) return;

            try
            {
                List<Polyline> result;
                bool ambiguous;
                using (Polyline src = BuildPolyline(pts))
                {
                    result = OffsetInOut(src, offset, inside, out ambiguous);
                }

                if (result.Count == 0)
                {
                    ed.WriteMessage("\n偏移失败：距离可能过大或路径自相交。");
                    return;
                }

                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    EnsureLayerExists(tr, db, layerName);
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (Polyline pl in result)
                    {
                        pl.TransformBy(ucs);
                        pl.Layer = layerName;
                        space.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                    }
                    tr.Commit();
                }

                if (ambiguous)
                    ed.WriteMessage("\n提示：点位共线，无法区分内外，已按画线方向左侧偏移。");
                ed.WriteMessage($"\n完成面创建成功 | 偏移:{offset} | 方向:{(inside ? "向内" : "向外")}");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        private static bool PromptOffset(Editor ed, out double offset)
        {
            offset = _lastOffset;
            var opt = new PromptDoubleOptions($"\n输入偏移距离 <{_lastOffset}>: ")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false
            };
            PromptDoubleResult res = ed.GetDouble(opt);
            if (res.Status == PromptStatus.OK) offset = res.Value;
            else if (res.Status != PromptStatus.None) { ed.WriteMessage("\n已取消"); return false; }

            _lastOffset = offset;
            return true;
        }

        private static bool PromptLayer(Editor ed, out string layerName)
        {
            layerName = _lastLayer;
            PromptResult res = ed.GetString(new PromptStringOptions($"\n输入图层名称 <{_lastLayer}>: "));
            if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return false; }

            if (!string.IsNullOrWhiteSpace(res.StringResult))
                layerName = res.StringResult.Trim();

            try
            {
                SymbolUtilityServices.ValidateSymbolName(layerName, false);
            }
            catch (System.Exception)
            {
                ed.WriteMessage($"\n图层名 \"{layerName}\" 包含非法字符。");
                return false;
            }

            _lastLayer = layerName;
            return true;
        }

        // 返回 UCS 坐标的点；用户按 Esc 时返回 null
        private static List<Point3d> PromptPoints(Editor ed)
        {
            var pts = new List<Point3d>();
            while (true)
            {
                PromptPointOptions ppo;
                if (pts.Count == 0)
                {
                    ppo = new PromptPointOptions("\n指定起点: ");
                }
                else
                {
                    ppo = new PromptPointOptions("");
                    ppo.SetMessageAndKeywords("\n指定下一点或 [放弃(U)] <结束>: ", "U");
                    ppo.UseBasePoint = true;
                    ppo.BasePoint = pts[pts.Count - 1];
                    ppo.AllowNone = true;
                }

                PromptPointResult ppr = ed.GetPoint(ppo);
                switch (ppr.Status)
                {
                    case PromptStatus.OK:
                        if (pts.Count == 0 || !ppr.Value.IsEqualTo(pts[pts.Count - 1]))
                            pts.Add(ppr.Value);
                        break;
                    case PromptStatus.Keyword:
                        pts.RemoveAt(pts.Count - 1);
                        break;
                    case PromptStatus.None:
                        if (pts.Count >= 2) return pts;
                        ed.WriteMessage("\n至少需要2个点！");
                        break;
                    default:
                        ed.WriteMessage("\n已取消");
                        return null;
                }
            }
        }

        private static bool PromptDirection(Editor ed, out bool inside)
        {
            inside = _lastInside;
            var opt = new PromptKeywordOptions("");
            opt.SetMessageAndKeywords($"\n指定偏移方向 [向内(1)/向外(2)] <{(_lastInside ? "1" : "2")}>: ", "1 2");
            opt.AllowNone = true;

            PromptResult res = ed.GetKeywords(opt);
            if (res.Status == PromptStatus.OK) inside = res.StringResult == "1";
            else if (res.Status != PromptStatus.None) { ed.WriteMessage("\n已取消"); return false; }

            _lastInside = inside;
            return true;
        }

        private static Polyline BuildPolyline(List<Point3d> pts)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++)
                pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Elevation = pts[0].Z;
            return pl;
        }

        // 正负两侧各偏移一次，按围合面积判断内外，与点取顺序无关
        private static List<Polyline> OffsetInOut(Polyline src, double dist, bool inside, out bool ambiguous)
        {
            List<Polyline> right = ToPolylines(src.GetOffsetCurves(dist));
            List<Polyline> left = ToPolylines(src.GetOffsetCurves(-dist));

            double areaRight = SumArea(right);
            double areaLeft = SumArea(left);
            ambiguous = System.Math.Abs(areaRight - areaLeft) < Tolerance.Global.EqualPoint;

            bool keepRight = ambiguous ? !inside : (inside ? areaRight < areaLeft : areaRight > areaLeft);
            List<Polyline> keep = keepRight ? right : left;
            foreach (Polyline pl in keepRight ? left : right) pl.Dispose();
            return keep;
        }

        private static List<Polyline> ToPolylines(DBObjectCollection objs)
        {
            var list = new List<Polyline>();
            foreach (DBObject obj in objs)
            {
                if (obj is Polyline pl) list.Add(pl);
                else obj.Dispose();
            }
            return list;
        }

        private static double SumArea(List<Polyline> plines)
        {
            double total = 0;
            foreach (Polyline pl in plines)
            {
                int n = pl.NumberOfVertices;
                double sum = 0;
                for (int i = 0; i < n; i++)
                {
                    Point2d a = pl.GetPoint2dAt(i);
                    Point2d b = pl.GetPoint2dAt((i + 1) % n);
                    sum += a.X * b.Y - b.X * a.Y;
                }
                total += System.Math.Abs(sum) / 2;
            }
            return total;
        }

        private static void EnsureLayerExists(Transaction tr, Database db, string layerName)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return;

            lt.UpgradeOpen();
            var layer = new LayerTableRecord { Name = layerName };
            lt.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
        }
    }
}
