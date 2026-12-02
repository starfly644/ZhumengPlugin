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
    /// <summary>DDE 移脚点、DDL 脚点排齐、DDAA 文字避让、DDT 文字移位、DDM mm/m 切换</summary>
    public class DimAdvancedCommands
    {
        private const double FootTol = 1e-4;

        /// <summary>DDE：移动一个尺寸界线原点，同串共用该点的相邻尺寸一起移动</summary>
        public void MoveFoot()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            ObjectId id = DimPicker.PickLinearDimension(ed, "\n选择尺寸（点在要移动的尺寸界线附近）: ", out Point3d picked);
            if (id.IsNull) return;

            LinearInfo source;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                DimEditService.TryGetLinear((Dimension)tr.GetObject(id, OpenMode.ForRead), out source);
                tr.Commit();
            }
            if (source == null) return;

            double t = DimChain.Parameter(picked, source.X1, source.Axis);
            Point3d oldFoot = Math.Abs(t) <= Math.Abs(t - source.T2) ? source.X1 : source.X2;

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            var ppo = new PromptPointOptions("\n指定新的尺寸界线原点: ")
            {
                UseBasePoint = true,
                BasePoint = oldFoot.TransformBy(ucs.Inverse()),
                UseDashedLine = true,
            };
            PromptPointResult res = ed.GetPoint(ppo);
            if (res.Status != PromptStatus.OK) return;
            Point3d newFoot = res.Value.TransformBy(ucs);

            double tol = 0.005 * DrawingScaleService.GetScale(db);
            int n = 0;
            DimEditService.Run((tr, database) =>
            {
                var space = (BlockTableRecord)tr.GetObject(database.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId oid in space)
                {
                    if (!(tr.GetObject(oid, OpenMode.ForRead) is Dimension dim)) continue;
                    if (!DimEditService.TryGetLinear(dim, out LinearInfo info)) continue;
                    if (oid != id && !DimEditService.IsCollinear(source, info, tol)) continue;
                    bool m1 = info.X1.DistanceTo(oldFoot) < FootTol;
                    bool m2 = info.X2.DistanceTo(oldFoot) < FootTol;
                    if (!m1 && !m2) continue;

                    DimEditService.TryGetLinear(DimEditService.OpenForWrite(tr, oid), out LinearInfo w);
                    w.SetFeet(m1 ? newFoot : w.X1, m2 ? newFoot : w.X2);
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已移动 {n} 个尺寸的脚点");
        }

        /// <summary>DDL：尺寸界线原点沿界线方向移到基准线上</summary>
        public void AlignFeet()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要排齐脚点的尺寸: ");
            if (ids == null) return;

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            PromptPointResult r1 = ed.GetPoint(new PromptPointOptions("\n指定脚点对齐位置: "));
            if (r1.Status != PromptStatus.OK) return;
            var o2 = new PromptPointOptions("\n指定基准线第二点 <平行于各尺寸>: ")
            {
                AllowNone = true,
                UseBasePoint = true,
                BasePoint = r1.Value,
                UseDashedLine = true,
            };
            PromptPointResult r2 = ed.GetPoint(o2);
            if (r2.Status != PromptStatus.OK && r2.Status != PromptStatus.None) return;

            Point3d p1 = r1.Value.TransformBy(ucs);
            Vector3d? lineDir = null;
            if (r2.Status == PromptStatus.OK)
            {
                Vector3d v = r2.Value.TransformBy(ucs) - p1;
                if (v.Length > DimChain.Tol) lineDir = v.GetNormal();
            }

            int n = 0, skipped = 0;
            DimEditService.Run((tr, db) =>
            {
                foreach (ObjectId id in ids)
                {
                    var dim = (Dimension)tr.GetObject(id, OpenMode.ForRead);
                    if (!DimEditService.TryGetLinear(dim, out LinearInfo info)) { skipped++; continue; }
                    if (!TryMoveToLine(info.X1, info.Perp, info.Normal, p1, lineDir, out Point3d x1) ||
                        !TryMoveToLine(info.X2, info.Perp, info.Normal, p1, lineDir, out Point3d x2))
                    {
                        skipped++;
                        continue;
                    }
                    DimEditService.TryGetLinear(DimEditService.OpenForWrite(tr, id), out LinearInfo w);
                    w.SetFeet(x1, x2);
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已排齐 {n} 个尺寸的脚点" + (skipped > 0 ? $"，{skipped} 个无法排齐或不是线性尺寸" : ""));
        }

        /// <summary>点沿 perp 方向移到过 p1 的基准线上；lineDir 为空时基准线垂直于 perp</summary>
        private static bool TryMoveToLine(Point3d x, Vector3d perp, Vector3d normal, Point3d p1, Vector3d? lineDir, out Point3d result)
        {
            result = x;
            if (lineDir == null)
            {
                result = x + perp * (p1 - x).DotProduct(perp);
                return true;
            }
            double denom = perp.CrossProduct(lineDir.Value).DotProduct(normal);
            if (Math.Abs(denom) < 1e-9) return false;
            double s = (p1 - x).CrossProduct(lineDir.Value).DotProduct(normal) / denom;
            result = x + perp * s;
            return true;
        }

        /// <summary>DDAA：同一尺寸线上文字重叠时，把后面的文字逐层抬到尺寸线外侧</summary>
        public void AvoidText()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要避让文字的尺寸: ");
            if (ids == null) return;

            double tol = 0.005 * DrawingScaleService.GetScale(doc.Database);
            int moved = 0;
            DimEditService.Run((tr, db) =>
            {
                var infos = new List<LinearInfo>();
                foreach (ObjectId id in ids)
                    if (DimEditService.TryGetLinear((Dimension)tr.GetObject(id, OpenMode.ForRead), out LinearInfo info))
                        infos.Add(info);

                while (infos.Count > 0)
                {
                    LinearInfo seed = infos[0];
                    List<LinearInfo> group = infos.Where(i => i == seed || DimEditService.IsCollinear(seed, i, tol)).ToList();
                    infos.RemoveAll(group.Contains);
                    if (group.Count < 2) continue;

                    Point3d origin = seed.DimLine;
                    Vector3d axis = seed.Axis;
                    Vector3d up = (seed.DimLine - seed.X1).DotProduct(seed.Perp) >= 0 ? seed.Perp : seed.Perp.Negate();
                    var levelEnds = new List<double>();

                    foreach (LinearInfo info in group.OrderBy(i => DimChain.Parameter(i.DimLineMid, origin, axis)))
                    {
                        Dimension dim = info.Dim;
                        double scale = dim.Dimscale <= 0 ? 1 : dim.Dimscale;
                        double h = dim.Dimtxt * scale;
                        double gap = Math.Abs(dim.Dimgap) * scale;
                        string text = !string.IsNullOrEmpty(dim.DimensionText) && !dim.DimensionText.Contains("<>")
                            ? dim.DimensionText
                            : DimEditService.MeasurementText(dim);
                        double width = text.Length * h * 0.7 + gap * 2;

                        double center = DimChain.Parameter(info.DimLineMid, origin, axis);
                        double start = center - width / 2;
                        int level = levelEnds.FindIndex(end => start >= end);
                        if (level < 0)
                        {
                            levelEnds.Add(double.NegativeInfinity);
                            level = levelEnds.Count - 1;
                        }
                        levelEnds[level] = center + width / 2;
                        if (level == 0) continue;

                        Dimension w = DimEditService.OpenForWrite(tr, dim.ObjectId);
                        w.Dimtmove = 2;
                        w.TextPosition = info.DimLineMid + up * (gap + h / 2 + level * h * 1.4);
                        moved++;
                    }
                }
            });
            ed.WriteMessage($"\n[标注] 已移动 {moved} 个尺寸文字");
        }

        /// <summary>DDT：拖动尺寸文字到新位置，尺寸线不动</summary>
        public void MoveText()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            var opt = new PromptEntityOptions("\n选择尺寸: ");
            opt.SetRejectMessage("\n请选择尺寸标注。");
            opt.AddAllowedClass(typeof(Dimension), false);
            opt.AllowObjectOnLockedLayer = true;
            PromptEntityResult er = ed.GetEntity(opt);
            if (er.Status != PromptStatus.OK) return;

            Point3d textPos;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                textPos = ((Dimension)tr.GetObject(er.ObjectId, OpenMode.ForRead)).TextPosition;
                tr.Commit();
            }

            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            var ppo = new PromptPointOptions("\n指定文字新位置: ")
            {
                UseBasePoint = true,
                BasePoint = textPos.TransformBy(ucs.Inverse()),
                UseDashedLine = true,
            };
            PromptPointResult res = ed.GetPoint(ppo);
            if (res.Status != PromptStatus.OK) return;
            Point3d target = res.Value.TransformBy(ucs);

            DimEditService.Run((tr, database) => DimEditService.OpenForWrite(tr, er.ObjectId).TextPosition = target);
        }

        /// <summary>DDM：所选尺寸在 mm 与 m 之间切换（DIMLFAC 1 ↔ 0.001，精度 0 ↔ 2）</summary>
        public void ToggleUnit()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要切换单位的尺寸: ");
            if (ids == null) return;

            bool toMeters = true;
            int n = 0;
            DimEditService.Run((tr, db) =>
            {
                var first = (Dimension)tr.GetObject(ids[0], OpenMode.ForRead);
                toMeters = Math.Abs(Math.Abs(first.Dimlfac) - 1) < 1e-9;
                foreach (ObjectId id in ids)
                {
                    Dimension w = DimEditService.OpenForWrite(tr, id);
                    w.Dimlfac = toMeters ? 0.001 : 1;
                    w.Dimdec = toMeters ? 2 : 0;
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已把 {n} 个尺寸切换为{(toMeters ? "米" : "毫米")}");
        }
    }
}
