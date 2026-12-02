using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>标注箭头名：内置箭头的中文名 ↔ 块名，空串表示实心闭合</summary>
    public static class DimArrows
    {
        public class Option
        {
            public string Name { get; set; }
            public string Display { get; set; }
            public override string ToString() => Display;
        }

        public static readonly IReadOnlyList<Option> BuiltIn = new List<Option>
        {
            new Option { Name = "", Display = "实心闭合" },
            new Option { Name = "_ClosedBlank", Display = "空心闭合" },
            new Option { Name = "_Closed", Display = "闭合" },
            new Option { Name = "_ArchTick", Display = "建筑标记" },
            new Option { Name = "_Oblique", Display = "倾斜" },
            new Option { Name = "_Open", Display = "打开" },
            new Option { Name = "_Open90", Display = "直角" },
            new Option { Name = "_Open30", Display = "30度角" },
            new Option { Name = "_Dot", Display = "点" },
            new Option { Name = "_DotSmall", Display = "小点" },
            new Option { Name = "_DotBlank", Display = "空心点" },
            new Option { Name = "_BoxBlank", Display = "方框" },
            new Option { Name = "_BoxFilled", Display = "实心方框" },
            new Option { Name = "_Integral", Display = "积分" },
            new Option { Name = "_None", Display = "无" },
        };

        public static bool IsClosedFilled(string name) =>
            string.IsNullOrWhiteSpace(name) || name.Trim() == ".";

        public static bool IsBuiltIn(string name) =>
            BuiltIn.Any(o => string.Equals(o.Name, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        public static string ToDisplay(string name)
        {
            name = (name ?? "").Trim();
            Option o = BuiltIn.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            return o?.Display ?? name;
        }

        /// <summary>中文名转块名；不认识的文本按自定义块名原样返回</summary>
        public static string ToName(string text)
        {
            text = (text ?? "").Trim();
            Option o = BuiltIn.FirstOrDefault(x => x.Display == text)
                       ?? BuiltIn.FirstOrDefault(x => string.Equals(x.Name, text, StringComparison.OrdinalIgnoreCase));
            return o?.Name ?? text;
        }

        /// <summary>图纸里各标注样式正在用的自定义箭头块名（如源泉的 YQTICK）</summary>
        public static List<string> CustomBlocksInUse(Database db)
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (db == null) return names.ToList();
            try
            {
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
                    foreach (ObjectId id in dst)
                    {
                        var style = (DimStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        foreach (ObjectId blk in new[] { style.Dimblk, style.Dimblk1, style.Dimblk2, style.Dimldrblk })
                        {
                            if (blk.IsNull || blk.IsErased) continue;
                            string name = ((BlockTableRecord)tr.GetObject(blk, OpenMode.ForRead)).Name;
                            if (!IsBuiltIn(name)) names.Add(name);
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception)
            {
            }
            return names.ToList();
        }
    }
}
