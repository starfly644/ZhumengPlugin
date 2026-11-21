using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Data
{
    /// <summary>编码字典项：状态前缀 / 分组编码 / 特征后缀</summary>
    [DataContract]
    public class CodeItem
    {
        [DataMember(Order = 1)] public string Code { get; set; }
        [DataMember(Order = 2)] public string Name { get; set; }
        [DataMember(Order = 3)] public string Description { get; set; }

        public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Code : $"{Code}  {Name}";

        public CodeItem Clone() => (CodeItem)MemberwiseClone();
    }

    /// <summary>
    /// 一个标准图层的属性。LineWeight 与 AutoCAD 的 LineWeight 枚举数值一致（百分之一毫米，-3 为默认，-2 为随块，-1 为随层）；
    /// Transparency 为 0~90 的百分比。
    /// </summary>
    [DataContract]
    public class LayerSpec
    {
        public const int DefaultLineWeight = -3;

        [DataMember(Order = 1)] public string Name { get; set; }
        [DataMember(Order = 2)] public short ColorIndex { get; set; } = 7;
        [DataMember(Order = 3)] public string Linetype { get; set; } = "Continuous";
        [DataMember(Order = 4)] public int LineWeight { get; set; } = DefaultLineWeight;
        [DataMember(Order = 5)] public int Transparency { get; set; }
        [DataMember(Order = 6)] public bool Plottable { get; set; } = true;
        [DataMember(Order = 7)] public bool VpFreeze { get; set; }
        [DataMember(Order = 8)] public string Description { get; set; }

        public LayerSpec Clone() => (LayerSpec)MemberwiseClone();

        /// <summary>只复制属性（不含名称和说明）</summary>
        public void CopyPropertiesFrom(LayerSpec other)
        {
            ColorIndex = other.ColorIndex;
            Linetype = other.Linetype;
            LineWeight = other.LineWeight;
            Transparency = other.Transparency;
            Plottable = other.Plottable;
            VpFreeze = other.VpFreeze;
        }

        public static string LineWeightText(int lw)
        {
            switch (lw)
            {
                case -3: return "默认";
                case -2: return "随块";
                case -1: return "随层";
                default: return (lw / 100.0).ToString("0.00") + " mm";
            }
        }
    }

    public enum LayerCheckResult
    {
        /// <summary>在标准中</summary>
        Ok,
        /// <summary>AutoCAD 系统图层（0、Defpoints），不做检查</summary>
        System,
        /// <summary>不符合四段式命名</summary>
        BadName,
        /// <summary>四段式但状态 / 分组 / 后缀编码不在字典中</summary>
        UnknownCode,
        /// <summary>编码合法，但图层不在标准清单里</summary>
        NotInStandard,
    }

    [DataContract]
    public class LayerStandard
    {
        [DataMember(Order = 1)] public List<CodeItem> Statuses { get; set; } = new List<CodeItem>();
        [DataMember(Order = 2)] public List<CodeItem> Groups { get; set; } = new List<CodeItem>();
        [DataMember(Order = 3)] public List<CodeItem> Suffixes { get; set; } = new List<CodeItem>();
        [DataMember(Order = 4)] public List<LayerSpec> Layers { get; set; } = new List<LayerSpec>();

        private Dictionary<string, LayerSpec> _byName;

        public LayerStandard Clone() => new LayerStandard
        {
            Statuses = Statuses.Select(c => c.Clone()).ToList(),
            Groups = Groups.Select(c => c.Clone()).ToList(),
            Suffixes = Suffixes.Select(c => c.Clone()).ToList(),
            Layers = Layers.Select(l => l.Clone()).ToList(),
        };

        /// <summary>修改 Layers 后调用，重建名称索引</summary>
        public void Invalidate() => _byName = null;

        public LayerSpec Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_byName == null)
            {
                _byName = new Dictionary<string, LayerSpec>(StringComparer.OrdinalIgnoreCase);
                foreach (LayerSpec l in Layers.Where(l => !string.IsNullOrWhiteSpace(l.Name)))
                    _byName[l.Name] = l;
            }
            return _byName.TryGetValue(name, out LayerSpec spec) ? spec : null;
        }

        public CodeItem FindStatus(string code) => Statuses.FirstOrDefault(c => LayerNameParts.SameText(c.Code, code));
        public CodeItem FindGroup(string code) => Groups.FirstOrDefault(c => LayerNameParts.SameText(c.Code, code));
        public CodeItem FindSuffix(string code) => Suffixes.FirstOrDefault(c => LayerNameParts.SameText(c.Code, code));

        public static bool IsSystemLayer(string name) =>
            name == "0" || string.Equals(name, "Defpoints", StringComparison.OrdinalIgnoreCase);

        public LayerCheckResult Check(string name)
        {
            if (IsSystemLayer(name)) return LayerCheckResult.System;
            if (Find(name) != null) return LayerCheckResult.Ok;
            if (!LayerNameParts.TryParse(name, out LayerNameParts p)) return LayerCheckResult.BadName;
            if (FindStatus(p.Status) == null || FindGroup(p.Group) == null ||
                (p.Suffix != null && FindSuffix(p.Suffix) == null))
                return LayerCheckResult.UnknownCode;
            return LayerCheckResult.NotInStandard;
        }

        public static string CheckText(LayerCheckResult r)
        {
            switch (r)
            {
                case LayerCheckResult.Ok: return "符合标准";
                case LayerCheckResult.System: return "系统图层，不做检查";
                case LayerCheckResult.BadName: return "命名不符合【状态】-【分组】-【构件】-【后缀】格式";
                case LayerCheckResult.UnknownCode: return "状态 / 分组 / 后缀编码不在编码字典中";
                default: return "不在标准图层清单中";
            }
        }

        /// <summary>列出实际属性与标准不同的项（不比较说明）</summary>
        public static List<string> Diff(LayerSpec standard, LayerSpec actual)
        {
            var diffs = new List<string>();
            if (standard == null || actual == null) return diffs;
            if (standard.ColorIndex != actual.ColorIndex)
                diffs.Add($"颜色 {actual.ColorIndex}（标准 {standard.ColorIndex}）");
            if (!LayerNameParts.SameText(standard.Linetype, actual.Linetype))
                diffs.Add($"线型 {actual.Linetype}（标准 {standard.Linetype}）");
            if (standard.LineWeight != actual.LineWeight)
                diffs.Add($"线宽 {LayerSpec.LineWeightText(actual.LineWeight)}（标准 {LayerSpec.LineWeightText(standard.LineWeight)}）");
            if (standard.Transparency != actual.Transparency)
                diffs.Add($"透明度 {actual.Transparency}（标准 {standard.Transparency}）");
            if (standard.Plottable != actual.Plottable)
                diffs.Add(actual.Plottable ? "可打印（标准不打印）" : "不打印（标准可打印）");
            if (standard.VpFreeze != actual.VpFreeze)
                diffs.Add(actual.VpFreeze ? "新视口冻结（标准不冻结）" : "新视口不冻结（标准冻结）");
            return diffs;
        }

        /// <summary>同一分组在标准中的构件名（去重，保持顺序）</summary>
        public List<string> ComponentsOf(string group) =>
            Layers.Select(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) ? p : null)
                  .Where(p => p != null && LayerNameParts.SameText(p.Group, group))
                  .Select(p => p.Component)
                  .Distinct(StringComparer.OrdinalIgnoreCase)
                  .ToList();

        /// <summary>
        /// 标准清单中该状态下实际用到的分组（按分组字典顺序）。
        /// 该状态在清单里一个图层都没有时返回全部分组，便于新状态先建图层。
        /// </summary>
        public List<CodeItem> GroupsOf(string status)
        {
            var used = new HashSet<string>(
                Layers.Select(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) ? p : null)
                      .Where(p => p != null && LayerNameParts.SameText(p.Status, status))
                      .Select(p => p.Group),
                StringComparer.OrdinalIgnoreCase);
            return used.Count == 0 ? Groups.ToList() : Groups.Where(g => used.Contains(g.Code)).ToList();
        }

        /// <summary>新建非标准图层时的属性参考：同状态同分组的第一个标准图层，其次同分组任意状态</summary>
        public LayerSpec SuggestFor(LayerNameParts parts)
        {
            LayerSpec exact = Find(parts.Compose());
            if (exact != null) return exact;

            List<Tuple<LayerNameParts, LayerSpec>> parsed = Layers
                .Select(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) ? Tuple.Create(p, l) : null)
                .Where(t => t != null && LayerNameParts.SameText(t.Item1.Group, parts.Group))
                .ToList();
            return parsed.FirstOrDefault(t => LayerNameParts.SameText(t.Item1.Status, parts.Status))?.Item2
                   ?? parsed.FirstOrDefault()?.Item2;
        }
    }
}
