using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>按比例建 / 更新“筑梦-1-N”标注样式和“筑梦标注”文字样式</summary>
    public static class DimStyleService
    {
        public const string StylePrefix = "筑梦-1-";
        public const string TextStyleName = "筑梦标注";

        private static readonly Regex StyleNamePattern = new Regex(
            @"^筑梦-1-(?<n>\d+(?:\.\d+)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string StyleName(double scale)
        {
            scale = DrawingScaleService.Normalize(scale);
            string n = scale == Math.Floor(scale)
                ? ((int)scale).ToString(CultureInfo.InvariantCulture)
                : scale.ToString("0.##", CultureInfo.InvariantCulture);
            return StylePrefix + n;
        }

        public static bool TryParseScale(string styleName, out double scale)
        {
            scale = 0;
            if (string.IsNullOrEmpty(styleName)) return false;
            Match m = StyleNamePattern.Match(styleName);
            if (!m.Success) return false;
            return double.TryParse(m.Groups["n"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out scale)
                   && scale >= 0.01;
        }

        public static bool IsZhuMengStyle(string name) =>
            !string.IsNullOrEmpty(name) && name.StartsWith(StylePrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>确保样式存在且参数与设置一致，返回样式 Id</summary>
        public static ObjectId Ensure(Transaction tr, Database db, DimSettings settings, double scale)
        {
            scale = DrawingScaleService.Normalize(scale);
            string name = StyleName(scale);
            ObjectId textStyleId = EnsureTextStyle(tr, db, settings);

            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            DimStyleTableRecord style;
            if (dst.Has(name))
            {
                style = (DimStyleTableRecord)tr.GetObject(dst[name], OpenMode.ForWrite);
            }
            else
            {
                style = new DimStyleTableRecord { Name = name };
                dst.UpgradeOpen();
                dst.Add(style);
                tr.AddNewlyCreatedDBObject(style, true);
            }

            ApplyParams(tr, db, style, settings, scale, textStyleId);
            return style.ObjectId;
        }

        public static void SetCurrent(Transaction tr, Database db, ObjectId styleId)
        {
            if (styleId.IsNull || styleId.IsErased) return;
            var style = (DimStyleTableRecord)tr.GetObject(styleId, OpenMode.ForRead);
            db.Dimstyle = styleId;
            db.SetDimstyleData(style);
            ApplyFixedExtLineVars(DimSettingsStore.Current);
        }

        private static void ApplyFixedExtLineVars(DimSettings settings)
        {
            try
            {
                AcApp.SetSystemVariable("DIMFXLON", settings.FixedExtLine ? 1 : 0);
                if (settings.FixedExtLine) AcApp.SetSystemVariable("DIMFXL", settings.FixedExtLineLength);
            }
            catch (Exception)
            {
            }
        }

        public static void SyncAll(Transaction tr, Database db, DimSettings settings)
        {
            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            ObjectId textStyleId = EnsureTextStyle(tr, db, settings);
            foreach (ObjectId id in dst)
            {
                var style = (DimStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!IsZhuMengStyle(style.Name) || !TryParseScale(style.Name, out double scale)) continue;
                style.UpgradeOpen();
                ApplyParams(tr, db, style, settings, scale, textStyleId);
            }
        }

        public static int CountZhuMengDimensions(Database db)
        {
            int n = 0;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId btrId in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsFromExternalReference || btr.IsDependent) continue;
                    foreach (ObjectId id in btr)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Dimension dim)) continue;
                        if (IsZhuMengStyle(StyleNameOf(tr, dim))) n++;
                    }
                }
                tr.Commit();
            }
            return n;
        }

        public static int RetargetZhuMengDimensions(Transaction tr, Database db, ObjectId newStyleId)
        {
            int n = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;
                foreach (ObjectId id in btr)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Dimension dim)) continue;
                    if (!IsZhuMengStyle(StyleNameOf(tr, dim))) continue;
                    if (dim.DimensionStyle == newStyleId) continue;
                    dim = (Dimension)tr.GetObject(id, OpenMode.ForWrite, false, true);
                    dim.DimensionStyle = newStyleId;
                    n++;
                }
            }
            return n;
        }

        /// <summary>点选一个标注，读取其样式名和比例（筑梦样式或 DIMSCALE）</summary>
        public static bool TryReadFromDimension(Editor ed, Database db, out double scale, out string styleName)
        {
            scale = 0;
            styleName = null;
            var opt = new PromptEntityOptions("\n选择要读取比例的标注: ");
            opt.SetRejectMessage("\n请选择尺寸标注。");
            opt.AddAllowedClass(typeof(Dimension), false);
            PromptEntityResult res = ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return false; }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var dim = (Dimension)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                styleName = StyleNameOf(tr, dim);
                ObjectId styleId = dim.DimensionStyle;
                if (TryParseScale(styleName, out scale))
                {
                    if (!styleId.IsNull) SetCurrent(tr, db, styleId);
                    tr.Commit();
                    return true;
                }

                var style = (DimStyleTableRecord)tr.GetObject(styleId, OpenMode.ForRead);
                scale = DrawingScaleService.Normalize(style.Dimscale <= 0 ? 1.0 : style.Dimscale);
                styleName = style.Name;
                SetCurrent(tr, db, styleId);
                tr.Commit();
                return true;
            }
        }

        private static string StyleNameOf(Transaction tr, Dimension dim)
        {
            if (dim.DimensionStyle.IsNull) return "";
            var style = (DimStyleTableRecord)tr.GetObject(dim.DimensionStyle, OpenMode.ForRead);
            return style.Name;
        }

        private static ObjectId EnsureTextStyle(Transaction tr, Database db, DimSettings settings)
        {
            var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            TextStyleTableRecord ts;
            if (tst.Has(TextStyleName))
            {
                ts = (TextStyleTableRecord)tr.GetObject(tst[TextStyleName], OpenMode.ForWrite);
            }
            else
            {
                ts = new TextStyleTableRecord { Name = TextStyleName };
                tst.UpgradeOpen();
                tst.Add(ts);
                tr.AddNewlyCreatedDBObject(ts, true);
            }

            string font = string.IsNullOrWhiteSpace(settings.FontFile) ? DimSettings.DefaultFont : settings.FontFile;
            string big = settings.BigFontFile ?? "";
            if (!string.Equals(ts.FileName, font, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(ts.BigFontFileName ?? "", big, StringComparison.OrdinalIgnoreCase) ||
                ts.TextSize != 0)
            {
                try
                {
                    ts.FileName = font;
                    ts.BigFontFileName = big;
                }
                catch (Exception)
                {
                    // 字体文件不存在时保留原值，避免命令失败
                }
                ts.TextSize = 0;
            }
            return ts.ObjectId;
        }

        private static void ApplyParams(Transaction tr, Database db, DimStyleTableRecord style,
                                        DimSettings settings, double scale, ObjectId textStyleId)
        {
            style.Dimscale = scale;
            style.Dimtxt = settings.TextHeight;
            style.Dimgap = settings.TextGap;
            style.Dimasz = settings.ArrowSize;
            style.Dimexe = settings.ExtLineExtend;
            style.Dimexo = settings.ExtLineOffset;
            style.Dimdle = settings.DimLineExtend;
            style.Dimdli = settings.BaselineSpacing;
            style.Dimdec = settings.Precision;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimdsep = '.';
            style.Dimzin = 8; // 消除后续零
            style.Annotative = AnnotativeStates.False;
            style.Dimtxsty = textStyleId;

            Color byLayer = Color.FromColorIndex(ColorMethod.ByLayer, 256);
            style.Dimclrd = byLayer;
            style.Dimclre = byLayer;
            style.Dimclrt = byLayer;
            style.Dimlwd = LineWeight.ByLayer;
            style.Dimlwe = LineWeight.ByLayer;

            ObjectId arrow1 = ResolveArrow(tr, db, settings.ArrowName);
            ObjectId arrow2 = ResolveArrow(tr, db, settings.Arrow2Name);
            style.Dimsah = arrow1 != arrow2;
            style.Dimblk = arrow1;
            style.Dimblk1 = arrow1;
            style.Dimblk2 = arrow2;
            style.Dimldrblk = ResolveArrow(tr, db, settings.LeaderArrowName);
        }

        private static readonly HashSet<string> WarnedMissingArrows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>箭头名 → 块 Id；Null 表示实心闭合。图中没有的自定义块退回默认箭头</summary>
        private static ObjectId ResolveArrow(Transaction tr, Database db, string arrowName)
        {
            if (DimArrows.IsClosedFilled(arrowName)) return ObjectId.Null;
            arrowName = arrowName.Trim();

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(arrowName)) return bt[arrowName];
            if (DimArrows.IsBuiltIn(arrowName)) return EnsureArrowBlock(tr, db, arrowName);

            if (WarnedMissingArrows.Add(arrowName))
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    $"\n[标注] 图中没有箭头块“{arrowName}”，暂用{DimArrows.ToDisplay(DimSettings.DefaultArrow)}。");
            return EnsureArrowBlock(tr, db, DimSettings.DefaultArrow);
        }

        /// <summary>确保内置箭头块存在；通过临时设置 DIMBLK 让 AutoCAD 生成</summary>
        private static ObjectId EnsureArrowBlock(Transaction tr, Database db, string arrowName)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(arrowName)) return bt[arrowName];

            object old = null;
            try
            {
                old = AcApp.GetSystemVariable("DIMBLK");
                AcApp.SetSystemVariable("DIMBLK", arrowName);
            }
            catch (Exception)
            {
                return ObjectId.Null;
            }
            finally
            {
                try
                {
                    if (old != null) AcApp.SetSystemVariable("DIMBLK", old);
                }
                catch (Exception) { }
            }

            if (bt.Has(arrowName)) return bt[arrowName];
            return ObjectId.Null;
        }
    }
}
