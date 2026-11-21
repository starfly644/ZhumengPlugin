using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryDb
{
    public class SqliteGalleryRepository : IGalleryRepository
    {
        private const int SchemaVersion = 1;
        private readonly string _connectionString;

        public string DatabasePath { get; }

        public SqliteGalleryRepository(string databasePath)
        {
            DatabasePath = databasePath;
            _connectionString = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                ForeignKeys = true,
                DefaultTimeout = 10,
            }.ToString();
        }

        private SQLiteConnection Open()
        {
            var conn = new SQLiteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private static SQLiteCommand Cmd(SQLiteConnection conn, string sql, params object[] nameValues)
        {
            var cmd = new SQLiteCommand(sql, conn);
            for (int i = 0; i + 1 < nameValues.Length; i += 2)
                cmd.Parameters.AddWithValue((string)nameValues[i], nameValues[i + 1] ?? DBNull.Value);
            return cmd;
        }

        // ---------------------------------------------------------------- 初始化

        public void Initialize()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath));

            using (SQLiteConnection conn = Open())
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                using (SQLiteCommand cmd = Cmd(conn, ReadSchema())) cmd.ExecuteNonQuery();

                long version;
                using (SQLiteCommand cmd = Cmd(conn, "SELECT COUNT(*) FROM schema_version"))
                    version = (long)cmd.ExecuteScalar();
                if (version == 0)
                    using (SQLiteCommand cmd = Cmd(conn, "INSERT INTO schema_version(version) VALUES (@v)", "@v", SchemaVersion))
                        cmd.ExecuteNonQuery();

                long categoryCount;
                using (SQLiteCommand cmd = Cmd(conn, "SELECT COUNT(*) FROM categories"))
                    categoryCount = (long)cmd.ExecuteScalar();
                if (categoryCount == 0) SeedCategories(conn);

                tx.Commit();
            }
        }

        private static string ReadSchema()
        {
            using (Stream s = typeof(SqliteGalleryRepository).Assembly.GetManifestResourceStream("ZhuMeng.Gallery.Schema.sql"))
            {
                if (s == null) throw new InvalidOperationException("缺少嵌入资源 Schema.sql");
                using (var reader = new StreamReader(s, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private static void SeedCategories(SQLiteConnection conn)
        {
            int order = 0;
            foreach (DefaultCatalog.SeedCategory root in DefaultCatalog.Categories())
            {
                long rootId = InsertCategory(conn, null, root.Name, root.Prefix, root.DefaultLayer, order++);
                int childOrder = 0;
                foreach (DefaultCatalog.SeedCategory child in root.Children)
                    InsertCategory(conn, rootId, child.Name, null, child.DefaultLayer, childOrder++);
            }
        }

        private static long InsertCategory(SQLiteConnection conn, long? parentId, string name, string prefix, string layer, int order)
        {
            using (SQLiteCommand cmd = Cmd(conn,
                "INSERT INTO categories(parent_id, name, prefix, default_layer, sort_order) VALUES (@p, @n, @x, @l, @o); SELECT last_insert_rowid();",
                "@p", parentId, "@n", name, "@x", prefix, "@l", layer, "@o", order))
            {
                return (long)cmd.ExecuteScalar();
            }
        }

        // ---------------------------------------------------------------- 分类

        public IList<Category> GetCategories()
        {
            var list = new List<Category>();
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, "SELECT id, parent_id, name, prefix, default_layer, sort_order FROM categories ORDER BY sort_order, id"))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    list.Add(new Category
                    {
                        Id = Convert.ToInt32(r.GetInt64(0)),
                        ParentId = r.IsDBNull(1) ? (int?)null : Convert.ToInt32(r.GetInt64(1)),
                        Name = r.GetString(2),
                        Prefix = r.IsDBNull(3) ? null : r.GetString(3),
                        DefaultLayer = r.IsDBNull(4) ? null : r.GetString(4),
                        SortOrder = Convert.ToInt32(r.GetInt64(5)),
                    });
                }
            }
            return list;
        }

        public int AddCategory(Category c)
        {
            using (SQLiteConnection conn = Open())
                return Convert.ToInt32(InsertCategory(conn, c.ParentId, c.Name, c.Prefix, c.DefaultLayer, c.SortOrder));
        }

        public void UpdateCategory(Category c)
        {
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn,
                "UPDATE categories SET parent_id=@p, name=@n, prefix=@x, default_layer=@l, sort_order=@o WHERE id=@id",
                "@p", c.ParentId, "@n", c.Name, "@x", c.Prefix, "@l", c.DefaultLayer, "@o", c.SortOrder, "@id", c.Id))
            {
                cmd.ExecuteNonQuery();
            }
        }

        public void DeleteCategory(int id)
        {
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, "DELETE FROM categories WHERE id=@id", "@id", id))
                cmd.ExecuteNonQuery();
        }

        public int CountBlocksInCategories(ICollection<int> categoryIds)
        {
            if (categoryIds == null || categoryIds.Count == 0) return 0;
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, $"SELECT COUNT(*) FROM blocks WHERE category_id IN ({string.Join(",", categoryIds)})"))
                return Convert.ToInt32((long)cmd.ExecuteScalar());
        }

        // ---------------------------------------------------------------- 图块

        private const string BlockColumns =
            "b.id, b.name, b.category_id, b.dwg_path, b.thumb_path, b.layer_template, b.insert_scale, b.explode_default, " +
            "b.remark, b.version, b.creator, b.spec_ref, b.units, b.created_at, b.updated_at";

        private static BlockItem ReadBlock(SQLiteDataReader r)
        {
            string S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            return new BlockItem
            {
                Id = r.GetString(0),
                Name = r.GetString(1),
                CategoryId = Convert.ToInt32(r.GetInt64(2)),
                DwgPath = r.GetString(3),
                ThumbPath = S(4),
                LayerTemplate = S(5),
                InsertScale = r.GetDouble(6),
                ExplodeDefault = r.GetInt64(7) != 0,
                Remark = S(8),
                Version = S(9),
                Creator = S(10),
                SpecRef = S(11),
                Units = Convert.ToInt32(r.GetInt64(12)),
                CreatedAt = ParseDate(r.GetString(13)),
                UpdatedAt = ParseDate(r.GetString(14)),
            };
        }

        private static string FormatDate(DateTime d) => d.ToString("o", CultureInfo.InvariantCulture);

        private static DateTime ParseDate(string s) =>
            DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime d) ? d : DateTime.MinValue;

        public BlockItem GetBlock(string id)
        {
            using (SQLiteConnection conn = Open())
            {
                BlockItem item = null;
                using (SQLiteCommand cmd = Cmd(conn, $"SELECT {BlockColumns} FROM blocks b WHERE b.id=@id", "@id", id))
                using (SQLiteDataReader r = cmd.ExecuteReader())
                {
                    if (r.Read()) item = ReadBlock(r);
                }
                if (item != null) FillTags(conn, new List<BlockItem> { item });
                return item;
            }
        }

        public IList<BlockItem> Search(BlockQuery q)
        {
            q = q ?? new BlockQuery();
            var sql = new StringBuilder($"SELECT {BlockColumns} FROM blocks b ");
            var args = new List<object>();

            if (q.RecentOnly) sql.Append("JOIN recent_uses ru ON ru.block_id = b.id ");
            sql.Append("WHERE 1=1 ");

            if (q.CategoryIds != null && q.CategoryIds.Count > 0)
                sql.Append($"AND b.category_id IN ({string.Join(",", q.CategoryIds)}) ");

            if (!string.IsNullOrWhiteSpace(q.Keyword))
            {
                sql.Append("AND (b.name LIKE @kw ESCAPE '\\' OR b.remark LIKE @kw ESCAPE '\\' OR EXISTS (" +
                           "SELECT 1 FROM block_tags bt JOIN tags t ON t.id = bt.tag_id " +
                           "WHERE bt.block_id = b.id AND t.name LIKE @kw ESCAPE '\\')) ");
                args.Add("@kw");
                args.Add("%" + EscapeLike(q.Keyword.Trim()) + "%");
            }

            if (!string.IsNullOrWhiteSpace(q.Tag))
            {
                sql.Append("AND EXISTS (SELECT 1 FROM block_tags bt JOIN tags t ON t.id = bt.tag_id " +
                           "WHERE bt.block_id = b.id AND t.name = @tag) ");
                args.Add("@tag");
                args.Add(q.Tag.Trim());
            }

            if (q.FavoritesOnly) sql.Append("AND b.id IN (SELECT block_id FROM favorites) ");

            sql.Append(q.RecentOnly ? "ORDER BY ru.used_at DESC" : "ORDER BY b.name COLLATE NOCASE");

            var list = new List<BlockItem>();
            using (SQLiteConnection conn = Open())
            {
                using (SQLiteCommand cmd = Cmd(conn, sql.ToString(), args.ToArray()))
                using (SQLiteDataReader r = cmd.ExecuteReader())
                {
                    while (r.Read()) list.Add(ReadBlock(r));
                }
                FillTags(conn, list);
            }
            return list;
        }

        private static string EscapeLike(string s) =>
            s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

        private static void FillTags(SQLiteConnection conn, List<BlockItem> items)
        {
            if (items.Count == 0) return;
            Dictionary<string, BlockItem> map = items.ToDictionary(i => i.Id);
            foreach (BlockItem i in items) i.Tags = new List<string>();

            using (SQLiteCommand cmd = Cmd(conn, "SELECT bt.block_id, t.name FROM block_tags bt JOIN tags t ON t.id = bt.tag_id ORDER BY t.name"))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    if (map.TryGetValue(r.GetString(0), out BlockItem item))
                        item.Tags.Add(r.GetString(1));
                }
            }
        }

        public void AddBlock(BlockItem item)
        {
            if (string.IsNullOrEmpty(item.Id)) item.Id = Guid.NewGuid().ToString("N");
            DateTime now = DateTime.Now;
            if (item.CreatedAt == DateTime.MinValue) item.CreatedAt = now;
            item.UpdatedAt = now;

            using (SQLiteConnection conn = Open())
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                using (SQLiteCommand cmd = Cmd(conn,
                    "INSERT INTO blocks(id, name, category_id, dwg_path, thumb_path, layer_template, insert_scale, explode_default, " +
                    "remark, version, creator, spec_ref, units, created_at, updated_at) VALUES " +
                    "(@id, @name, @cat, @dwg, @thumb, @layer, @scale, @explode, @remark, @ver, @creator, @spec, @units, @created, @updated)",
                    BlockParams(item)))
                {
                    cmd.ExecuteNonQuery();
                }
                ReplaceTags(conn, item);
                tx.Commit();
            }
        }

        public void UpdateBlock(BlockItem item) => UpdateBlocks(new List<BlockItem> { item });

        public void UpdateBlocks(IList<BlockItem> items)
        {
            if (items == null || items.Count == 0) return;

            DateTime now = DateTime.Now;
            using (SQLiteConnection conn = Open())
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                foreach (BlockItem item in items)
                {
                    item.UpdatedAt = now;
                    UpdateBlockCore(conn, item);
                }
                PruneUnusedTags(conn);
                tx.Commit();
            }
        }

        private static void UpdateBlockCore(SQLiteConnection conn, BlockItem item)
        {
            using (SQLiteCommand cmd = Cmd(conn,
                "UPDATE blocks SET name=@name, category_id=@cat, dwg_path=@dwg, thumb_path=@thumb, layer_template=@layer, " +
                "insert_scale=@scale, explode_default=@explode, remark=@remark, version=@ver, creator=@creator, " +
                "spec_ref=@spec, units=@units, created_at=@created, updated_at=@updated WHERE id=@id",
                BlockParams(item)))
            {
                if (cmd.ExecuteNonQuery() == 0)
                    throw new InvalidOperationException($"图块“{item.Name}”已不存在，可能已被删除。");
            }
            ReplaceTags(conn, item);
        }

        private static object[] BlockParams(BlockItem i) => new object[]
        {
            "@id", i.Id, "@name", i.Name, "@cat", i.CategoryId, "@dwg", i.DwgPath, "@thumb", i.ThumbPath,
            "@layer", i.LayerTemplate, "@scale", i.InsertScale, "@explode", i.ExplodeDefault ? 1 : 0,
            "@remark", i.Remark, "@ver", i.Version, "@creator", i.Creator, "@spec", i.SpecRef, "@units", i.Units,
            "@created", FormatDate(i.CreatedAt), "@updated", FormatDate(i.UpdatedAt),
        };

        private static void ReplaceTags(SQLiteConnection conn, BlockItem item)
        {
            using (SQLiteCommand cmd = Cmd(conn, "DELETE FROM block_tags WHERE block_id=@id", "@id", item.Id))
                cmd.ExecuteNonQuery();

            foreach (string tag in item.Tags ?? new List<string>())
            {
                using (SQLiteCommand cmd = Cmd(conn, "INSERT OR IGNORE INTO tags(name) VALUES (@n)", "@n", tag))
                    cmd.ExecuteNonQuery();
                using (SQLiteCommand cmd = Cmd(conn,
                    "INSERT OR IGNORE INTO block_tags(block_id, tag_id) SELECT @id, id FROM tags WHERE name=@n",
                    "@id", item.Id, "@n", tag))
                {
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void PruneUnusedTags(SQLiteConnection conn)
        {
            using (SQLiteCommand cmd = Cmd(conn, "DELETE FROM tags WHERE id NOT IN (SELECT tag_id FROM block_tags)"))
                cmd.ExecuteNonQuery();
        }

        public void DeleteBlock(string id)
        {
            using (SQLiteConnection conn = Open())
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                using (SQLiteCommand cmd = Cmd(conn, "DELETE FROM blocks WHERE id=@id", "@id", id))
                    cmd.ExecuteNonQuery();
                PruneUnusedTags(conn);
                tx.Commit();
            }
        }

        // ---------------------------------------------------------------- 标签 / 收藏 / 最近使用

        public IList<string> GetAllTags()
        {
            var list = new List<string>();
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, "SELECT name FROM tags ORDER BY name COLLATE NOCASE"))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read()) list.Add(r.GetString(0));
            }
            return list;
        }

        public ISet<string> GetFavoriteIds()
        {
            var set = new HashSet<string>();
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, "SELECT block_id FROM favorites"))
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read()) set.Add(r.GetString(0));
            }
            return set;
        }

        public void SetFavorite(string blockId, bool favorite)
        {
            string sql = favorite
                ? "INSERT OR IGNORE INTO favorites(block_id) VALUES (@id)"
                : "DELETE FROM favorites WHERE block_id=@id";
            using (SQLiteConnection conn = Open())
            using (SQLiteCommand cmd = Cmd(conn, sql, "@id", blockId))
                cmd.ExecuteNonQuery();
        }

        public void AddRecentUse(string blockId, int keepLimit)
        {
            using (SQLiteConnection conn = Open())
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                using (SQLiteCommand cmd = Cmd(conn, "INSERT OR REPLACE INTO recent_uses(block_id, used_at) VALUES (@id, @t)",
                    "@id", blockId, "@t", FormatDate(DateTime.Now)))
                {
                    cmd.ExecuteNonQuery();
                }
                using (SQLiteCommand cmd = Cmd(conn,
                    "DELETE FROM recent_uses WHERE block_id NOT IN (SELECT block_id FROM recent_uses ORDER BY used_at DESC LIMIT @n)",
                    "@n", Math.Max(1, keepLimit)))
                {
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }
    }
}
