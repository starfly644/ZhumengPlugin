using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.LayerManager;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Cad
{
    /// <summary>
    /// 把面板中选中的分类写成图纸的图层过滤器并置为当前，AutoCAD 功能区 / 工具栏的图层下拉列表随之只列出这些图层。
    /// 图纸中只保留一个由本插件管理的过滤器（FilterName），用户自己的过滤器不动。
    /// </summary>
    public static class LayerFilterSync
    {
        public const string FilterName = "筑梦图层分类";

        private const string WildcardChars = "#@.*?~[]-,`";

        /// <summary>按图层名通配符过滤，之后新建的匹配图层会自动进入过滤器</summary>
        public static void ApplyByName(string pattern) =>
            Apply(() => new LayerFilter { Name = FilterName, FilterExpression = $"NAME==\"{pattern}\"" });

        /// <summary>按固定的图层集合过滤（组过滤器）</summary>
        public static void ApplyByIds(IEnumerable<ObjectId> ids) =>
            Apply(() =>
            {
                var group = new LayerGroup { Name = FilterName };
                foreach (ObjectId id in ids) group.LayerIds.Add(id);
                return group;
            });

        /// <summary>删除本插件的过滤器；它是当前过滤器时恢复为“全部”</summary>
        public static void Clear() => Apply(null);

        /// <summary>转义图层名中的通配符，使其按字面匹配</summary>
        public static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (WildcardChars.IndexOf(c) >= 0) sb.Append('`');
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static void Apply(Func<LayerFilter> create)
        {
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                LayerFilterTree tree = db.LayerFilters;
                LayerFilterCollection filters = tree.Root.NestedFilters;

                LayerFilter old = null;
                for (int i = 0; i < filters.Count; i++)
                {
                    if (string.Equals(filters[i].Name, FilterName, StringComparison.OrdinalIgnoreCase))
                    {
                        old = filters[i];
                        break;
                    }
                }
                if (old == null && create == null) return;

                LayerFilter current = tree.Current;
                if (current == null || string.Equals(current.Name, FilterName, StringComparison.OrdinalIgnoreCase))
                    current = tree.Root;
                if (old != null) filters.Remove(old);

                if (create != null)
                {
                    current = create();
                    filters.Add(current);
                }
                db.LayerFilters = new LayerFilterTree(tree.Root, current);
            });
        }
    }
}
