using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCAD_CSharp_plug_in.Gallery.CadAdapter
{
    public class BlockDefinitionInfo
    {
        public ObjectId Id { get; set; }
        public string Name { get; set; }
        public int EntityCount { get; set; }
    }

    public static class CadBlockHelper
    {
        /// <summary>只读打开一个 DWG 作为后台数据库，调用方负责 Dispose</summary>
        public static Database OpenSideDatabase(string path)
        {
            var db = new Database(false, true);
            try
            {
                db.ReadDwgFile(path, FileShare.Read, true, null);
                db.CloseInput(true);
                return db;
            }
            catch
            {
                db.Dispose();
                throw;
            }
        }

        /// <summary>
        /// 把库文件导入为 target 中名为 blockName 的块定义。
        /// redefine=false 且已存在同名块时直接返回现有定义。
        /// </summary>
        public static ObjectId ImportBlockDefinition(Database target, string dwgPath, string blockName, bool redefine)
        {
            if (!redefine)
            {
                ObjectId existing = FindBlock(target, blockName);
                if (!existing.IsNull) return existing;
            }

            using (Database src = OpenSideDatabase(dwgPath))
            {
                return target.Insert(blockName, src, true);
            }
        }

        public static ObjectId FindBlock(Database db, string name)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                ObjectId id = bt.Has(name) ? bt[name] : ObjectId.Null;
                tr.Commit();
                return id;
            }
        }

        public static string GetUniqueBlockName(Database db, string baseName)
        {
            string name = baseName;
            for (int i = 1; !FindBlock(db, name).IsNull; i++) name = $"{baseName}_{i}";
            return name;
        }

        /// <summary>把任意文字转成合法的块名</summary>
        public static string SanitizeBlockName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "图块";
            const string invalid = "<>/\\\":;?*|,=`";
            var sb = new StringBuilder(name.Trim());
            for (int i = 0; i < sb.Length; i++)
                if (invalid.IndexOf(sb[i]) >= 0 || char.IsControl(sb[i])) sb[i] = '_';
            string result = sb.ToString();
            return result.Length > 255 ? result.Substring(0, 255) : result;
        }

        /// <summary>把选中的图元写成独立 DWG，basePoint（WCS）作为插入基点</summary>
        public static void WblockEntities(Database db, ObjectId[] ids, Point3d basePoint, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (Database newDb = db.Wblock(new ObjectIdCollection(ids), basePoint))
            {
                newDb.SaveAs(path, DwgVersion.Current);
            }
        }

        /// <summary>把一个块定义写成独立 DWG，块基点即为文件基点</summary>
        public static void WblockBlock(Database db, ObjectId blockDefId, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (Database newDb = db.Wblock(blockDefId))
            {
                newDb.SaveAs(path, DwgVersion.Current);
            }
        }

        /// <summary>当前图中可入库的块定义（排除布局、匿名块、外部参照及其依赖）</summary>
        public static List<BlockDefinitionInfo> GetBlockDefinitions(Database db)
        {
            var list = new List<BlockDefinitionInfo>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId id in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (btr.IsLayout || btr.IsAnonymous || btr.IsFromExternalReference || btr.IsDependent) continue;

                    int count = 0;
                    foreach (ObjectId _ in btr) count++;
                    list.Add(new BlockDefinitionInfo { Id = id, Name = btr.Name, EntityCount = count });
                }
                tr.Commit();
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, System.StringComparison.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>块参照对应的真实块定义（动态块取原始定义）</summary>
        public static ObjectId GetEffectiveDefinitionId(BlockReference br) =>
            br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;

        /// <summary>按块定义中的属性定义给块参照补上属性</summary>
        public static void AddAttributes(Transaction tr, BlockReference br, BlockTableRecord btr)
        {
            if (!btr.HasAttributeDefinitions) return;
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition def) || def.Constant) continue;

                var att = new AttributeReference();
                att.SetAttributeFromBlock(def, br.BlockTransform);
                att.TextString = def.TextString;
                br.AttributeCollection.AppendAttribute(att);
                tr.AddNewlyCreatedDBObject(att, true);
            }
        }

        /// <summary>块定义内部图元统一改为 0 层 + ByLayer，插入后由块参照所在图层控制显示</summary>
        public static void NormalizeDefinitionToByLayer(Transaction tr, ObjectId blockDefId)
        {
            var btr = (BlockTableRecord)tr.GetObject(blockDefId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                if (ent.Layer == "0" && ent.ColorIndex == 256 && ent.Linetype == "ByLayer" && ent.LineWeight == LineWeight.ByLayer)
                    continue;

                ent = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                ent.Layer = "0";
                ent.ColorIndex = 256;
                ent.Linetype = "ByLayer";
                ent.LineWeight = LineWeight.ByLayer;
            }
        }

        public static void SetByLayer(Entity ent)
        {
            ent.ColorIndex = 256;
            ent.Linetype = "ByLayer";
            ent.LineWeight = LineWeight.ByLayer;
        }
    }
}
