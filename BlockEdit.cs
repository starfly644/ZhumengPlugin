using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in
{
    /// <summary>改块基点：块定义的基点移到指定位置，所有块参照同步补偿插入点，图形位置不变</summary>
    public class BlockBasePoint
    {
        public void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            ObjectId refId = BlockSelect.One(ed, "\n请选择要修改基点的块: ");
            if (refId.IsNull) return;

            try
            {
                ObjectId defId;
                Point3d position;
                Matrix3d toLocal;
                string name;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var br = (BlockReference)tr.GetObject(refId, OpenMode.ForRead);
                    defId = CadBlockHelper.GetEffectiveDefinitionId(br);
                    name = ((BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead)).Name;
                    position = br.Position;
                    toLocal = br.BlockTransform.Inverse();
                    tr.Commit();
                }

                string error = BlockEditor.CheckBasePointSupported(db, defId);
                if (error != null) { ed.WriteMessage($"\n{error}"); return; }

                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                var ppo = new PromptPointOptions($"\n指定块 {name} 的新基点: ")
                {
                    UseBasePoint = true,
                    BasePoint = position.TransformBy(ucs.Inverse()),
                    UseDashedLine = true
                };
                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return; }

                Point3d local = ppr.Value.TransformBy(ucs).TransformBy(toLocal);
                int count = BlockEditor.ChangeBasePoint(db, defId, local);
                ed.Regen();
                ed.WriteMessage($"\n已修改块 {name} 的基点，同步调整了 {count} 个块参照。");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }
    }

    /// <summary>改块名：改块定义的名字（所有同名块一起改），或只给选中的块参照复制出一个新名字的块</summary>
    public class BlockRename
    {
        public void Run()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            List<ObjectId> refIds = BlockSelect.Many(ed, "\n请选择要改名的块: ");
            if (refIds == null) return;

            try
            {
                ObjectId defId;
                string oldName;
                bool dynamic;
                var sameRefs = new List<ObjectId>();
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var first = (BlockReference)tr.GetObject(refIds[0], OpenMode.ForRead);
                    defId = CadBlockHelper.GetEffectiveDefinitionId(first);
                    var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                    oldName = btr.Name;
                    dynamic = btr.IsDynamicBlock;
                    foreach (ObjectId id in refIds)
                    {
                        var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                        if (CadBlockHelper.GetEffectiveDefinitionId(br) == defId) sameRefs.Add(id);
                    }
                    tr.Commit();
                }

                string error = BlockEditor.CheckRenameSupported(db, defId);
                if (error != null) { ed.WriteMessage($"\n{error}"); return; }

                int skipped = refIds.Count - sameRefs.Count;
                if (skipped > 0) ed.WriteMessage($"\n选中的块不全是 {oldName}，跳过其他块 {skipped} 个。");

                var pko = new PromptKeywordOptions($"\n当前块名 {oldName} [全部改名(A)/仅改选中(S)] <A>: ", "A S")
                {
                    AllowNone = true
                };
                PromptResult pkr = ed.GetKeywords(pko);
                if (pkr.Status != PromptStatus.OK && pkr.Status != PromptStatus.None) { ed.WriteMessage("\n已取消"); return; }
                bool onlySelected = pkr.Status == PromptStatus.OK && pkr.StringResult == "S";
                if (onlySelected && dynamic)
                {
                    ed.WriteMessage("\n动态块不支持仅改选中（复制后会丢失动态功能），请用全部改名(A)。");
                    return;
                }

                string newName = PromptNewName(ed, db, defId, oldName);
                if (newName == null) return;

                if (onlySelected)
                {
                    BlockEditor.CopyAs(db, defId, newName, sameRefs);
                    ed.WriteMessage($"\n已为选中的 {sameRefs.Count} 个块参照新建块 {newName}，原块 {oldName} 不变。");
                }
                else
                {
                    int count = BlockEditor.Rename(db, defId, newName);
                    ed.WriteMessage($"\n已将块 {oldName} 改名为 {newName}（共 {count} 个块参照）。");
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        /// <summary>直到输入合法的新名字；回车或取消返回 null</summary>
        private static string PromptNewName(Editor ed, Database db, ObjectId defId, string oldName)
        {
            while (true)
            {
                var pso = new PromptStringOptions($"\n输入新块名 <{oldName}>: ") { AllowSpaces = true };
                PromptResult res = ed.GetString(pso);
                if (res.Status != PromptStatus.OK) { ed.WriteMessage("\n已取消"); return null; }
                string name = res.StringResult.Trim();
                if (name.Length == 0 || name == oldName) { ed.WriteMessage("\n块名未修改。"); return null; }

                string error = BlockEditor.ValidateNewName(db, defId, name);
                if (error == null) return name;
                ed.WriteMessage($"\n{error}");
            }
        }
    }

    internal static class BlockSelect
    {
        private static readonly SelectionFilter Filter =
            new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });

        private static readonly Autodesk.AutoCAD.Runtime.RXClass InsertClass =
            Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(BlockReference));

        /// <summary>先选的块取第一个，否则点选一个块；取消返回 Null</summary>
        public static ObjectId One(Editor ed, string message)
        {
            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status == PromptStatus.OK)
            {
                ObjectId first = implied.Value.GetObjectIds().FirstOrDefault(id => id.ObjectClass.IsDerivedFrom(InsertClass));
                ed.SetImpliedSelection(new ObjectId[0]);
                if (!first.IsNull) return first;
            }

            var peo = new PromptEntityOptions(message);
            peo.SetRejectMessage("\n请选择块。");
            peo.AddAllowedClass(typeof(BlockReference), false);
            PromptEntityResult per = ed.GetEntity(peo);
            return per.Status == PromptStatus.OK ? per.ObjectId : ObjectId.Null;
        }

        /// <summary>选择若干块（支持先选后执行）；取消返回 null</summary>
        public static List<ObjectId> Many(Editor ed, string message)
        {
            var opt = new PromptSelectionOptions { MessageForAdding = message };
            PromptSelectionResult res = ed.GetSelection(opt, Filter);
            if (res.Status != PromptStatus.OK) return null;
            return res.Value.GetObjectIds().ToList();
        }
    }

    /// <summary>块定义的修改，只操作数据库</summary>
    public static class BlockEditor
    {
        /// <summary>不能改基点时返回原因，否则 null</summary>
        public static string CheckBasePointSupported(Database db, ObjectId defId)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                string error = CommonCheck(btr);
                if (error == null && btr.IsDynamicBlock) error = $"块 {btr.Name} 是动态块，参数和动作无法随基点同步移动，请在块编辑器中修改基点。";
                tr.Commit();
                return error;
            }
        }

        /// <summary>不能改名时返回原因，否则 null</summary>
        public static string CheckRenameSupported(Database db, ObjectId defId)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                string error = CommonCheck(btr);
                tr.Commit();
                return error;
            }
        }

        private static string CommonCheck(BlockTableRecord btr)
        {
            if (btr.IsLayout) return "所选对象不是普通块。";
            if (btr.IsFromExternalReference || btr.IsDependent) return $"块 {btr.Name} 是外部参照或外部参照中的块，不能修改。";
            if (btr.IsAnonymous) return $"块 {btr.Name} 是匿名块（阵列、动态块变体等），不能修改。";
            return null;
        }

        /// <summary>
        /// localPoint（块定义坐标）成为新基点：块内图元平移，使该点与块原点重合；
        /// 所有块参照的插入点移到该点原来的图纸位置，图形和属性位置保持不变。返回调整的块参照数。
        /// </summary>
        public static int ChangeBasePoint(Database db, ObjectId defId, Point3d localPoint)
        {
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                Matrix3d move = Matrix3d.Displacement(btr.Origin - localPoint);
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForWrite, false, true) as Entity;
                    ent?.TransformBy(move);
                }

                int count = 0;
                foreach (ObjectId id in btr.GetBlockReferenceIds(true, false))
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForWrite, false, true);
                    br.Position = localPoint.TransformBy(br.BlockTransform);
                    br.RecordGraphicsModified(true);
                    count++;
                }
                tr.Commit();
                return count;
            }
        }

        /// <summary>新名字不合法或已被其他块占用时返回原因，否则 null</summary>
        public static string ValidateNewName(Database db, ObjectId defId, string name)
        {
            try
            {
                SymbolUtilityServices.ValidateSymbolName(name, false);
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                return $"块名“{name}”含有非法字符（< > / \\ \" : ; ? * | , = ` 等），请重新输入。";
            }

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                bool taken = bt.Has(name) && bt[name] != defId;
                tr.Commit();
                return taken ? $"块“{name}”已存在，请重新输入。" : null;
            }
        }

        /// <summary>改块定义的名字，返回使用该块的块参照数（动态块含各变体的参照）</summary>
        public static int Rename(Database db, ObjectId defId, string newName)
        {
            string error = ValidateNewName(db, defId, newName);
            if (error != null) throw new ArgumentException(error);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForWrite);
                btr.Name = newName;

                int count = btr.GetBlockReferenceIds(true, false).Count;
                if (btr.IsDynamicBlock)
                {
                    foreach (ObjectId anonId in btr.GetAnonymousBlockIds())
                    {
                        var anon = (BlockTableRecord)tr.GetObject(anonId, OpenMode.ForRead);
                        count += anon.GetBlockReferenceIds(true, false).Count;
                    }
                }
                tr.Commit();
                return count;
            }
        }

        /// <summary>复制块定义为 newName，refIds 中的块参照改用新块，原块和其他块参照不变。返回新块定义</summary>
        public static ObjectId CopyAs(Database db, ObjectId defId, string newName, IEnumerable<ObjectId> refIds)
        {
            string error = ValidateNewName(db, defId, newName);
            if (error != null) throw new ArgumentException(error);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var src = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
                if (src.IsDynamicBlock) throw new InvalidOperationException("动态块不支持仅改选中。");

                var copy = new BlockTableRecord
                {
                    Name = newName,
                    Origin = src.Origin,
                    Units = src.Units,
                    Explodable = src.Explodable,
                    BlockScaling = src.BlockScaling,
                    Comments = src.Comments
                };
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
                ObjectId copyId = bt.Add(copy);
                tr.AddNewlyCreatedDBObject(copy, true);

                var ids = new ObjectIdCollection();
                foreach (ObjectId id in src) ids.Add(id);
                if (ids.Count > 0) db.DeepCloneObjects(ids, copyId, new IdMapping(), false);

                foreach (ObjectId id in refIds)
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForWrite, false, true);
                    br.BlockTableRecord = copyId;
                    br.RecordGraphicsModified(true);
                }
                tr.Commit();
                return copyId;
            }
        }
    }
}
