using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using ErrorStatus = Autodesk.AutoCAD.Runtime.ErrorStatus;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Cad
{
    /// <summary>一个引用了图层的对象</summary>
    public class LayerReference
    {
        public ObjectId Id { get; set; }
        public bool IsEntity { get; set; }
        /// <summary>硬引用会阻止删除图层；软引用（如所有者指针）不会</summary>
        public bool IsHard { get; set; }
        public string TypeName { get; set; }
        /// <summary>模型空间 / 布局 xxx / 块定义 xxx / 字典路径</summary>
        public string Location { get; set; }
        /// <summary>图元直接位于模型空间或布局时为该空间，否则为 Null</summary>
        public ObjectId SpaceId { get; set; }
        /// <summary>位于空间中的顶层图元（属性、顶点取其所属的块参照、多段线）</summary>
        public ObjectId TopEntityId { get; set; }
        /// <summary>图元位于块定义中时为该块定义</summary>
        public ObjectId BlockId { get; set; }
    }

    /// <summary>
    /// 查找引用了指定图层的所有对象：按句柄遍历整个数据库，用自定义 DwgFiler 截获每个对象写出的对象指针。
    /// 与 PURGE 判断依据一致，能找出图元以外的非图形引用。
    /// </summary>
    public static class LayerReferenceFinder
    {
        public static Dictionary<ObjectId, List<LayerReference>> Find(Database db, IEnumerable<ObjectId> layers)
        {
            var targets = new HashSet<ObjectId>(layers);
            Dictionary<ObjectId, List<LayerReference>> result = targets.ToDictionary(id => id, id => new List<LayerReference>());
            if (targets.Count == 0) return result;

            var filer = new ReferenceFiler();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                ObjectId layerTableId = db.LayerTableId;
                long seed = db.Handseed.Value;
                for (long h = 1; h < seed; h++)
                {
                    if (!db.TryGetObjectId(new Handle(h), out ObjectId id) || id.IsNull || id.IsErased) continue;
                    if (targets.Contains(id) || id == layerTableId) continue;

                    DBObject obj;
                    try
                    {
                        obj = tr.GetObject(id, OpenMode.ForRead, false);
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception)
                    {
                        continue;
                    }
                    // 图层自己的扩展字典等子对象
                    if (targets.Contains(obj.OwnerId)) continue;

                    filer.Clear();
                    try
                    {
                        obj.DwgOut(filer);
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception)
                    {
                        continue;
                    }

                    foreach (KeyValuePair<ObjectId, bool> r in filer.References)
                    {
                        if (targets.Contains(r.Key))
                            result[r.Key].Add(Describe(tr, db, obj, r.Value));
                    }
                }
                tr.Commit();
            }
            return result;
        }

        /// <summary>删除失败时的原因：列出阻止删除的引用（最多 3 条）</summary>
        public static string BlockReason(List<LayerReference> refs)
        {
            List<LayerReference> hard = refs.Where(r => r.IsHard).ToList();
            if (hard.Count == 0) return "仍被引用（未找到具体对象，可先执行 AUDIT 修复图纸）";

            List<LayerReference> entities = hard.Where(r => r.IsEntity).ToList();
            List<LayerReference> others = hard.Where(r => !r.IsEntity).ToList();
            var parts = new List<string>();
            if (entities.Count > 0)
                parts.Add($"仍有 {entities.Count} 个对象，如 {entities[0].TypeName}（{entities[0].Location}）");
            if (others.Count > 0)
                parts.Add("被非图形对象引用：" + string.Join("；", others.Take(3).Select(r => $"{r.TypeName}（{r.Location}）")) +
                          (others.Count > 3 ? $" 等 {others.Count} 个" : ""));
            return string.Join("；", parts) + "。可用“查看图层对象”查看";
        }

        // ---------------------------------------------------------------- 描述

        private static LayerReference Describe(Transaction tr, Database db, DBObject obj, bool hard)
        {
            var r = new LayerReference { Id = obj.ObjectId, IsHard = hard, IsEntity = obj is Entity, TypeName = TypeNameOf(obj.ObjectId) };
            if (obj is Entity)
            {
                DBObject cur = obj;
                ObjectId top = obj.ObjectId;
                for (int i = 0; i < 8 && r.Location == null; i++)
                {
                    if (cur.OwnerId.IsNull) break;
                    DBObject owner = tr.GetObject(cur.OwnerId, OpenMode.ForRead, false);
                    if (owner is BlockTableRecord btr)
                    {
                        if (btr.IsLayout)
                        {
                            r.SpaceId = btr.ObjectId;
                            r.TopEntityId = top;
                        }
                        else
                        {
                            r.BlockId = btr.ObjectId;
                        }
                        r.Location = SpaceName(tr, btr);
                    }
                    else if (owner is Entity)
                    {
                        top = owner.ObjectId;
                        cur = owner;
                    }
                    else
                    {
                        r.Location = OwnerPath(tr, db, obj);
                    }
                }
                if (r.Location == null) r.Location = "（无所属空间）";
            }
            else
            {
                r.Location = OwnerPath(tr, db, obj);
            }
            return r;
        }

        public static string SpaceName(Transaction tr, BlockTableRecord btr)
        {
            if (btr.IsLayout)
            {
                if (string.Equals(btr.Name, BlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase)) return "模型空间";
                return "布局 " + ((tr.GetObject(btr.LayoutId, OpenMode.ForRead) as Layout)?.LayoutName ?? btr.Name);
            }
            if (btr.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase)) return "标注内部块 " + btr.Name;
            if (btr.IsAnonymous) return "匿名块 " + btr.Name;
            return "块定义 " + btr.Name;
        }

        /// <summary>非图形对象的位置：沿所有者向上，字典取键名，例如“ACAD_LAYERSTATES / 状态1”</summary>
        private static string OwnerPath(Transaction tr, Database db, DBObject obj)
        {
            var parts = new List<string>();
            DBObject cur = obj;
            for (int i = 0; i < 8; i++)
            {
                if (cur.OwnerId.IsNull) break;
                DBObject owner = tr.GetObject(cur.OwnerId, OpenMode.ForRead, false);
                if (owner is DBDictionary dict)
                {
                    string key = null;
                    try
                    {
                        key = dict.NameAt(cur.ObjectId);
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception)
                    {
                    }
                    if (!string.IsNullOrEmpty(key)) parts.Add(key);
                    if (owner.ObjectId == db.NamedObjectsDictionaryId) break;
                    cur = owner;
                    continue;
                }
                if (owner is SymbolTableRecord rec)
                {
                    parts.Add($"{TypeNameOf(owner.ObjectId)} {rec.Name} 的扩展数据");
                    break;
                }
                if (owner is SymbolTable) break;
                parts.Add($"{TypeNameOf(owner.ObjectId)} 的扩展数据");
                break;
            }
            parts.Reverse();
            return parts.Count == 0 ? "（无所属）" : string.Join(" / ", parts);
        }

        private static readonly Dictionary<string, string> TypeNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LINE", "直线" }, { "LWPOLYLINE", "多段线" }, { "POLYLINE", "多段线（旧式）" }, { "VERTEX", "多段线顶点" },
            { "CIRCLE", "圆" }, { "ARC", "圆弧" }, { "ELLIPSE", "椭圆" }, { "SPLINE", "样条曲线" }, { "POINT", "点" },
            { "INSERT", "块参照" }, { "ATTRIB", "属性" }, { "ATTDEF", "属性定义" }, { "TEXT", "单行文字" }, { "MTEXT", "多行文字" },
            { "DIMENSION", "标注" }, { "LEADER", "引线" }, { "MULTILEADER", "多重引线" }, { "HATCH", "填充" },
            { "SOLID", "二维填充" }, { "3DSOLID", "三维实体" }, { "REGION", "面域" }, { "ACAD_TABLE", "表格" },
            { "IMAGE", "光栅图像" }, { "WIPEOUT", "区域覆盖" }, { "VIEWPORT", "视口" }, { "XLINE", "构造线" }, { "RAY", "射线" },
            { "MLINE", "多线" }, { "3DFACE", "三维面" }, { "SURFACE", "曲面" }, { "MESH", "网格" },
            { "XRECORD", "扩展记录" }, { "DICTIONARY", "字典" }, { "ACDBDICTIONARYWDFLT", "字典" },
            { "LAYER_FILTER", "图层过滤器" }, { "LAYER_INDEX", "图层索引" }, { "GROUP", "编组" }, { "LAYOUT", "布局" },
            { "DIMSTYLE", "标注样式" }, { "MLEADERSTYLE", "多重引线样式" }, { "TABLESTYLE", "表格样式" }, { "BLOCK_RECORD", "块定义" },
            { "SPATIAL_FILTER", "裁剪边界" }, { "SPATIAL_INDEX", "空间索引" }, { "SORTENTSTABLE", "绘图次序表" },
        };

        public static string TypeNameOf(ObjectId id)
        {
            string dxf = id.ObjectClass?.DxfName ?? "";
            if (dxf.StartsWith("DIMENSION", StringComparison.OrdinalIgnoreCase)) dxf = "DIMENSION";
            if (TypeNames.TryGetValue(dxf, out string name)) return name;
            return string.IsNullOrEmpty(dxf) ? id.ObjectClass?.Name ?? "未知对象" : dxf;
        }

        // ---------------------------------------------------------------- 突出显示

        /// <summary>
        /// 计算要在图中选中的图元，按所在空间（模型 / 布局）分组：
        /// 空间中的图元取其顶层图元；块定义里的图元取（逐层向上）放在空间里的块参照或标注。
        /// </summary>
        public static Dictionary<ObjectId, HashSet<ObjectId>> HighlightTargets(Database db, IEnumerable<LayerReference> refs)
        {
            var bySpace = new Dictionary<ObjectId, HashSet<ObjectId>>();
            void Add(ObjectId space, ObjectId ent)
            {
                if (!bySpace.TryGetValue(space, out HashSet<ObjectId> set)) bySpace[space] = set = new HashSet<ObjectId>();
                set.Add(ent);
            }

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                Dictionary<ObjectId, List<ObjectId>> dimensionsByBlock = null;
                var blockCache = new Dictionary<ObjectId, List<KeyValuePair<ObjectId, ObjectId>>>();
                foreach (LayerReference r in refs)
                {
                    if (!r.TopEntityId.IsNull && !r.SpaceId.IsNull)
                    {
                        Add(r.SpaceId, r.TopEntityId);
                    }
                    else if (!r.BlockId.IsNull)
                    {
                        if (dimensionsByBlock == null) dimensionsByBlock = DimensionsByBlock(tr, db);
                        foreach (KeyValuePair<ObjectId, ObjectId> kv in TopLevelContainers(tr, r.BlockId, dimensionsByBlock, blockCache, new HashSet<ObjectId>()))
                            Add(kv.Key, kv.Value);
                    }
                }
                tr.Commit();
            }
            return bySpace;
        }

        private static Dictionary<ObjectId, List<ObjectId>> DimensionsByBlock(Transaction tr, Database db)
        {
            var map = new Dictionary<ObjectId, List<ObjectId>>();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;
                foreach (ObjectId id in btr)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Dimension dim) || dim.DimBlockId.IsNull) continue;
                    if (!map.TryGetValue(dim.DimBlockId, out List<ObjectId> list)) map[dim.DimBlockId] = list = new List<ObjectId>();
                    list.Add(id);
                }
            }
            return map;
        }

        /// <summary>块定义在空间中的容器（空间 → 图元）</summary>
        private static List<KeyValuePair<ObjectId, ObjectId>> TopLevelContainers(
            Transaction tr, ObjectId blockId, Dictionary<ObjectId, List<ObjectId>> dimensionsByBlock,
            Dictionary<ObjectId, List<KeyValuePair<ObjectId, ObjectId>>> cache, HashSet<ObjectId> visiting)
        {
            if (cache.TryGetValue(blockId, out List<KeyValuePair<ObjectId, ObjectId>> cached)) return cached;
            var list = new List<KeyValuePair<ObjectId, ObjectId>>();
            if (!visiting.Add(blockId)) return list;

            var btr = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
            var containers = new List<ObjectId>();
            containers.AddRange(btr.GetBlockReferenceIds(true, false).Cast<ObjectId>());
            if (dimensionsByBlock.TryGetValue(blockId, out List<ObjectId> dims)) containers.AddRange(dims);
            if (btr.IsDynamicBlock)
            {
                foreach (ObjectId anon in btr.GetAnonymousBlockIds())
                    list.AddRange(TopLevelContainers(tr, anon, dimensionsByBlock, cache, visiting));
            }

            foreach (ObjectId c in containers)
            {
                if (c.IsErased) continue;
                DBObject ent = tr.GetObject(c, OpenMode.ForRead, false);
                if (!(tr.GetObject(ent.OwnerId, OpenMode.ForRead, false) is BlockTableRecord owner)) continue;
                if (owner.IsLayout) list.Add(new KeyValuePair<ObjectId, ObjectId>(owner.ObjectId, c));
                else list.AddRange(TopLevelContainers(tr, owner.ObjectId, dimensionsByBlock, cache, visiting));
            }

            cache[blockId] = list;
            return list;
        }

        /// <summary>
        /// 选中并缩放到这些图元。分布在多个空间时优先当前空间，否则切换到图元最多的空间。
        /// 返回选中的数量和所在空间名称。
        /// </summary>
        public static int Highlight(Document doc, Dictionary<ObjectId, HashSet<ObjectId>> bySpace, out string spaceName)
        {
            spaceName = null;
            Database db = doc.Database;
            Editor ed = doc.Editor;
            if (bySpace.Count == 0) return 0;

            ObjectId space = bySpace.ContainsKey(db.CurrentSpaceId)
                ? db.CurrentSpaceId
                : bySpace.OrderByDescending(kv => kv.Value.Count).First().Key;
            ObjectId[] ids = bySpace[space].ToArray();

            using (doc.LockDocument())
            {
                string layoutName;
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var btr = (BlockTableRecord)tr.GetObject(space, OpenMode.ForRead);
                    spaceName = SpaceName(tr, btr);
                    layoutName = ((Layout)tr.GetObject(btr.LayoutId, OpenMode.ForRead)).LayoutName;
                    tr.Commit();
                }
                if (space != db.CurrentSpaceId && LayoutManager.Current.CurrentLayout != layoutName)
                    LayoutManager.Current.CurrentLayout = layoutName;
                if (!db.TileMode && db.CurrentSpaceId != space) ed.SwitchToPaperSpace();

                Extents3d? ext = null;
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (ObjectId id in ids)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                        try
                        {
                            Extents3d e = ent.GeometricExtents;
                            if (ext == null) ext = e;
                            else
                            {
                                Extents3d u = ext.Value;
                                u.AddExtents(e);
                                ext = u;
                            }
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception)
                        {
                            // 没有几何范围的对象（如空文字）
                        }
                    }
                    tr.Commit();
                }

                if (ext != null) ZoomTo(ed, ext.Value);
                ed.SetImpliedSelection(ids);
                ed.UpdateScreen();
            }
            return ids.Length;
        }

        private static void ZoomTo(Editor ed, Extents3d ext)
        {
            using (ViewTableRecord view = ed.GetCurrentView())
            {
                Matrix3d worldToEye =
                    (Matrix3d.Rotation(-view.ViewTwist, view.ViewDirection, view.Target) *
                     Matrix3d.Displacement(view.Target - Point3d.Origin) *
                     Matrix3d.PlaneToWorld(view.ViewDirection)).Inverse();
                ext.TransformBy(worldToEye);

                double w = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, 1e-6);
                double h = Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, 1e-6);
                double ratio = view.Width / view.Height;
                if (w / h > ratio) h = w / ratio;
                else w = h * ratio;

                view.CenterPoint = new Point2d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2);
                view.Width = w * 1.2;
                view.Height = h * 1.2;
                ed.SetCurrentView(view);
            }
        }

        // ---------------------------------------------------------------- 引用截获

        /// <summary>只记录对象写出的对象指针，其余数据丢弃</summary>
        private sealed class ReferenceFiler : DwgFiler
        {
            private ErrorStatus _status = ErrorStatus.OK;

            /// <summary>被引用对象 → 是否硬引用</summary>
            public Dictionary<ObjectId, bool> References { get; } = new Dictionary<ObjectId, bool>();

            public void Clear() => References.Clear();

            private void Record(ObjectId id, bool hard)
            {
                if (id.IsNull) return;
                References[id] = hard || (References.TryGetValue(id, out bool h) && h);
            }

            public override ErrorStatus FilerStatus { get => _status; set => _status = value; }
            public override FilerType FilerType => FilerType.CopyFiler;
            public override long Position => 0;
            public override void ResetFilerStatus() => _status = ErrorStatus.OK;
            public override void Seek(long offset, int method) { }

            public override void WriteHardOwnershipId(ObjectId value) => Record(value, true);
            public override void WriteHardPointerId(ObjectId value) => Record(value, true);
            public override void WriteSoftOwnershipId(ObjectId value) => Record(value, false);
            public override void WriteSoftPointerId(ObjectId value) => Record(value, false);

            public override void WriteAddress(IntPtr value) { }
            public override void WriteBinaryChunk(byte[] chunk) { }
            public override void WriteBoolean(bool value) { }
            public override void WriteByte(byte value) { }
            public override void WriteBytes(byte[] value) { }
            public override void WriteDouble(double value) { }
            public override void WriteHandle(Handle handle) { }
            public override void WriteInt16(short value) { }
            public override void WriteInt32(int value) { }
            public override void WriteInt64(long value) { }
            public override void WritePoint2d(Point2d value) { }
            public override void WritePoint3d(Point3d value) { }
            public override void WriteScale3d(Scale3d value) { }
            public override void WriteString(string value) { }
            public override void WriteUInt16(ushort value) { }
            public override void WriteUInt32(uint value) { }
            public override void WriteUInt64(ulong value) { }
            public override void WriteVector2d(Vector2d value) { }
            public override void WriteVector3d(Vector3d value) { }

            public override IntPtr ReadAddress() => IntPtr.Zero;
            public override byte[] ReadBinaryChunk() => new byte[0];
            public override bool ReadBoolean() => false;
            public override byte ReadByte() => 0;
            public override void ReadBytes(byte[] value) { }
            public override double ReadDouble() => 0;
            public override Handle ReadHandle() => new Handle();
            public override ObjectId ReadHardOwnershipId() => ObjectId.Null;
            public override ObjectId ReadHardPointerId() => ObjectId.Null;
            public override short ReadInt16() => 0;
            public override int ReadInt32() => 0;
            public override long ReadInt64() => 0;
            public override Point2d ReadPoint2d() => Point2d.Origin;
            public override Point3d ReadPoint3d() => Point3d.Origin;
            public override Scale3d ReadScale3d() => new Scale3d();
            public override ObjectId ReadSoftOwnershipId() => ObjectId.Null;
            public override ObjectId ReadSoftPointerId() => ObjectId.Null;
            public override string ReadString() => "";
            public override ushort ReadUInt16() => 0;
            public override uint ReadUInt32() => 0;
            public override ulong ReadUInt64() => 0;
            public override Vector2d ReadVector2d() => new Vector2d();
            public override Vector3d ReadVector3d() => new Vector3d();
        }
    }
}
