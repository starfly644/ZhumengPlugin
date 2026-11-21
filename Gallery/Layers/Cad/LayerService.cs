using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Cad
{
    public class LayerApplyResult
    {
        public int Changed { get; set; }
        /// <summary>因为是当前图层而无法冻结的图层名</summary>
        public string SkippedCurrent { get; set; }
    }

    public class LayerDeleteCheck
    {
        /// <summary>要删除的图层中上面有对象的</summary>
        public List<string> WithObjects { get; set; } = new List<string>();
        /// <summary>要删除的图层中包含当前图层时为其名称</summary>
        public string Current { get; set; }
    }

    public class LayerDeleteResult
    {
        public int Deleted { get; set; }
        public int MovedObjects { get; set; }
        /// <summary>未删除的图层名及原因</summary>
        public List<KeyValuePair<string, string>> Skipped { get; } = new List<KeyValuePair<string, string>>();
    }

    /// <summary>
    /// 图层读写。面板处于应用程序上下文，修改都通过 CadContext.RunLocked 加锁执行；
    /// 只有需要选择对象的 SetCurrentByPick 走命令上下文。
    /// </summary>
    public static class LayerService
    {
        // ---------------------------------------------------------------- 读取

        public static List<LayerInfo> GetLayers(Database db)
        {
            var list = new List<LayerInfo>();
            if (db == null) return list;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                try
                {
                    lt.GenerateUsageData();
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    // 个别图纸会失败，此时“是否使用”以 IsUsed 的默认值为准
                }
                ObjectId current = db.Clayer;
                foreach (ObjectId id in lt)
                {
                    var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (layer.IsDependent || layer.IsErased) continue;

                    var ltr = layer.LinetypeObjectId.IsNull ? null : tr.GetObject(layer.LinetypeObjectId, OpenMode.ForRead) as LinetypeTableRecord;
                    list.Add(new LayerInfo
                    {
                        Id = id,
                        Name = layer.Name,
                        IsOff = layer.IsOff,
                        IsFrozen = layer.IsFrozen,
                        IsLocked = layer.IsLocked,
                        IsPlottable = layer.IsPlottable,
                        Color = layer.Color,
                        Linetype = ltr?.Name ?? "Continuous",
                        LinetypeId = layer.LinetypeObjectId,
                        LineWeight = (int)layer.LineWeight,
                        Transparency = ToPercent(layer.Transparency),
                        VpFreeze = layer.ViewportVisibilityDefault,
                        Description = layer.Description,
                        IsCurrent = id == current,
                        IsUsed = id == current || SafeIsUsed(layer),
                    });
                }
                tr.Commit();
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        private static bool SafeIsUsed(LayerTableRecord layer)
        {
            if (layer.Name == "0" || layer.Name.Equals("Defpoints", StringComparison.OrdinalIgnoreCase)) return true;
            try
            {
                return layer.IsUsed;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                return true;
            }
        }

        public static int ToPercent(Transparency t)
        {
            if (!t.IsByAlpha) return 0;
            return (int)Math.Round((255 - t.Alpha) * 100.0 / 255);
        }

        public static Transparency FromPercent(int percent)
        {
            percent = Math.Max(0, Math.Min(90, percent));
            return new Transparency((byte)Math.Round(255 * (100 - percent) / 100.0));
        }

        // ---------------------------------------------------------------- 批量修改

        /// <summary>
        /// 在一个事务里对 ids 中的图层执行 change。freezes=true 表示本次修改会冻结图层：当前图层自动跳过。
        /// regen=true 时修改后重生成（冻结 / 解冻 / 新视口冻结需要）。
        /// </summary>
        public static LayerApplyResult Apply(IEnumerable<ObjectId> ids, Action<LayerTableRecord> change, bool freezes = false, bool regen = false)
        {
            var result = new LayerApplyResult();
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId id in ids.Distinct())
                    {
                        if (id.IsNull || id.IsErased || id.Database != db) continue;
                        var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                        if (freezes && id == db.Clayer)
                        {
                            result.SkippedCurrent = layer.Name;
                            continue;
                        }
                        change(layer);
                        result.Changed++;
                    }
                    tr.Commit();
                }
                if (regen && result.Changed > 0) doc.Editor.Regen();
            });
            return result;
        }

        public static void SetColor(IEnumerable<ObjectId> ids, Color color) => Apply(ids, l => l.Color = color);

        public static void SetLinetype(IEnumerable<ObjectId> ids, ObjectId linetypeId) => Apply(ids, l => l.LinetypeObjectId = linetypeId);

        public static void SetLineWeight(IEnumerable<ObjectId> ids, LineWeight lw) => Apply(ids, l => l.LineWeight = lw);

        public static void SetTransparency(IEnumerable<ObjectId> ids, int percent)
        {
            Transparency t = FromPercent(percent);
            Apply(ids, l => l.Transparency = t);
        }

        public static void SetDescription(IEnumerable<ObjectId> ids, string description) =>
            Apply(ids, l => l.Description = description ?? "");

        /// <summary>只显示 keep 中的图层（其余关闭）；当前图层不在其中时，把第一个改为当前</summary>
        public static void Isolate(ICollection<ObjectId> keep)
        {
            if (keep.Count == 0) return;
            var keepSet = new HashSet<ObjectId>(keep);
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    foreach (ObjectId id in lt)
                    {
                        var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (layer.IsDependent) continue;
                        bool off = !keepSet.Contains(id);
                        if (layer.IsOff == off && (off || !layer.IsFrozen)) continue;
                        layer.UpgradeOpen();
                        layer.IsOff = off;
                        if (!off && layer.IsFrozen) layer.IsFrozen = false;
                    }
                    if (!keepSet.Contains(db.Clayer)) db.Clayer = keep.First();
                    tr.Commit();
                }
                doc.Editor.Regen();
            });
        }

        // ---------------------------------------------------------------- 新建 / 当前图层

        /// <summary>按规格设置图层属性（说明为空时保留原说明）</summary>
        public static void ApplySpec(Transaction tr, Database db, LayerTableRecord layer, LayerSpec spec)
        {
            layer.Color = Color.FromColorIndex(ColorMethod.ByAci, spec.ColorIndex <= 0 || spec.ColorIndex > 255 ? (short)7 : spec.ColorIndex);
            ObjectId ltId = CadLayerHelper.EnsureLinetype(tr, db, spec.Linetype);
            if (!ltId.IsNull) layer.LinetypeObjectId = ltId;
            layer.LineWeight = ToLineWeight(spec.LineWeight);
            layer.Transparency = FromPercent(spec.Transparency);
            layer.IsPlottable = spec.Plottable;
            layer.ViewportVisibilityDefault = spec.VpFreeze;
            if (!string.IsNullOrWhiteSpace(spec.Description)) layer.Description = spec.Description;
        }

        public static LineWeight ToLineWeight(int value) =>
            Enum.IsDefined(typeof(LineWeight), value) ? (LineWeight)value : LineWeight.ByLineWeightDefault;

        /// <summary>创建图层（已存在时不改属性），返回新建的数量</summary>
        public static int Create(IEnumerable<LayerSpec> specs, string setCurrentName)
        {
            int created = 0;
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    foreach (LayerSpec spec in specs)
                    {
                        if (lt.Has(spec.Name)) continue;
                        var layer = new LayerTableRecord { Name = spec.Name };
                        if (!lt.IsWriteEnabled) lt.UpgradeOpen();
                        lt.Add(layer);
                        tr.AddNewlyCreatedDBObject(layer, true);
                        // Description 存在 XData 里，图层必须先进数据库，否则 eNoDatabase
                        ApplySpec(tr, db, layer, spec);
                        created++;
                    }
                    if (!string.IsNullOrEmpty(setCurrentName) && lt.Has(setCurrentName))
                        MakeCurrent(tr, db, lt[setCurrentName]);
                    tr.Commit();
                }
            });
            return created;
        }

        public static void SetCurrent(ObjectId id)
        {
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                if (id.IsNull || id.Database != db) return;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    MakeCurrent(tr, db, id);
                    tr.Commit();
                }
            });
        }

        /// <summary>冻结的图层不能置为当前，先解冻；关闭的图层顺便打开</summary>
        private static void MakeCurrent(Transaction tr, Database db, ObjectId id)
        {
            var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
            if (layer.IsFrozen || layer.IsOff)
            {
                layer.UpgradeOpen();
                layer.IsFrozen = false;
                layer.IsOff = false;
            }
            db.Clayer = id;
        }

        /// <summary>选择一个对象，把它所在的图层置为当前（会切到命令上下文）</summary>
        public static void SetCurrentByPick()
        {
            CadContext.RunInCommandContext(doc =>
            {
                Editor ed = doc.Editor;
                PromptEntityResult res = ed.GetEntity("\n选择对象，将其所在图层置为当前: ");
                if (res.Status != PromptStatus.OK) return;

                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var ent = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                    MakeCurrent(tr, db, ent.LayerId);
                    tr.Commit();
                    ed.WriteMessage($"\n[图层] 当前图层：{ent.Layer}");
                }
            });
        }

        // ---------------------------------------------------------------- 删除

        /// <summary>删除前的检查：哪些图层上有对象、是否包含当前图层</summary>
        public static LayerDeleteCheck CheckDelete(IEnumerable<ObjectId> ids)
        {
            return CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                var check = new LayerDeleteCheck();
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    Dictionary<ObjectId, string> candidates = DeleteCandidates(tr, db, ids, null);
                    HashSet<ObjectId> used = LayersWithEntities(tr, db, new HashSet<ObjectId>(candidates.Keys));
                    check.WithObjects = candidates.Where(kv => used.Contains(kv.Key)).Select(kv => kv.Value).ToList();
                    if (candidates.TryGetValue(db.Clayer, out string current)) check.Current = current;
                    tr.Commit();
                }
                return check;
            });
        }

        /// <summary>
        /// 删除图层。mergeTo 不为空时先把这些图层上的对象（含块定义内、属性）移到该图层；
        /// newCurrent 不为空且要删除当前图层时，先切换当前图层。
        /// 仍被引用的图层由 Database.Purge 判断后跳过，并用 LayerReferenceFinder 查出引用者作为原因。
        /// </summary>
        public static LayerDeleteResult Delete(IEnumerable<ObjectId> ids, ObjectId mergeTo, ObjectId newCurrent)
        {
            var result = new LayerDeleteResult();
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                Dictionary<ObjectId, string> candidates;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    candidates = DeleteCandidates(tr, db, ids, result.Skipped);
                    candidates.Remove(mergeTo);
                    candidates.Remove(newCurrent);

                    if (candidates.TryGetValue(db.Clayer, out string current))
                    {
                        if (newCurrent.IsNull || newCurrent.IsErased)
                        {
                            result.Skipped.Add(new KeyValuePair<string, string>(current, "当前图层"));
                            candidates.Remove(db.Clayer);
                        }
                        else
                        {
                            MakeCurrent(tr, db, newCurrent);
                        }
                    }

                    if (!mergeTo.IsNull && !mergeTo.IsErased && candidates.Count > 0)
                        result.MovedObjects = MoveEntities(tr, db, new HashSet<ObjectId>(candidates.Keys), mergeTo);
                    tr.Commit();
                }

                var blocked = new Dictionary<ObjectId, string>();
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var purgeable = new ObjectIdCollection(candidates.Keys.ToArray());
                    db.Purge(purgeable);
                    foreach (KeyValuePair<ObjectId, string> kv in candidates)
                    {
                        if (!purgeable.Contains(kv.Key))
                        {
                            blocked.Add(kv.Key, kv.Value);
                            continue;
                        }
                        tr.GetObject(kv.Key, OpenMode.ForWrite).Erase();
                        result.Deleted++;
                    }
                    tr.Commit();
                }

                if (blocked.Count > 0)
                {
                    Dictionary<ObjectId, List<LayerReference>> refs = LayerReferenceFinder.Find(db, blocked.Keys);
                    foreach (KeyValuePair<ObjectId, string> kv in blocked)
                        result.Skipped.Add(new KeyValuePair<string, string>(kv.Value, LayerReferenceFinder.BlockReason(refs[kv.Key])));
                }

                if (result.MovedObjects > 0) doc.Editor.Regen();
            });
            return result;
        }

        /// <summary>可以删除的图层（id → 名称）；系统图层、外部参照图层记入 skipped</summary>
        private static Dictionary<ObjectId, string> DeleteCandidates(Transaction tr, Database db, IEnumerable<ObjectId> ids,
                                                                     List<KeyValuePair<string, string>> skipped)
        {
            var candidates = new Dictionary<ObjectId, string>();
            foreach (ObjectId id in ids.Distinct())
            {
                if (id.IsNull || id.IsErased || id.Database != db) continue;
                var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                string reason = LayerStandard.IsSystemLayer(layer.Name) ? "系统图层" : layer.IsDependent ? "外部参照图层" : null;
                if (reason == null) candidates[id] = layer.Name;
                else skipped?.Add(new KeyValuePair<string, string>(layer.Name, reason));
            }
            return candidates;
        }

        private static readonly Autodesk.AutoCAD.Runtime.RXClass BlockReferenceClass =
            Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(BlockReference));

        /// <summary>遍历模型空间、布局和所有块定义（外部参照除外）中的图元，包括块参照上的属性</summary>
        private static IEnumerable<ObjectId> AllEntityIds(Transaction tr, Database db)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;
                foreach (ObjectId id in btr)
                {
                    yield return id;
                    if (id.ObjectClass.IsDerivedFrom(BlockReferenceClass))
                    {
                        var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                        foreach (ObjectId attId in br.AttributeCollection) yield return attId;
                    }
                }
            }
        }

        private static HashSet<ObjectId> LayersWithEntities(Transaction tr, Database db, HashSet<ObjectId> layers)
        {
            var used = new HashSet<ObjectId>();
            if (layers.Count == 0) return used;
            foreach (ObjectId id in AllEntityIds(tr, db))
            {
                if (tr.GetObject(id, OpenMode.ForRead) is Entity ent && layers.Contains(ent.LayerId)) used.Add(ent.LayerId);
                if (used.Count == layers.Count) break;
            }
            return used;
        }

        private static int MoveEntities(Transaction tr, Database db, HashSet<ObjectId> fromLayers, ObjectId target)
        {
            int n = 0;
            foreach (ObjectId id in AllEntityIds(tr, db).ToList())
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent) || !fromLayers.Contains(ent.LayerId)) continue;
                // 锁定图层上的对象也要能改，强制打开
                ent = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                ent.LayerId = target;
                n++;
            }
            return n;
        }

        /// <summary>
        /// 选择对象并改到指定图层（会切到命令上下文）。已有预选对象时直接使用。
        /// 锁定图层上的对象不会被选中，因此不会被修改。
        /// </summary>
        public static void MoveSelectionToLayer(ObjectId layerId)
        {
            CadContext.RunInCommandContext(doc =>
            {
                Editor ed = doc.Editor;
                Database db = doc.Database;
                if (layerId.IsNull || layerId.IsErased || layerId.Database != db) return;

                string layerName;
                bool hidden;
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var layer = (LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead);
                    layerName = layer.Name;
                    hidden = layer.IsOff || layer.IsFrozen;
                    tr.Commit();
                }

                PromptSelectionResult res = ed.SelectImplied();
                if (res.Status != PromptStatus.OK || res.Value == null || res.Value.Count == 0)
                {
                    var opts = new PromptSelectionOptions { MessageForAdding = $"\n选择要改到图层“{layerName}”的对象: " };
                    res = ed.GetSelection(opts);
                }
                if (res.Status != PromptStatus.OK) return;

                int n = ChangeLayer(db, res.Value.GetObjectIds(), layerId);
                ed.SetImpliedSelection(new ObjectId[0]);
                ed.WriteMessage($"\n[图层] 已将 {n} 个对象改到图层：{layerName}" +
                                (hidden ? "（该图层已关闭或冻结，对象将不可见）" : ""));
            });
        }

        /// <summary>把对象改到指定图层，返回实际修改的数量（调用方负责文档锁）</summary>
        public static int ChangeLayer(Database db, IEnumerable<ObjectId> ids, ObjectId layerId)
        {
            int n = 0;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent) || ent.LayerId == layerId) continue;
                    ent.UpgradeOpen();
                    ent.LayerId = layerId;
                    n++;
                }
                tr.Commit();
            }
            return n;
        }

        /// <summary>按 旧名→新名 改图纸中的图层名；新名已存在的跳过，返回改名数量和被跳过的旧名</summary>
        public static int Rename(IDictionary<string, string> renames, out List<string> conflicts)
        {
            int n = 0;
            var skipped = new List<string>();
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    // 先全部改成临时名再改成目标名，支持两个图层互换名称
                    var pending = new List<Tuple<LayerTableRecord, string>>();
                    foreach (KeyValuePair<string, string> kv in renames)
                    {
                        if (!lt.Has(kv.Key) || string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase)) continue;
                        bool targetFree = !lt.Has(kv.Value) || renames.ContainsKey(kv.Value);
                        if (!targetFree || !CadLayerHelper.IsValidName(kv.Value))
                        {
                            skipped.Add(kv.Key);
                            continue;
                        }
                        var layer = (LayerTableRecord)tr.GetObject(lt[kv.Key], OpenMode.ForWrite);
                        layer.Name = "ZMTMP_" + Guid.NewGuid().ToString("N");
                        pending.Add(Tuple.Create(layer, kv.Value));
                    }
                    foreach (Tuple<LayerTableRecord, string> p in pending)
                    {
                        p.Item1.Name = p.Item2;
                        n++;
                    }
                    tr.Commit();
                }
            });
            conflicts = skipped;
            return n;
        }

        // ---------------------------------------------------------------- 标准

        /// <summary>补齐图纸中缺少的标准图层；statuses 不为空时只补这些状态前缀</summary>
        public static int EnsureStandardLayers(LayerStandard std, ICollection<string> statuses = null)
        {
            IEnumerable<LayerSpec> specs = std.Layers;
            if (statuses != null && statuses.Count > 0)
            {
                var set = new HashSet<string>(statuses, StringComparer.OrdinalIgnoreCase);
                specs = specs.Where(s => LayerNameParts.TryParse(s.Name, out LayerNameParts p) && set.Contains(p.Status));
            }
            return Create(specs.Where(s => CadLayerHelper.IsValidName(s.Name)).ToList(), null);
        }

        /// <summary>把选中图层的属性恢复为标准值，返回修改数量（不在标准中的跳过）</summary>
        public static int ApplyStandard(IEnumerable<LayerInfo> layers, LayerStandard std)
        {
            Dictionary<ObjectId, LayerSpec> map = layers
                .Select(l => new { l.Id, Spec = std.Find(l.Name) })
                .Where(x => x.Spec != null)
                .ToDictionary(x => x.Id, x => x.Spec);
            if (map.Count == 0) return 0;

            int n = 0;
            CadContext.RunLocked(doc =>
            {
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (KeyValuePair<ObjectId, LayerSpec> kv in map)
                    {
                        var layer = (LayerTableRecord)tr.GetObject(kv.Key, OpenMode.ForWrite);
                        ApplySpec(tr, db, layer, kv.Value);
                        n++;
                    }
                    tr.Commit();
                }
                doc.Editor.Regen();
            });
            return n;
        }
    }
}
