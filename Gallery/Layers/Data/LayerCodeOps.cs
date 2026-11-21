using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Data
{
    public enum CodeKind
    {
        Status,
        Group,
        Suffix,
    }

    /// <summary>编码字典修改后同步图层名：改编码、删编码、以现有状态为模板新增状态</summary>
    public static class LayerCodeOps
    {
        private static string Get(LayerNameParts p, CodeKind kind)
        {
            switch (kind)
            {
                case CodeKind.Status: return p.Status;
                case CodeKind.Group: return p.Group;
                default: return p.Suffix;
            }
        }

        private static void Set(LayerNameParts p, CodeKind kind, string value)
        {
            switch (kind)
            {
                case CodeKind.Status: p.Status = value; break;
                case CodeKind.Group: p.Group = value; break;
                default: p.Suffix = value; break;
            }
        }

        public static bool Uses(string layerName, CodeKind kind, string code) =>
            LayerNameParts.TryParse(layerName, out LayerNameParts p) && Get(p, kind) != null &&
            LayerNameParts.SameText(Get(p, kind), code);

        /// <summary>
        /// 按 旧编码→新编码 同时替换（支持两个编码互换），直接修改 layers 中的 Name，返回 旧图层名→新图层名。
        /// </summary>
        public static Dictionary<string, string> RenameCodes(IEnumerable<LayerSpec> layers, CodeKind kind, IDictionary<string, string> codeMap)
        {
            var map = new Dictionary<string, string>(codeMap, StringComparer.OrdinalIgnoreCase);
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (map.Count == 0) return renamed;

            foreach (LayerSpec l in layers)
            {
                if (!LayerNameParts.TryParse(l.Name, out LayerNameParts p)) continue;
                string code = Get(p, kind);
                if (code == null || !map.TryGetValue(code, out string newCode)) continue;

                Set(p, kind, newCode);
                string newName = p.Compose();
                if (newName == l.Name) continue;
                renamed[l.Name] = newName;
                l.Name = newName;
            }
            return renamed;
        }

        /// <summary>把 next 接在 earlier 后面：A→B 再 B→C 合并为 A→C</summary>
        public static Dictionary<string, string> Compose(IDictionary<string, string> earlier, IDictionary<string, string> next)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in earlier)
                result[kv.Key] = next.TryGetValue(kv.Value, out string later) ? later : kv.Value;
            foreach (KeyValuePair<string, string> kv in next)
                if (!earlier.Values.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) result[kv.Key] = kv.Value;
            foreach (string same in result.Where(kv => string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
                result.Remove(same);
            return result;
        }

        /// <summary>
        /// 以 fromStatus 下的图层为模板，生成 toStatus 的同名构件图层（属性相同；说明里的状态名一并替换）。
        /// 已存在的名称跳过。
        /// </summary>
        public static List<LayerSpec> CopyStatus(IEnumerable<LayerSpec> layers, string fromStatus, string toStatus, string fromName, string toName)
        {
            List<LayerSpec> all = layers.ToList();
            var existing = new HashSet<string>(all.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
            var result = new List<LayerSpec>();
            foreach (LayerSpec l in all)
            {
                if (!LayerNameParts.TryParse(l.Name, out LayerNameParts p) || !LayerNameParts.SameText(p.Status, fromStatus)) continue;
                string name = p.WithStatus(toStatus);
                if (!existing.Add(name)) continue;

                LayerSpec copy = l.Clone();
                copy.Name = name;
                if (!string.IsNullOrEmpty(fromName) && !string.IsNullOrEmpty(copy.Description) &&
                    copy.Description.StartsWith(fromName, StringComparison.Ordinal))
                    copy.Description = (string.IsNullOrEmpty(toName) ? toStatus : toName) + copy.Description.Substring(fromName.Length);
                result.Add(copy);
            }
            return result;
        }
    }
}
