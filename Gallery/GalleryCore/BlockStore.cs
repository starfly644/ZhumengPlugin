using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryDb;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    /// <summary>
    /// 图块文件落盘与元数据同步。目录结构：
    ///   {根}/gallery.db
    ///   {根}/blocks/{分类前缀}/{Id}.dwg
    ///   {根}/thumbs/{Id}.png
    /// </summary>
    public class BlockStore
    {
        private readonly IGalleryRepository _repo;
        private readonly BlockIndex _index;

        public string Root { get; }

        public BlockStore(IGalleryRepository repo, BlockIndex index, string root)
        {
            _repo = repo;
            _index = index;
            Root = root;
            Directory.CreateDirectory(Path.Combine(root, "blocks"));
            Directory.CreateDirectory(Path.Combine(root, "thumbs"));
        }

        public string ToAbsolute(string relativePath) =>
            string.IsNullOrEmpty(relativePath) ? null : Path.Combine(Root, relativePath);

        public string GetDwgFullPath(BlockItem item) => ToAbsolute(item.DwgPath);

        public string GetThumbFullPath(BlockItem item) => ToAbsolute(item.ThumbPath);

        /// <summary>新建一个带默认值的图块元数据</summary>
        public BlockItem NewItem(string name, int categoryId, Config config)
        {
            return new BlockItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                CategoryId = categoryId,
                Creator = config.Creator,
                ExplodeDefault = config.ExplodeByDefault,
                InsertScale = 1.0,
                Version = "1.0",
            };
        }

        /// <summary>
        /// 入库：writeDwg 负责把图块写到给定的绝对路径；thumbnail 可为空。
        /// 任一步骤失败都会回滚已写出的文件。
        /// </summary>
        public BlockItem Add(BlockItem item, Action<string> writeDwg, BitmapSource thumbnail)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString("N");

            string folder = SafeFolderName(_index.GetPrefix(item.CategoryId));
            item.DwgPath = Path.Combine("blocks", folder, item.Id + ".dwg");
            string dwgFull = GetDwgFullPath(item);
            Directory.CreateDirectory(Path.GetDirectoryName(dwgFull));

            try
            {
                writeDwg(dwgFull);
                if (!File.Exists(dwgFull)) throw new IOException("图块文件写入失败：" + dwgFull);

                if (thumbnail != null) WriteThumbnail(item, thumbnail);
                _repo.AddBlock(item);
                return item;
            }
            catch
            {
                TryDelete(dwgFull);
                TryDelete(GetThumbFullPath(item));
                throw;
            }
        }

        /// <summary>直接复制一个现成的 DWG 文件入库</summary>
        public BlockItem AddFromFile(BlockItem item, string sourceDwg, BitmapSource thumbnail) =>
            Add(item, target => File.Copy(sourceDwg, target, true), thumbnail);

        public void Update(BlockItem item) => _repo.UpdateBlock(item);

        /// <summary>
        /// 批量修改：按 Id 从库中重新读取（不带界面上未保存的修改），套用 spec 后在一个事务里保存。
        /// 返回实际修改的数量（已被删除的图块会跳过）。
        /// </summary>
        public int BatchUpdate(IEnumerable<string> ids, BatchEditSpec spec)
        {
            if (spec == null || spec.IsEmpty) return 0;

            var items = new List<BlockItem>();
            foreach (string id in ids.Distinct())
            {
                BlockItem item = _repo.GetBlock(id);
                if (item == null) continue;
                spec.Apply(item);
                items.Add(item);
            }
            _repo.UpdateBlocks(items);
            return items.Count;
        }

        public void UpdateThumbnail(BlockItem item, BitmapSource thumbnail)
        {
            WriteThumbnail(item, thumbnail);
            _repo.UpdateBlock(item);
        }

        private void WriteThumbnail(BlockItem item, BitmapSource thumbnail)
        {
            item.ThumbPath = Path.Combine("thumbs", item.Id + ".png");
            BlockPreviewGenerator.SavePng(thumbnail, GetThumbFullPath(item));
        }

        public void Delete(BlockItem item)
        {
            _repo.DeleteBlock(item.Id);
            TryDelete(GetDwgFullPath(item));
            TryDelete(GetThumbFullPath(item));
        }

        public void SetFavorite(BlockItem item, bool favorite) => _repo.SetFavorite(item.Id, favorite);

        // ---------------------------------------------------------------- 导出

        /// <summary>逐个导出为 {名称}.dwg，返回导出数量</summary>
        public int ExportToFolder(IEnumerable<BlockItem> items, string folder)
        {
            Directory.CreateDirectory(folder);
            int count = 0;
            foreach (BlockItem item in items)
            {
                string src = GetDwgFullPath(item);
                if (!File.Exists(src)) continue;

                string target = UniqueFilePath(folder, SafeFileName(item.Name), ".dwg");
                File.Copy(src, target, false);
                count++;
            }
            return count;
        }

        /// <summary>合并导出到一个 DWG：每个图块作为块定义，并在模型空间横向排开一个参照</summary>
        public int ExportMerged(IEnumerable<BlockItem> items, string targetPath)
        {
            int count = 0;
            using (var db = new Database(true, true))
            using (CadContext.UseWorkingDatabase(db))
            {
                double x = 0;
                foreach (BlockItem item in items)
                {
                    string src = GetDwgFullPath(item);
                    if (!File.Exists(src)) continue;

                    string blockName = CadBlockHelper.GetUniqueBlockName(db, CadBlockHelper.SanitizeBlockName(item.Name));
                    ObjectId defId = CadBlockHelper.ImportBlockDefinition(db, src, blockName, false);

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                        var br = new BlockReference(Point3d.Origin, defId);
                        ms.AppendEntity(br);
                        tr.AddNewlyCreatedDBObject(br, true);

                        double width = 1000, left = 0;
                        try
                        {
                            Extents3d ext = br.GeometricExtents;
                            width = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, 1);
                            left = ext.MinPoint.X;
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception)
                        {
                        }

                        br.Position = new Point3d(x - left, 0, 0);
                        x += width * 1.2;
                        tr.Commit();
                    }
                    count++;
                }
                db.SaveAs(targetPath, DwgVersion.Current);
            }
            return count;
        }

        // ---------------------------------------------------------------- 工具

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "图块";
            char[] invalid = Path.GetInvalidFileNameChars();
            return new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        private static string SafeFolderName(string prefix) =>
            string.IsNullOrWhiteSpace(prefix) ? "_" : SafeFileName(prefix);

        private static string UniqueFilePath(string folder, string baseName, string ext)
        {
            string path = Path.Combine(folder, baseName + ext);
            for (int i = 1; File.Exists(path); i++) path = Path.Combine(folder, $"{baseName}_{i}{ext}");
            return path;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
