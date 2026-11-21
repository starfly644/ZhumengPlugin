using System;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryDb;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    public class InsertOptions
    {
        public bool Explode { get; set; }
        public bool ForceByLayer { get; set; } = true;

        /// <summary>插入点（WCS）。有值时不再拖动放置、不询问旋转角，直接插在此处</summary>
        public Point3d? Position { get; set; }

        /// <summary>插入后图块沿 UCS X 方向的宽度，供连续插入时排开使用</summary>
        public double PlacedWidth { get; internal set; }
    }

    /// <summary>从图库插入图块：导入定义 → 套用图层规则 → Jig 放置 → 可选炸开</summary>
    public class BlockInsertService
    {
        private readonly BlockStore _store;
        private readonly BlockIndex _index;
        private readonly IGalleryRepository _repo;
        private readonly Func<Config> _config;

        public BlockInsertService(BlockStore store, BlockIndex index, IGalleryRepository repo, Func<Config> config)
        {
            _store = store;
            _index = index;
            _repo = repo;
            _config = config;
        }

        /// <summary>必须在命令上下文中调用（见 CadContext.RunInCommandContext）</summary>
        public bool Insert(Document doc, BlockItem item, InsertOptions options)
        {
            Editor ed = doc.Editor;
            Database db = doc.Database;
            Config cfg = _config();

            string dwg = _store.GetDwgFullPath(item);
            if (!File.Exists(dwg))
            {
                ed.WriteMessage($"\n[图库] 找不到图块文件：{dwg}");
                return false;
            }

            ObjectId defId = ImportDefinition(ed, db, item, dwg);
            if (defId.IsNull) return false;

            string layerName = _index.ResolveLayer(item, cfg);
            double scale = ComputeScale(item, db, cfg);
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                LayerRule rule = _index.FindLayerRule(layerName, cfg);
                CadLayerHelper.EnsureLayer(tr, db, layerName, rule?.ColorIndex ?? 7, rule?.Linetype);
                if (options.ForceByLayer) CadBlockHelper.NormalizeDefinitionToByLayer(tr, defId);

                var br = new BlockReference(Point3d.Origin, defId)
                {
                    ScaleFactors = new Scale3d(scale),
                    Layer = layerName,
                };
                if (options.ForceByLayer) CadBlockHelper.SetByLayer(br);
                br.TransformBy(ucs);

                if (options.Position.HasValue)
                {
                    br.Position = options.Position.Value;
                }
                else
                {
                    var jig = new BlockPlaceJig(br);
                    PromptResult placed = ed.Drag(jig);
                    if (placed.Status != PromptStatus.OK)
                    {
                        br.Dispose();
                        ed.WriteMessage("\n已取消");
                        return false;
                    }

                    double angle = PromptRotation(ed, br.Position, ucs);
                    if (double.IsNaN(angle))
                    {
                        br.Dispose();
                        ed.WriteMessage("\n已取消");
                        return false;
                    }
                    if (Math.Abs(angle) > 1e-12)
                        br.TransformBy(Matrix3d.Rotation(angle, ucs.CoordinateSystem3d.Zaxis, br.Position));
                }

                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                space.AppendEntity(br);
                tr.AddNewlyCreatedDBObject(br, true);
                CadBlockHelper.AddAttributes(tr, br, (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead));
                options.PlacedWidth = MeasureWidth(br, ucs);

                if (options.Explode) ExplodeInPlace(tr, space, br, layerName, options.ForceByLayer);

                tr.Commit();
            }

            _repo.AddRecentUse(item.Id, cfg.RecentLimit);
            ed.WriteMessage($"\n[图库] 已插入 {item.Name} | 图层:{layerName} | 比例:{scale:0.####}{(options.Explode ? " | 已炸开" : "")}");
            return true;
        }

        /// <summary>导入块定义，遇到同名块时在命令行询问处理方式</summary>
        private static ObjectId ImportDefinition(Editor ed, Database db, BlockItem item, string dwg)
        {
            string blockName = CadBlockHelper.SanitizeBlockName(item.Name);
            if (CadBlockHelper.FindBlock(db, blockName).IsNull)
                return CadBlockHelper.ImportBlockDefinition(db, dwg, blockName, true);

            string choice = CadSelectionHelper.GetKeyword(ed,
                $"\n图中已存在块 \"{blockName}\" [使用现有(U)/重定义(R)/重命名插入(N)] <U>: ", "U R N", "U");
            switch (choice)
            {
                case "U":
                    return CadBlockHelper.FindBlock(db, blockName);
                case "R":
                    return CadBlockHelper.ImportBlockDefinition(db, dwg, blockName, true);
                case "N":
                    string newName = CadBlockHelper.GetUniqueBlockName(db, blockName);
                    ed.WriteMessage($"\n以新名称 \"{newName}\" 插入");
                    return CadBlockHelper.ImportBlockDefinition(db, dwg, newName, true);
                default:
                    ed.WriteMessage("\n已取消");
                    return ObjectId.Null;
            }
        }

        /// <summary>块预设比例 × 图纸比例（仅对配置的前缀生效）× 单位换算</summary>
        public double ComputeScale(BlockItem item, Database db, Config cfg)
        {
            double scale = item.InsertScale > 0 ? item.InsertScale : 1.0;

            string prefix = _index.GetPrefix(item.CategoryId);
            bool applyDrawingScale = cfg.DrawingScalePrefixes != null &&
                cfg.DrawingScalePrefixes.Any(p => string.Equals(p, prefix, StringComparison.OrdinalIgnoreCase));
            if (applyDrawingScale) scale *= GetDrawingScale(db, cfg);

            var from = (UnitsValue)item.Units;
            UnitsValue to = db.Insunits;
            if (from != UnitsValue.Undefined && to != UnitsValue.Undefined && from != to)
                scale *= UnitsConverter.GetConversionFactor(from, to);

            return scale;
        }

        private static double GetDrawingScale(Database db, Config cfg)
        {
            switch (cfg.ScaleMode)
            {
                case DrawingScaleMode.Manual:
                    return cfg.ManualDrawingScale > 0 ? cfg.ManualDrawingScale : 1.0;
                case DrawingScaleMode.AnnotationScale:
                    AnnotationScale anno = db.Cannoscale;
                    return anno != null && anno.PaperUnits > 0 ? anno.DrawingUnits / anno.PaperUnits : 1.0;
                default:
                    return 1.0;
            }
        }

        /// <summary>返回旋转角（弧度，相对 UCS X 轴），回车为 0，Esc 返回 NaN</summary>
        private static double PromptRotation(Editor ed, Point3d positionWcs, Matrix3d ucs)
        {
            var opt = new PromptAngleOptions("\n指定旋转角度 <0>: ")
            {
                AllowNone = true,
                UseBasePoint = true,
                BasePoint = positionWcs.TransformBy(ucs.Inverse()),
                UseDashedLine = true,
            };
            PromptDoubleResult res = ed.GetAngle(opt);
            if (res.Status == PromptStatus.OK) return res.Value;
            if (res.Status == PromptStatus.None) return 0;
            return double.NaN;
        }

        private static double MeasureWidth(Entity ent, Matrix3d ucs)
        {
            try
            {
                Extents3d ext = ent.GeometricExtents;
                ext.TransformBy(ucs.Inverse());
                return ext.MaxPoint.X - ext.MinPoint.X;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                return 0;
            }
        }

        private static void ExplodeInPlace(Transaction tr, BlockTableRecord space, BlockReference br, string layerName, bool byLayer)
        {
            using (var parts = new DBObjectCollection())
            {
                br.Explode(parts);
                foreach (DBObject obj in parts)
                {
                    if (obj is Entity ent)
                    {
                        ent.Layer = layerName;
                        if (byLayer) CadBlockHelper.SetByLayer(ent);
                        space.AppendEntity(ent);
                        tr.AddNewlyCreatedDBObject(ent, true);
                    }
                    else
                    {
                        obj.Dispose();
                    }
                }
            }
            br.Erase();
        }

        private class BlockPlaceJig : EntityJig
        {
            private Point3d _position;

            public BlockPlaceJig(BlockReference br) : base(br)
            {
                _position = br.Position;
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var opt = new JigPromptPointOptions("\n指定插入点: ")
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted,
                };
                PromptPointResult res = prompts.AcquirePoint(opt);
                if (res.Status != PromptStatus.OK) return SamplerStatus.Cancel;
                if (res.Value.IsEqualTo(_position)) return SamplerStatus.NoChange;

                _position = res.Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((BlockReference)Entity).Position = _position;
                return true;
            }
        }
    }
}
