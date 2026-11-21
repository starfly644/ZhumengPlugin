using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Data
{
    /// <summary>内置图层标准：建筑构件模板乘以 EXST / DEM / NEW 三种状态，另加 LAY（图纸图框）的图层</summary>
    public static class DefaultLayerStandard
    {
        private static readonly string[] LtNtLnNn = { "LT", "NT", "LN", "NN" };
        private static readonly string[] Positions = { "FLOOR", "WALL", "CEILING" };

        /// <summary>不带后缀的轮廓层 + 填充层</summary>
        private static readonly string[] OutlineAndFill = { null, "TC" };

        /// <summary>套用构件模板的状态；LAY（图纸图框）不是建筑构件，不生成这些图层</summary>
        private static readonly string[] BuildingStatuses = { "EXST", "DEM", "NEW" };

        private class Template
        {
            public string Group;
            public string Component;
            public string[] Suffixes;

            public Template(string group, string component, params string[] suffixes)
            {
                Group = group;
                Component = component;
                Suffixes = suffixes;
            }
        }

        private static IEnumerable<Template> Templates()
        {
            yield return new Template("WT", "结构墙体", OutlineAndFill);
            yield return new Template("WT", "填充墙体", OutlineAndFill);
            yield return new Template("DO", "完成面");
            yield return new Template("DO", "门");
            yield return new Template("DO", "窗");
            yield return new Template("DO", "护栏");
            yield return new Template("DO", "烟道");
            yield return new Template("GA", "燃气立管");
            yield return new Template("GA", "燃气横管");
            yield return new Template("BA", "卫浴", LtNtLnNn);
            yield return new Template("BA", "淋浴房");
            yield return new Template("FF", "固定家具", LtNtLnNn);
            yield return new Template("FF", "活动家具", LtNtLnNn);
            yield return new Template("DE", "绿植");
            yield return new Template("DE", "电器", "NT", "LN", "NN");
            yield return new Template("DE", "软装");
            yield return new Template("PS", "排水立管");
            yield return new Template("PS", "排水横管");
            yield return new Template("PS", "排水点位", "FLOOR", "WALL");
            yield return new Template("JS", "给水立管");
            yield return new Template("JS", "给水横管");
            yield return new Template("JS", "给水点位", Positions);
            yield return new Template("XT", "弱电箱");
            yield return new Template("XT", "强电箱");
            yield return new Template("EL", "动力点位", Positions);
            yield return new Template("EL", "动力布置");
            yield return new Template("IT", "弱电点位", Positions);
            yield return new Template("IT", "弱电布置");
            yield return new Template("LM", "照明布置");
            yield return new Template("LM", "灯具", Positions);
            yield return new Template("LM", "开关", Positions);
            yield return new Template("AC", "空调布置");
            yield return new Template("AC", "空调内机", Positions);
            yield return new Template("AC", "空调外机");
            yield return new Template("AC", "空调排水");
        }

        private const string DrawingStatus = "LAY";

        /// <summary>各张图纸的名称：BZ（标注）、WZ（文字）各一层，TK（图框）里是对应的“图例”</summary>
        private static readonly string[] SheetNames =
        {
            "原始结构图", "平面布置图", "间隔索引图", "拆除平面图", "砌筑平面图", "地面布置图", "顶面布置图",
            "灯具点位图", "照明布置图", "动力布置图", "弱电布置图", "给水布置图", "排水布置图", "暖通布置图",
            "应急照明布置图", "背景音乐布置图", "消火栓布置图", "喷淋布置图",
        };

        private static IEnumerable<Template> DrawingTemplates()
        {
            yield return new Template("TK", "图框");
            yield return new Template("TK", "绘图区域");
            yield return new Template("TK", "图纸标题");
            foreach (string sheet in SheetNames) yield return new Template("TK", sheet + "例");

            yield return new Template("BZ", "外框");
            foreach (string sheet in SheetNames) yield return new Template("BZ", sheet);

            yield return new Template("WZ", "外框");
            foreach (string sheet in SheetNames) yield return new Template("WZ", sheet);

            yield return new Template("NO", "不打印");
        }

        /// <summary>NEW（新建布置）与 LAY（图纸图框）状态下各分组的颜色</summary>
        private static readonly Dictionary<string, short> GroupColors = new Dictionary<string, short>
        {
            { "WT", 7 }, { "DO", 4 }, { "GA", 6 }, { "BA", 5 }, { "FF", 3 }, { "DE", 82 }, { "PS", 140 },
            { "JS", 150 }, { "XT", 30 }, { "EL", 210 }, { "IT", 170 }, { "LM", 2 }, { "AC", 130 },
            { "TK", 7 }, { "BZ", 3 }, { "WZ", 2 }, { "NO", 253 },
        };

        /// <summary>填充层（TC 后缀）在所有状态下统一使用的颜色</summary>
        private const short FillColor = 251;

        /// <summary>只用于界定范围或辅助绘图、不应打印出来的图层</summary>
        private static readonly HashSet<string> NonPlotLayers = new HashSet<string> { "LAY-TK-绘图区域", "LAY-NO-不打印" };

        public static LayerStandard Create()
        {
            var std = new LayerStandard
            {
                Statuses = new List<CodeItem>
                {
                    new CodeItem { Code = "EXST", Name = "现状", Description = "原始现状" },
                    new CodeItem { Code = "DEM", Name = "拆除", Description = "拆除部分" },
                    new CodeItem { Code = "NEW", Name = "新建布置", Description = "新建 / 布置部分" },
                    new CodeItem { Code = "LAY", Name = "图纸图框", Description = "图纸及图框部分" },
                },
                Groups = new List<CodeItem>
                {
                    new CodeItem { Code = "WT", Name = "墙体" },
                    new CodeItem { Code = "DO", Name = "门窗洞口" },
                    new CodeItem { Code = "GA", Name = "燃气" },
                    new CodeItem { Code = "BA", Name = "卫浴" },
                    new CodeItem { Code = "FF", Name = "家具" },
                    new CodeItem { Code = "DE", Name = "装饰" },
                    new CodeItem { Code = "PS", Name = "排水" },
                    new CodeItem { Code = "JS", Name = "给水" },
                    new CodeItem { Code = "XT", Name = "箱体" },
                    new CodeItem { Code = "EL", Name = "动力" },
                    new CodeItem { Code = "IT", Name = "弱电" },
                    new CodeItem { Code = "LM", Name = "照明" },
                    new CodeItem { Code = "AC", Name = "空调" },
                    new CodeItem { Code = "TK", Name = "图框" },
                    new CodeItem { Code = "BZ", Name = "标注" },
                    new CodeItem { Code = "WZ", Name = "文字" },
                    new CodeItem { Code = "NO", Name = "不打印" },
                },
                Suffixes = new List<CodeItem>
                {
                    new CodeItem { Code = "LT", Name = "落地到顶" },
                    new CodeItem { Code = "NT", Name = "不落地到顶" },
                    new CodeItem { Code = "LN", Name = "落地不到顶" },
                    new CodeItem { Code = "NN", Name = "不落地不到顶" },
                    new CodeItem { Code = "FLOOR", Name = "地面" },
                    new CodeItem { Code = "WALL", Name = "墙面" },
                    new CodeItem { Code = "CEILING", Name = "顶面" },
                    new CodeItem { Code = "TC", Name = "填充" },
                },
            };

            foreach (CodeItem status in std.Statuses.Where(s => BuildingStatuses.Contains(s.Code)))
                AddLayers(std, status.Code, Templates());
            AddLayers(std, DrawingStatus, DrawingTemplates());
            return std;
        }

        private static void AddLayers(LayerStandard std, string status, IEnumerable<Template> templates)
        {
            foreach (Template t in templates)
            {
                IEnumerable<string> suffixes = t.Suffixes.Length == 0 ? new string[] { null } : t.Suffixes;
                foreach (string suffix in suffixes)
                {
                    var parts = new LayerNameParts { Status = status, Group = t.Group, Component = t.Component, Suffix = suffix };
                    std.Layers.Add(CreateSpec(std, parts));
                }
            }
        }

        private static LayerSpec CreateSpec(LayerStandard std, LayerNameParts p)
        {
            var spec = new LayerSpec { Name = p.Compose() };
            switch (p.Status)
            {
                case "EXST":
                    spec.ColorIndex = 8;
                    break;
                case "DEM":
                    spec.ColorIndex = 1;
                    spec.Linetype = "DASHED";
                    break;
                default:
                    spec.ColorIndex = GroupColors.TryGetValue(p.Group, out short c) ? c : (short)7;
                    break;
            }
            if (p.Suffix == "TC") spec.ColorIndex = FillColor;
            if (NonPlotLayers.Contains(spec.Name)) spec.Plottable = false;

            string suffixText = null;
            if (p.Suffix != null)
            {
                CodeItem s = std.FindSuffix(p.Suffix);
                suffixText = string.IsNullOrWhiteSpace(s?.Name) ? p.Suffix : s.Name;
            }
            spec.Description = std.FindStatus(p.Status)?.Name + " / " + p.Component +
                               (suffixText == null ? "" : $"（{suffixText}）");
            return spec;
        }

        /// <summary>EXST / DEM / NEW 每个状态下的标准图层数</summary>
        public static int LayersPerStatus => Templates().Sum(t => t.Suffixes.Length == 0 ? 1 : t.Suffixes.Length);

        /// <summary>LAY（图纸图框）的标准图层数</summary>
        public static int DrawingLayerCount => DrawingTemplates().Count();
    }
}
