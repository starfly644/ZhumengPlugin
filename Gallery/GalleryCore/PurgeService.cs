using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    public enum PurgeKind
    {
        Block,
        Layer,
        Linetype,
        TextStyle,
        DimStyle,
        RegApp,
    }

    public class PurgeCandidate
    {
        public ObjectId Id { get; set; }
        public PurgeKind Kind { get; set; }
        public string Name { get; set; }
        public bool IsChecked { get; set; } = true;

        public string KindText
        {
            get
            {
                switch (Kind)
                {
                    case PurgeKind.Block: return "块";
                    case PurgeKind.Layer: return "图层";
                    case PurgeKind.Linetype: return "线型";
                    case PurgeKind.TextStyle: return "文字样式";
                    case PurgeKind.DimStyle: return "标注样式";
                    default: return "注册应用";
                }
            }
        }
    }

    public class PurgeReport
    {
        public Dictionary<PurgeKind, int> Counts { get; } = new Dictionary<PurgeKind, int>();
        public int Passes { get; set; }
        public int Failed { get; set; }
        public int Total => Counts.Values.Sum();

        public void Add(PurgeKind kind) => Counts[kind] = (Counts.TryGetValue(kind, out int n) ? n : 0) + 1;
    }

    /// <summary>
    /// PURGE 增强：列出可清理对象供用户勾选；执行后循环清理，
    /// 把因外层块删除而变成无引用的嵌套块、图层、线型一并清掉。
    /// </summary>
    public class PurgeService
    {
        private const int MaxPasses = 20;

        public List<PurgeCandidate> Collect(Database db, ISet<PurgeKind> kinds)
        {
            var result = new List<PurgeCandidate>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var all = new Dictionary<ObjectId, PurgeKind>();
                foreach (PurgeKind kind in kinds)
                    foreach (ObjectId id in TableIds(tr, db, kind)) all[id] = kind;

                var ids = new ObjectIdCollection(all.Keys.ToArray());
                db.Purge(ids);

                ISet<string> protectedNames = ProtectedNames(tr, db);
                foreach (ObjectId id in ids)
                {
                    var rec = (SymbolTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (protectedNames.Contains(KeyOf(all[id], rec.Name))) continue;
                    result.Add(new PurgeCandidate { Id = id, Kind = all[id], Name = rec.Name });
                }
                tr.Commit();
            }
            return result.OrderBy(c => c.Kind).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>删除勾选的对象；deep=true 时继续多轮清理同类对象直到没有可清理项。调用方需锁定文档。</summary>
        public PurgeReport Execute(Database db, IEnumerable<PurgeCandidate> selected, bool deep, ISet<PurgeKind> kinds)
        {
            var report = new PurgeReport();
            EraseAll(db, selected.ToList(), report);
            report.Passes = 1;

            while (deep && report.Passes < MaxPasses)
            {
                List<PurgeCandidate> next = Collect(db, kinds);
                if (next.Count == 0) break;

                int before = report.Total;
                EraseAll(db, next, report);
                report.Passes++;
                if (report.Total == before) break;
            }
            return report;
        }

        private static void EraseAll(Database db, List<PurgeCandidate> items, PurgeReport report)
        {
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (PurgeCandidate c in items)
                {
                    try
                    {
                        DBObject obj = tr.GetObject(c.Id, OpenMode.ForWrite, false, true);
                        obj.Erase();
                        report.Add(c.Kind);
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception)
                    {
                        report.Failed++;
                    }
                }
                tr.Commit();
            }
        }

        private static IEnumerable<ObjectId> TableIds(Transaction tr, Database db, PurgeKind kind)
        {
            switch (kind)
            {
                case PurgeKind.Block:
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    foreach (ObjectId id in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) continue;
                        yield return id;
                    }
                    yield break;
                case PurgeKind.Layer:
                    foreach (ObjectId id in Table(tr, db.LayerTableId)) yield return id;
                    yield break;
                case PurgeKind.Linetype:
                    foreach (ObjectId id in Table(tr, db.LinetypeTableId)) yield return id;
                    yield break;
                case PurgeKind.TextStyle:
                    foreach (ObjectId id in Table(tr, db.TextStyleTableId))
                    {
                        // 形文件（shape）也存放在文字样式表中，不参与清理
                        var ts = (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (!ts.IsShapeFile) yield return id;
                    }
                    yield break;
                case PurgeKind.DimStyle:
                    foreach (ObjectId id in Table(tr, db.DimStyleTableId)) yield return id;
                    yield break;
                case PurgeKind.RegApp:
                    foreach (ObjectId id in Table(tr, db.RegAppTableId)) yield return id;
                    yield break;
            }
        }

        private static IEnumerable<ObjectId> Table(Transaction tr, ObjectId tableId)
        {
            var table = (SymbolTable)tr.GetObject(tableId, OpenMode.ForRead);
            foreach (ObjectId id in table)
            {
                var rec = (SymbolTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!rec.IsDependent) yield return id;
            }
        }

        private static string KeyOf(PurgeKind kind, string name) => kind + "|" + name.ToUpperInvariant();

        /// <summary>系统对象与当前正在使用的样式不清理</summary>
        private static ISet<string> ProtectedNames(Transaction tr, Database db)
        {
            var set = new HashSet<string>
            {
                KeyOf(PurgeKind.Layer, "0"),
                KeyOf(PurgeKind.Layer, "Defpoints"),
                KeyOf(PurgeKind.Linetype, "ByLayer"),
                KeyOf(PurgeKind.Linetype, "ByBlock"),
                KeyOf(PurgeKind.Linetype, "Continuous"),
                KeyOf(PurgeKind.TextStyle, "Standard"),
                KeyOf(PurgeKind.DimStyle, "Standard"),
                KeyOf(PurgeKind.RegApp, "ACAD"),
            };

            void Protect(PurgeKind kind, ObjectId id)
            {
                if (id.IsNull || id.IsErased) return;
                set.Add(KeyOf(kind, ((SymbolTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name));
            }

            Protect(PurgeKind.Layer, db.Clayer);
            Protect(PurgeKind.Linetype, db.Celtype);
            Protect(PurgeKind.TextStyle, db.Textstyle);
            Protect(PurgeKind.DimStyle, db.Dimstyle);
            return set;
        }
    }
}
