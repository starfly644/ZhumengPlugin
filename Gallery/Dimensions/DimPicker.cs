using System;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    public enum PickResult
    {
        Ok,
        /// <summary>改了比例或设置，调用方应重新准备样式后再取点</summary>
        Restart,
        Cancel,
    }

    /// <summary>标注命令公用的取点 / 选段 / 选尺寸</summary>
    public static class DimPicker
    {
        private const double Tol = 1e-6;

        /// <summary>
        /// 第一点或选对象：点中图形（无捕捉）取该段两端；回车再选对象；B 改比例，S 打开设置。
        /// 输出的 p1 / p2 为 WCS。
        /// </summary>
        public static PickResult PickSegment(Editor ed, Database db, string hint, out Point3d p1, out Point3d p2)
        {
            p1 = p2 = Point3d.Origin;
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;

            while (true)
            {
                ObjectId hovered = ObjectId.Null;
                Point3d hoverPick = Point3d.Origin;
                bool snapped = false;
                PointMonitorEventHandler monitor = (s, e) =>
                {
                    snapped = (e.Context.History & PointHistoryBits.ObjectSnapped) != 0;
                    hovered = ObjectId.Null;
                    try
                    {
                        FullSubentityPath[] paths = e.Context.GetPickedEntities();
                        if (paths != null && paths.Length > 0)
                        {
                            ObjectId[] ids = paths[0].GetObjectIds();
                            if (ids != null && ids.Length > 0) hovered = ids[ids.Length - 1];
                        }
                        hoverPick = e.Context.ComputedPoint;
                    }
                    catch (System.Exception)
                    {
                    }
                };

                ed.PointMonitor += monitor;
                PromptPointResult ppr;
                try
                {
                    var ppo = new PromptPointOptions("");
                    ppo.SetMessageAndKeywords(
                        $"\n指定第一个尺寸界线原点或选择对象 [{hint}] [比例(B)/设置(S)]: ", "B S");
                    ppo.AllowNone = true;
                    ppr = ed.GetPoint(ppo);
                }
                finally
                {
                    ed.PointMonitor -= monitor;
                }

                switch (ppr.Status)
                {
                    case PromptStatus.Keyword:
                        if (ppr.StringResult == "B") DrawingScaleService.PromptAndApply();
                        else if (ppr.StringResult == "S") DimSettingsDialog.Edit();
                        return PickResult.Restart;

                    case PromptStatus.None:
                        return PickEntitySegment(ed, db, out p1, out p2) ? PickResult.Ok : PickResult.Cancel;

                    case PromptStatus.OK:
                        if (!snapped && !hovered.IsNull &&
                            GetSegmentEnds(db, hovered, hoverPick, out p1, out p2) == null)
                            return PickResult.Ok;

                        Point3d firstUcs = ppr.Value;
                        var ppo2 = new PromptPointOptions("\n指定第二个尺寸界线原点: ")
                        {
                            UseBasePoint = true,
                            BasePoint = firstUcs,
                            UseDashedLine = true,
                        };
                        PromptPointResult ppr2 = ed.GetPoint(ppo2);
                        if (ppr2.Status != PromptStatus.OK) return PickResult.Cancel;
                        if (ppr2.Value.DistanceTo(firstUcs) < Tol)
                        {
                            ed.WriteMessage("\n两点不能重合。");
                            continue;
                        }
                        p1 = firstUcs.TransformBy(ucs);
                        p2 = ppr2.Value.TransformBy(ucs);
                        return PickResult.Ok;

                    default:
                        return PickResult.Cancel;
                }
            }
        }

        public static bool PickEntitySegment(Editor ed, Database db, out Point3d p1, out Point3d p2)
        {
            p1 = p2 = Point3d.Origin;
            while (true)
            {
                var opt = new PromptEntityOptions("\n选择直线、多段线或圆弧: ");
                opt.SetRejectMessage("\n请选择直线、多段线或圆弧。");
                opt.AddAllowedClass(typeof(Line), true);
                opt.AddAllowedClass(typeof(Polyline), true);
                opt.AddAllowedClass(typeof(Arc), true);
                opt.AllowObjectOnLockedLayer = true;
                PromptEntityResult res = ed.GetEntity(opt);
                if (res.Status != PromptStatus.OK) return false;

                Point3d picked = res.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);
                string err = GetSegmentEnds(db, res.ObjectId, picked, out p1, out p2);
                if (err == null) return true;
                ed.WriteMessage("\n" + err);
            }
        }

        /// <summary>直线 / 圆弧取两端；多段线取点中的那一段。成功返回 null，否则返回原因</summary>
        public static string GetSegmentEnds(Database db, ObjectId id, Point3d pickedWcs, out Point3d start, out Point3d end)
        {
            start = end = Point3d.Origin;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                if (obj is Line line)
                {
                    start = line.StartPoint;
                    end = line.EndPoint;
                }
                else if (obj is Arc arc)
                {
                    start = arc.StartPoint;
                    end = arc.EndPoint;
                }
                else if (obj is Polyline pl)
                {
                    Point3d onCurve = pl.GetClosestPointTo(pickedWcs, false);
                    double param = pl.GetParameterAtPoint(onCurve);
                    int segCount = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                    int index = Math.Min(Math.Max((int)Math.Floor(param), 0), Math.Max(segCount - 1, 0));
                    SegmentType type = pl.GetSegmentType(index);
                    if (type == SegmentType.Line)
                    {
                        LineSegment3d seg = pl.GetLineSegmentAt(index);
                        start = seg.StartPoint;
                        end = seg.EndPoint;
                    }
                    else if (type == SegmentType.Arc)
                    {
                        CircularArc3d seg = pl.GetArcSegmentAt(index);
                        start = seg.StartPoint;
                        end = seg.EndPoint;
                    }
                    else return "点中的不是直线段或圆弧段。";
                }
                else return "请选择直线、多段线或圆弧。";
                tr.Commit();
            }
            return start.DistanceTo(end) > Tol ? null : "所选线段长度为 0。";
        }

        /// <summary>选择尺寸标注（支持先选后执行），只保留 Dimension；取消或为空返回 null</summary>
        public static ObjectId[] SelectDimensions(Editor ed, string message)
        {
            RXClass dimClass = RXObject.GetClass(typeof(Dimension));
            ObjectId[] ids = null;

            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value.Count > 0)
            {
                ed.SetImpliedSelection(new ObjectId[0]);
                ids = implied.Value.GetObjectIds();
            }
            else
            {
                var opt = new PromptSelectionOptions { MessageForAdding = message };
                var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "DIMENSION") });
                PromptSelectionResult res = ed.GetSelection(opt, filter);
                if (res.Status != PromptStatus.OK) return null;
                ids = res.Value.GetObjectIds();
            }

            ids = ids.Where(id => id.ObjectClass.IsDerivedFrom(dimClass)).ToArray();
            if (ids.Length == 0)
            {
                ed.WriteMessage("\n没有选中尺寸标注。");
                return null;
            }
            return ids;
        }

        /// <summary>点选一个线性尺寸（转角或对齐），取消返回 Null</summary>
        public static ObjectId PickLinearDimension(Editor ed, string message, out Point3d pickedWcs)
        {
            pickedWcs = Point3d.Origin;
            var opt = new PromptEntityOptions(message);
            opt.SetRejectMessage("\n请选择线性尺寸（转角或对齐标注）。");
            opt.AddAllowedClass(typeof(RotatedDimension), true);
            opt.AddAllowedClass(typeof(AlignedDimension), true);
            opt.AllowObjectOnLockedLayer = true;
            PromptEntityResult res = ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return ObjectId.Null;
            pickedWcs = res.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);
            return res.ObjectId;
        }
    }
}
