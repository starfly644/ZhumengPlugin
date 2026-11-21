using System.Collections.Generic;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    public class BlockQuery
    {
        /// <summary>匹配名称 / 备注 / 标签</summary>
        public string Keyword { get; set; }

        /// <summary>为空表示不限分类</summary>
        public ICollection<int> CategoryIds { get; set; }

        public string Tag { get; set; }
        public bool FavoritesOnly { get; set; }

        /// <summary>只查最近使用，按使用时间倒序</summary>
        public bool RecentOnly { get; set; }
    }
}
