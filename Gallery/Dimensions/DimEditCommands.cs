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
    /// <summary>DD1 合并、DD2 断开、DDV 尺寸线排齐、DDF 固化、DDRE 恢复、DD0 取整</summary>
    public class DimEditCommands
    {
        /// <summary>DD1：同方向、尺寸线共线的线性尺寸合并为一条</summary>
        public void Merge()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要合并的线性尺寸: ");
            if (ids == null) return;

            double tol = 0.005 * DrawingScaleService.GetScale(doc.Database);
            int merged = 0, groups = 0, skipped = 0;
            DimEditService.Run((tr, db) =>
            {
                var infos = new List<LinearInfo>();
                foreach (ObjectId id in ids)
                {
                    if (DimEditService.TryGetLinear((Dimension)tr.GetObject(id, OpenMode.ForRead), out LinearInfo info))
                        infos.Add(info);
                    else skipped++;
                }

                while (infos.Count > 0)
                {
                    LinearInfo seed = infos[0];
                    List<LinearInfo> group = infos.Where(i => i == seed || DimEditService.IsCollinear(seed, i, tol)).ToList();
                    infos.RemoveAll(group.Contains);
                    if (group.Count < 2)
                    {
                        skipped++;
                        continue;
                    }

                    Point3d origin = seed.X1;
                    List<Point3d> feet = group.SelectMany(i => new[] { i.X1, i.X2 })
                        .OrderBy(p => DimChain.Parameter(p, origin, seed.Axis)).ToList();

                    Dimension keep = DimEditService.OpenForWrite(tr, seed.Dim.ObjectId);
                    DimEditService.TryGetLinear(keep, out LinearInfo keepInfo);
                    keepInfo.SetFeet(feet[0], feet[feet.Count - 1]);
                    foreach (LinearInfo other in group.Skip(1))
                        DimEditService.OpenForWrite(tr, other.Dim.ObjectId).Erase();
                    merged += group.Count;
                    groups++;
                }
            });
            ed.WriteMessage($"\n[标注] 已把 {merged} 个尺寸合并为 {groups} 个" + (skipped > 0 ? $"，{skipped} 个不共线或不是线性尺寸，未处理" : ""));
        }

        /// <summary>DD2：在指定位置把线性尺寸断开为两段，可连续点多处</summary>
        public void Split()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId id = DimPicker.PickLinearDimension(ed, "\n选择要断开的线性尺寸: ", out _);
            if (id.IsNull) return;

            var pieces = new List<ObjectId> { id };
            while (true)
            {
                var ppo = new PromptPointOptions("\n指定断开位置 <结束>: ") { AllowNone = true };
                PromptPointResult res = ed.GetPoint(ppo);
                if (res.Status != PromptStatus.OK) return;
                Point3d pt = res.Value.TransformBy(ed.CurrentUserCoordinateSystem);

                bool found = false;
                DimEditService.Run((tr, db) =>
                {
                    foreach (ObjectId pieceId in pieces.ToList())
                    {
                        if (pieceId.IsErased) continue;
                        Dimension dim = DimEditService.OpenForWrite(tr, pieceId);
                        if (!DimEditService.TryGetLinear(dim, out LinearInfo info)) continue;
                        double t = DimChain.Parameter(pt, info.X1, info.Axis);
                        if (t <= DimChain.Tol || t >= info.T2 - DimChain.Tol) continue;

                        Point3d foot = DimChain.Project(pt, info.X1, info.Axis);
                        Point3d oldX2 = info.X2;
                        var copy = (Dimension)dim.Clone();
                        info.SetFeet(info.X1, foot);
                        DimEditService.TryGetLinear(copy, out LinearInfo copyInfo);
                        copyInfo.SetFeet(foot, oldX2);

                        var owner = (BlockTableRecord)tr.GetObject(dim.OwnerId, OpenMode.ForWrite);
                        pieces.Add(owner.AppendEntity(copy));
                        tr.AddNewlyCreatedDBObject(copy, true);
                        found = true;
                        break;
                    }
                });
                if (!found) ed.WriteMessage("\n该位置不在尺寸范围内。");
            }
        }

        /// <summary>DDV：选中的同方向尺寸，尺寸线移到指定点所在的线上</summary>
        public void AlignDimLines()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要排齐的尺寸: ");
            if (ids == null) return;
            Point3d? target = CadSelectionHelper.GetPointWcs(ed, "\n指定尺寸线位置: ");
            if (target == null) return;

            int done = 0, skipped = 0;
            DimEditService.Run((tr, db) =>
            {
                LinearInfo reference = null;
                foreach (ObjectId id in ids)
                {
                    var dim = (Dimension)tr.GetObject(id, OpenMode.ForRead);
                    if (!DimEditService.TryGetLinear(dim, out LinearInfo info)) { skipped++; continue; }
                    if (reference == null) reference = info;
                    else if (!DimEditService.IsParallel(reference, info)) { skipped++; continue; }

                    DimEditService.TryGetLinear(DimEditService.OpenForWrite(tr, id), out LinearInfo w);
                    w.SetDimLine(target.Value);
                    done++;
                }
            });
            ed.WriteMessage($"\n[标注] 已排齐 {done} 个尺寸" + (skipped > 0 ? $"，{skipped} 个方向不同或不是线性尺寸，未处理" : ""));
        }

        /// <summary>DDF：把当前测量值写成替代文字，之后拉伸图形不再变化</summary>
        public void Freeze()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要固化的尺寸: ");
            if (ids == null) return;

            int n = 0;
            DimEditService.Run((tr, db) =>
            {
                foreach (ObjectId id in ids)
                {
                    var dim = (Dimension)tr.GetObject(id, OpenMode.ForRead);
                    string text = dim.DimensionText ?? "";
                    if (text.Length > 0 && !text.Contains("<>")) continue;
                    string measured = DimEditService.MeasurementText(dim);
                    string frozen = text.Length == 0 ? measured : text.Replace("<>", measured);
                    DimEditService.OpenForWrite(tr, id).DimensionText = frozen;
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已固化 {n} 个尺寸");
        }

        /// <summary>DDRE：清除替代文字，恢复按测量值显示</summary>
        public void Restore()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要恢复测量值的尺寸: ");
            if (ids == null) return;

            int n = 0;
            DimEditService.Run((tr, db) =>
            {
                foreach (ObjectId id in ids)
                {
                    var dim = (Dimension)tr.GetObject(id, OpenMode.ForRead);
                    if (string.IsNullOrEmpty(dim.DimensionText) || dim.DimensionText == "<>") continue;
                    DimEditService.OpenForWrite(tr, id).DimensionText = "";
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已恢复 {n} 个尺寸");
        }

        /// <summary>DD0：按取整步长显示（替代文字），或移动第二脚点使实际长度取整</summary>
        public void Round()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            double step = DimSettingsStore.Current.RoundStep;

            string mode = CadSelectionHelper.GetKeyword(ed,
                $"\n取整到 {step:0.##} 的倍数 [替代文字(T)/移动脚点(M)] <替代文字>: ", "T M", "T");
            if (mode == null) return;
            ObjectId[] ids = DimPicker.SelectDimensions(ed, "\n选择要取整的线性尺寸: ");
            if (ids == null) return;

            int n = 0, skipped = 0;
            DimEditService.Run((tr, db) =>
            {
                foreach (ObjectId id in ids)
                {
                    var dim = (Dimension)tr.GetObject(id, OpenMode.ForRead);
                    if (!DimEditService.TryGetLinear(dim, out _)) { skipped++; continue; }

                    Dimension w = DimEditService.OpenForWrite(tr, id);
                    DimEditService.TryGetLinear(w, out LinearInfo info);
                    double measured = info.T2;
                    double rounded = Math.Round(measured / step, MidpointRounding.AwayFromZero) * step;

                    if (mode == "M")
                    {
                        if (Math.Abs(rounded - measured) < 1e-9 || rounded <= 0) continue;
                        info.SetFeet(info.X1, info.X2 + info.Axis * (rounded - measured));
                    }
                    else
                    {
                        double lfac = w.Dimlfac == 0 ? 1 : Math.Abs(w.Dimlfac);
                        w.DimensionText = Math.Abs(rounded - measured) < 1e-9 ? "" : DimEditService.FormatValue(w, rounded * lfac);
                    }
                    n++;
                }
            });
            ed.WriteMessage($"\n[标注] 已取整 {n} 个尺寸" + (skipped > 0 ? $"，{skipped} 个不是线性尺寸，未处理" : ""));
        }
    }
}
