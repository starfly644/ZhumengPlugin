using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>一次标注命令所用的样式、比例和图层</summary>
    public sealed class DimContext
    {
        public ObjectId StyleId { get; set; }
        public double Scale { get; set; }
        public string LayerName { get; set; }

        public string Hint => $"比例 {DrawingScaleService.Format(Scale)}，图层 {LayerName}";

        /// <summary>纸面毫米 → 图纸单位</summary>
        public double Paper(double mm) => mm * Scale;

        /// <summary>点重合判断容差（1:100 时 0.5 图纸单位）</summary>
        public double MergeTol => 0.005 * Scale;
    }

    /// <summary>标注命令公用：准备样式 / 图层，在一个事务里批量生成或替换尺寸</summary>
    public static class DimFactory
    {
        public static bool Prepare(Document doc, out DimContext ctx)
        {
            ctx = null;
            if (!PrepareStyle(doc, out ObjectId styleId, out double scale)) return false;
            ctx = new DimContext { StyleId = styleId, Scale = scale, LayerName = ResolveLayerName(doc.Database) };
            return true;
        }

        private static bool PrepareStyle(Document doc, out ObjectId styleId, out double scale)
        {
            styleId = ObjectId.Null;
            double currentScale = DrawingScaleService.GetScale(doc.Database);
            scale = currentScale;
            DimSettings settings = DimSettingsStore.Current;
            if (!settings.ForceZhuMengStyle)
            {
                styleId = doc.Database.Dimstyle;
                return true;
            }

            ObjectId id = ObjectId.Null;
            if (!DialogHelper.Try(() =>
            {
                CadContext.RunLocked(d =>
                {
                    using (Transaction tr = d.Database.TransactionManager.StartTransaction())
                    {
                        id = DimStyleService.Ensure(tr, d.Database, settings, currentScale);
                        DimStyleService.SetCurrent(tr, d.Database, id);
                        tr.Commit();
                    }
                });
            })) return false;
            styleId = id;
            return !styleId.IsNull;
        }

        public static RotatedDimension Rotated(Point3d x1, Point3d x2, Point3d dimLine, double rotation, Vector3d normal) =>
            new RotatedDimension
            {
                XLine1Point = x1,
                XLine2Point = x2,
                DimLinePoint = dimLine,
                Rotation = rotation,
                Normal = normal,
            };

        public static AlignedDimension Aligned(Point3d x1, Point3d x2, Point3d dimLine, Vector3d normal) =>
            new AlignedDimension
            {
                XLine1Point = x1,
                XLine2Point = x2,
                DimLinePoint = dimLine,
                Normal = normal,
            };

        /// <summary>在已开的事务里设默认值、样式、图层并加入当前空间</summary>
        public static ObjectId Append(Transaction tr, Database db, DimContext ctx, Dimension dim)
        {
            ObjectId layerId = EnsureDimLayer(tr, db, ctx.LayerName);
            dim.SetDatabaseDefaults(db);
            if (!ctx.StyleId.IsNull) dim.DimensionStyle = ctx.StyleId;
            dim.LayerId = layerId;
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            ObjectId id = space.AppendEntity(dim);
            tr.AddNewlyCreatedDBObject(dim, true);
            return id;
        }

        /// <summary>一个事务里删除 erase 并生成 dims；失败时整体回滚并返回 null</summary>
        public static List<ObjectId> Commit(DimContext ctx, IEnumerable<Dimension> dims, IEnumerable<ObjectId> erase = null)
        {
            List<Dimension> list = dims.ToList();
            List<ObjectId> eraseList = erase?.ToList();
            List<ObjectId> ids = null;
            bool ok = DialogHelper.Try(() =>
            {
                CadContext.RunLocked(doc =>
                {
                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        if (eraseList != null)
                        {
                            foreach (ObjectId id in eraseList)
                            {
                                if (id.IsNull || id.IsErased || id.Database != doc.Database) continue;
                                tr.GetObject(id, OpenMode.ForWrite, false, true).Erase();
                            }
                        }
                        var result = new List<ObjectId>();
                        foreach (Dimension d in list) result.Add(Append(tr, doc.Database, ctx, d));
                        tr.Commit();
                        ids = result;
                    }
                });
            });
            if (!ok)
            {
                foreach (Dimension d in list)
                    if (d.ObjectId.IsNull) d.Dispose();
            }
            return ok ? ids : null;
        }

        public static ObjectId CommitOne(DimContext ctx, Dimension dim)
        {
            List<ObjectId> ids = Commit(ctx, new[] { dim });
            return ids == null || ids.Count == 0 ? ObjectId.Null : ids[0];
        }

        public static string ResolveLayerName(Database db)
        {
            DimSettings settings = DimSettingsStore.Current;
            string currentName;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                currentName = ((LayerTableRecord)tr.GetObject(db.Clayer, OpenMode.ForRead)).Name;
                tr.Commit();
            }

            if (IsBzLayer(currentName)) return currentName;
            if (!string.IsNullOrWhiteSpace(settings.LayerName)) return settings.LayerName.Trim();

            LayerSpec firstBz = LayerStandardStore.Current.Layers
                .Find(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) && LayerNameParts.SameText(p.Group, "BZ"));
            return firstBz?.Name ?? "LAY-BZ-外框";
        }

        private static bool IsBzLayer(string name) =>
            LayerNameParts.TryParse(name, out LayerNameParts p) && LayerNameParts.SameText(p.Group, "BZ");

        public static ObjectId EnsureDimLayer(Transaction tr, Database db, string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return db.Clayer;
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return lt[layerName];

            LayerSpec spec = LayerStandardStore.Current.Find(layerName);
            if (spec != null)
            {
                ObjectId id = CadLayerHelper.EnsureLayer(tr, db, layerName, spec.ColorIndex, spec.Linetype);
                var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                LayerService.ApplySpec(tr, db, layer, spec);
                return id;
            }
            return LayerPrompt.EnsureLayer(tr, db, layerName);
        }
    }
}
