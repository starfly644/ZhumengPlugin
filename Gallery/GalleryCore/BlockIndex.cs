using System;
using System.Collections.Generic;
using System.Linq;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryDb;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    /// <summary>分类树、检索、标签以及图层规则解析</summary>
    public class BlockIndex
    {
        private readonly IGalleryRepository _repo;
        private Dictionary<int, Category> _byId = new Dictionary<int, Category>();

        public IList<Category> Categories { get; private set; } = new List<Category>();

        public BlockIndex(IGalleryRepository repo)
        {
            _repo = repo;
            Reload();
        }

        public void Reload()
        {
            Categories = _repo.GetCategories();
            _byId = Categories.ToDictionary(c => c.Id);
        }

        public Category GetCategory(int id) => _byId.TryGetValue(id, out Category c) ? c : null;

        public IEnumerable<Category> GetRoots() =>
            Categories.Where(c => c.ParentId == null || !_byId.ContainsKey(c.ParentId.Value)).OrderBy(c => c.SortOrder);

        public IEnumerable<Category> GetChildren(int id) =>
            Categories.Where(c => c.ParentId == id).OrderBy(c => c.SortOrder);

        /// <summary>分类自身及全部子孙分类的 Id</summary>
        public List<int> GetDescendantIds(int id)
        {
            var result = new List<int> { id };
            for (int i = 0; i < result.Count; i++)
                result.AddRange(GetChildren(result[i]).Select(c => c.Id));
            return result;
        }

        public Category GetRoot(int categoryId)
        {
            Category c = GetCategory(categoryId);
            for (int guard = 0; c?.ParentId != null && guard < 32; guard++)
            {
                Category parent = GetCategory(c.ParentId.Value);
                if (parent == null) break;
                c = parent;
            }
            return c;
        }

        public string GetPrefix(int categoryId) => GetRoot(categoryId)?.Prefix ?? "";

        /// <summary>例如 "AR-门窗构件 / 窗户"</summary>
        public string GetPath(int categoryId)
        {
            var parts = new List<string>();
            Category c = GetCategory(categoryId);
            for (int guard = 0; c != null && guard < 32; guard++)
            {
                parts.Insert(0, c.DisplayName);
                c = c.ParentId == null ? null : GetCategory(c.ParentId.Value);
            }
            return string.Join(" / ", parts);
        }

        /// <summary>按树形顺序展开的分类列表，Item2 为层级深度</summary>
        public List<Tuple<Category, int>> GetFlatTree()
        {
            var list = new List<Tuple<Category, int>>();
            void Walk(Category c, int depth)
            {
                list.Add(Tuple.Create(c, depth));
                foreach (Category child in GetChildren(c.Id)) Walk(child, depth + 1);
            }
            foreach (Category root in GetRoots()) Walk(root, 0);
            return list;
        }

        // ---------------------------------------------------------------- 检索

        public IList<BlockItem> Search(BlockQuery query) => _repo.Search(query);

        public IList<string> GetAllTags() => _repo.GetAllTags();

        public ISet<string> GetFavoriteIds() => _repo.GetFavoriteIds();

        // ---------------------------------------------------------------- 分类维护

        public int AddCategory(Category c)
        {
            int id = _repo.AddCategory(c);
            Reload();
            return id;
        }

        public void UpdateCategory(Category c)
        {
            if (c.ParentId != null && GetDescendantIds(c.Id).Contains(c.ParentId.Value))
                throw new InvalidOperationException("不能把分类移动到它自己的子分类下面。");
            _repo.UpdateCategory(c);
            Reload();
        }

        public void DeleteCategory(int id)
        {
            List<int> ids = GetDescendantIds(id);
            if (_repo.CountBlocksInCategories(ids) > 0)
                throw new InvalidOperationException("该分类（或其子分类）下还有图块，请先移走或删除这些图块。");
            _repo.DeleteCategory(id);
            Reload();
        }

        // ---------------------------------------------------------------- 图层规则

        /// <summary>
        /// 插入时的目标图层：块自身设置 → 分类（逐级向上）默认图层 → 配置中按前缀的规则 → "0"
        /// </summary>
        public string ResolveLayer(BlockItem item, Config config)
        {
            if (!string.IsNullOrWhiteSpace(item.LayerTemplate)) return item.LayerTemplate.Trim();

            Category c = GetCategory(item.CategoryId);
            for (int guard = 0; c != null && guard < 32; guard++)
            {
                if (!string.IsNullOrWhiteSpace(c.DefaultLayer)) return c.DefaultLayer.Trim();
                c = c.ParentId == null ? null : GetCategory(c.ParentId.Value);
            }

            string prefix = GetPrefix(item.CategoryId);
            LayerRule rule = config.LayerRules?.FirstOrDefault(r =>
                !string.IsNullOrEmpty(r.Prefix) && string.Equals(r.Prefix, prefix, StringComparison.OrdinalIgnoreCase));
            return rule?.LayerName ?? "0";
        }

        /// <summary>创建图层时使用的颜色 / 线型规则</summary>
        public LayerRule FindLayerRule(string layerName, Config config) =>
            config.LayerRules?.FirstOrDefault(r => string.Equals(r.LayerName, layerName, StringComparison.OrdinalIgnoreCase));
    }
}
