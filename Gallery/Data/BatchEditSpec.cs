using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    public enum TagEditMode
    {
        /// <summary>在原有标签基础上追加</summary>
        Append,
        /// <summary>用新标签替换全部原有标签</summary>
        Replace,
        /// <summary>从原有标签中移除</summary>
        Remove,
    }

    /// <summary>批量修改的内容。为 null（或未勾选）的字段保持各图块原值。</summary>
    public class BatchEditSpec
    {
        public int? CategoryId { get; set; }

        public bool SetLayer { get; set; }

        /// <summary>SetLayer 为 true 且为空时，清空图块自身图层，改用分类默认图层</summary>
        public string LayerTemplate { get; set; }

        public List<string> Tags { get; set; }
        public TagEditMode TagMode { get; set; } = TagEditMode.Append;
        public double? InsertScale { get; set; }
        public string Version { get; set; }
        public string SpecRef { get; set; }

        public bool IsEmpty =>
            CategoryId == null && !SetLayer && Tags == null && InsertScale == null && Version == null && SpecRef == null;

        public void Apply(BlockItem item)
        {
            if (CategoryId != null) item.CategoryId = CategoryId.Value;

            if (SetLayer)
                item.LayerTemplate = string.IsNullOrWhiteSpace(LayerTemplate) ? null : LayerTemplate.Trim();

            if (Tags != null) item.Tags = ApplyTags(item.Tags ?? new List<string>());

            if (InsertScale != null && InsertScale.Value > 0) item.InsertScale = InsertScale.Value;
            if (Version != null) item.Version = Version.Trim();
            if (SpecRef != null) item.SpecRef = SpecRef.Trim();
        }

        private List<string> ApplyTags(List<string> current)
        {
            IEnumerable<string> result;
            switch (TagMode)
            {
                case TagEditMode.Replace:
                    result = Tags;
                    break;
                case TagEditMode.Remove:
                    var removed = new HashSet<string>(Tags, StringComparer.OrdinalIgnoreCase);
                    result = current.Where(t => !removed.Contains(t));
                    break;
                default:
                    result = current.Concat(Tags);
                    break;
            }
            return result.Where(t => !string.IsNullOrWhiteSpace(t))
                         .Select(t => t.Trim())
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .ToList();
        }
    }
}
