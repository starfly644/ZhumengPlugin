using System.Collections.Generic;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryDb
{
    /// <summary>
    /// 图库元数据存储。第一期为 SQLite 单机实现，第二期增加 PostgreSQL 实现，
    /// 上层只依赖这个接口。
    /// </summary>
    public interface IGalleryRepository
    {
        /// <summary>建表并在空库时写入默认分类</summary>
        void Initialize();

        IList<Category> GetCategories();
        int AddCategory(Category category);
        void UpdateCategory(Category category);

        /// <summary>只允许删除没有图块的分类（含子分类）</summary>
        void DeleteCategory(int id);
        int CountBlocksInCategories(ICollection<int> categoryIds);

        BlockItem GetBlock(string id);
        IList<BlockItem> Search(BlockQuery query);
        void AddBlock(BlockItem item);
        void UpdateBlock(BlockItem item);

        /// <summary>在一个事务中更新多个图块，任一失败则全部回滚</summary>
        void UpdateBlocks(IList<BlockItem> items);
        void DeleteBlock(string id);

        IList<string> GetAllTags();

        ISet<string> GetFavoriteIds();
        void SetFavorite(string blockId, bool favorite);

        void AddRecentUse(string blockId, int keepLimit);
    }
}
