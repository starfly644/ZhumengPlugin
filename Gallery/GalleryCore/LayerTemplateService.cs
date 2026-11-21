using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.GalleryCore
{
    public class LayerTemplateResult
    {
        public int Added { get; set; }
        public int Updated { get; set; }
        public int Skipped { get; set; }
    }

    /// <summary>一键加载配套图层样板</summary>
    public class LayerTemplateService
    {
        /// <summary>
        /// 从样板 DWG/DWT 复制图层（连带其线型）到 target。
        /// overwrite=true 时同名图层的颜色、线型等属性以样板为准。调用方需锁定文档。
        /// </summary>
        public LayerTemplateResult LoadFromTemplate(Database target, string templatePath, bool overwrite)
        {
            var result = new LayerTemplateResult();
            var existing = new HashSet<string>(CadLayerHelper.GetLayerNames(target), StringComparer.OrdinalIgnoreCase);

            using (Database src = CadBlockHelper.OpenSideDatabase(templatePath))
            {
                var ids = new ObjectIdCollection();
                using (Transaction tr = src.TransactionManager.StartOpenCloseTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(src.LayerTableId, OpenMode.ForRead);
                    foreach (ObjectId id in lt)
                    {
                        var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (layer.IsDependent || layer.Name == "0" || layer.Name.Equals("Defpoints", StringComparison.OrdinalIgnoreCase))
                            continue;

                        bool exists = existing.Contains(layer.Name);
                        if (exists && !overwrite)
                        {
                            result.Skipped++;
                            continue;
                        }
                        if (exists) result.Updated++;
                        else result.Added++;
                        ids.Add(id);
                    }
                    tr.Commit();
                }

                if (ids.Count > 0)
                {
                    var map = new IdMapping();
                    src.WblockCloneObjects(ids, target.LayerTableId, map,
                        overwrite ? DuplicateRecordCloning.Replace : DuplicateRecordCloning.Ignore, false);
                }
            }
            return result;
        }

        /// <summary>按配置中的图层规则补齐缺失图层（没有样板文件时使用）</summary>
        public int EnsureRuleLayers(Database target, Config cfg)
        {
            int added = 0;
            var existing = new HashSet<string>(CadLayerHelper.GetLayerNames(target), StringComparer.OrdinalIgnoreCase);
            using (Transaction tr = target.TransactionManager.StartTransaction())
            {
                foreach (LayerRule rule in cfg.LayerRules ?? new List<LayerRule>())
                {
                    if (!CadLayerHelper.IsValidName(rule.LayerName) || existing.Contains(rule.LayerName)) continue;
                    CadLayerHelper.EnsureLayer(tr, target, rule.LayerName, rule.ColorIndex, rule.Linetype);
                    existing.Add(rule.LayerName);
                    added++;
                }
                tr.Commit();
            }
            return added;
        }
    }
}
