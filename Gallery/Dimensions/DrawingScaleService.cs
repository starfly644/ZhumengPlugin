using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>标注比例：只读写 dim.json，不改图库的缩放设置</summary>
    public static class DrawingScaleService
    {
        /// <summary>当前有效比例（模型单位 / 纸面单位），至少为 0.01</summary>
        public static double GetScale(Database db)
        {
            DimSettings settings = DimSettingsStore.Current;
            double scale = settings.FollowAnnotation ? FromAnnotation(db) : settings.ManualScale;
            return Normalize(scale);
        }

        public static double FromAnnotation(Database db)
        {
            if (db == null) return 1.0;
            try
            {
                AnnotationScale anno = db.Cannoscale;
                if (anno != null && anno.PaperUnits > 0)
                    return anno.DrawingUnits / anno.PaperUnits;
            }
            catch (Exception)
            {
            }
            return 1.0;
        }

        public static double Normalize(double scale)
        {
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale < 0.01) return 0.01;
            return Math.Round(scale, 2);
        }

        public static string Format(double scale)
        {
            scale = Normalize(scale);
            string n = scale == Math.Floor(scale) ? ((int)scale).ToString() : scale.ToString("0.##");
            return "1:" + n;
        }

        public static void SetManual(double scale)
        {
            scale = Normalize(scale);
            DimSettings settings = DimSettingsStore.Current.Clone();
            settings.FollowAnnotation = false;
            settings.ManualScale = scale;
            DimSettingsStore.Save(settings);
            SyncModelSpaceAnnotation(CadContext.ActiveDocument?.Database, scale);
        }

        public static void SetFollowAnnotation()
        {
            DimSettings settings = DimSettingsStore.Current.Clone();
            settings.FollowAnnotation = true;
            DimSettingsStore.Save(settings);
        }

        public static bool IsFollowAnnotation() => DimSettingsStore.Current.FollowAnnotation;

        /// <summary>模型空间时把当前注释比例改成指定比例；图纸空间不改</summary>
        public static void SyncModelSpaceAnnotation(Database db, double scale)
        {
            if (db == null || !db.TileMode) return;
            scale = Normalize(scale);
            string name = Format(scale);
            try
            {
                CadContext.RunLocked(_ =>
                {
                    ObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
                    AnnotationScale match = null;
                    foreach (ObjectContext ctx in scales)
                    {
                        if (ctx is AnnotationScale anno &&
                            string.Equals(anno.Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            match = anno;
                            break;
                        }
                    }
                    if (match == null)
                    {
                        match = new AnnotationScale { Name = name, PaperUnits = 1.0, DrawingUnits = scale };
                        scales.AddContext(match);
                    }
                    db.Cannoscale = match;
                });
            }
            catch (Exception)
            {
            }
        }

        /// <summary>SD：设定图纸比例并切换标注样式；可选更新本图已有筑梦标注</summary>
        public static void PromptAndApply()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            double current = GetScale(db);
            string mode = IsFollowAnnotation() ? "跟随注释比例" : "手动";
            var opt = new PromptStringOptions(
                $"\n设定图纸比例 <{Format(current)}，{mode}> [跟随注释比例(A)/从标注读取(D)]: ")
            {
                AllowSpaces = false,
            };
            PromptResult res = ed.GetString(opt);
            if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return; }

            string input = (res.StringResult ?? "").Trim();
            if (input.Length == 0)
            {
                ApplyStyle(doc, current, askUpdate: false);
                ed.WriteMessage($"\n[标注] 当前比例 {Format(current)}，样式已就绪");
                return;
            }

            if (string.Equals(input, "A", StringComparison.OrdinalIgnoreCase))
            {
                SetFollowAnnotation();
                double scale = GetScale(db);
                ApplyStyle(doc, scale, askUpdate: true);
                ed.WriteMessage($"\n[标注] 已跟随注释比例 {Format(scale)}");
                return;
            }

            if (string.Equals(input, "D", StringComparison.OrdinalIgnoreCase))
            {
                if (!DimStyleService.TryReadFromDimension(ed, db, out double scale, out string styleName))
                    return;
                SetManual(scale);
                ApplyStyle(doc, scale, askUpdate: true);
                ed.WriteMessage($"\n[标注] 已从样式“{styleName}”读取比例 {Format(scale)}");
                return;
            }

            if (input.StartsWith("1:", StringComparison.OrdinalIgnoreCase))
                input = input.Substring(2);
            if (!double.TryParse(input, out double value) || value < 0.01)
            {
                ed.WriteMessage("\n比例无效，请输入如 100 或 1:100，或 A / D。");
                return;
            }

            SetManual(value);
            ApplyStyle(doc, Normalize(value), askUpdate: true);
            ed.WriteMessage($"\n[标注] 图纸比例已设为 {Format(value)}");
        }

        /// <summary>确保样式存在并置为当前；askUpdate 时询问是否更新本图已有筑梦标注</summary>
        public static void ApplyStyle(Document doc, double scale, bool askUpdate)
        {
            if (doc == null) return;
            DimSettings settings = DimSettingsStore.Current;
            if (!settings.ForceZhuMengStyle) return;

            ObjectId styleId = ObjectId.Null;
            CadContext.RunLocked(d =>
            {
                using (Transaction tr = d.Database.TransactionManager.StartTransaction())
                {
                    styleId = DimStyleService.Ensure(tr, d.Database, settings, scale);
                    DimStyleService.SetCurrent(tr, d.Database, styleId);
                    tr.Commit();
                }
            });

            if (!askUpdate || styleId.IsNull) return;
            int count = DimStyleService.CountZhuMengDimensions(doc.Database);
            if (count == 0) return;
            if (!DialogHelper.Confirm($"是否将本图中 {count} 个筑梦标注更新为当前比例样式（{DimStyleService.StyleName(scale)}）？"))
                return;

            int n = 0;
            CadContext.RunLocked(d =>
            {
                using (Transaction tr = d.Database.TransactionManager.StartTransaction())
                {
                    n = DimStyleService.RetargetZhuMengDimensions(tr, d.Database, styleId);
                    tr.Commit();
                }
            });
            doc.Editor.WriteMessage($"\n[标注] 已更新 {n} 个标注");
        }
    }
}
