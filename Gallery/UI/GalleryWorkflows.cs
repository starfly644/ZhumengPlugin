using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    /// <summary>需要界面交互的业务流程，命令入口和图库面板共用</summary>
    public static class GalleryWorkflows
    {
        private static int ResolveCategory(int? preferred)
        {
            BlockIndex index = GalleryContext.Index;
            if (preferred != null && index.GetCategory(preferred.Value) != null) return preferred.Value;
            return index.GetRoots().FirstOrDefault()?.Id ?? 0;
        }

        // ---------------------------------------------------------------- 入库

        /// <summary>拾取入库：单个块参照按块定义入库，否则选中图元 + 基点入库。需在命令上下文调用。</summary>
        public static void PickImport(Document doc, int? categoryId)
        {
            GalleryContext.EnsureInitialized();
            Editor ed = doc.Editor;
            Database db = doc.Database;

            ObjectId[] ids = CadSelectionHelper.SelectEntities(ed, "\n选择要入库的块参照或图元: ");
            if (ids == null || ids.Length == 0) return;

            string name = "新图块";
            ObjectId blockDefId = ObjectId.Null;
            if (ids.Length == 1)
            {
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(ids[0], OpenMode.ForRead) is BlockReference br)
                    {
                        blockDefId = CadBlockHelper.GetEffectiveDefinitionId(br);
                        name = ((BlockTableRecord)tr.GetObject(blockDefId, OpenMode.ForRead)).Name;
                    }
                    tr.Commit();
                }
            }

            Action<string> writer;
            BitmapSource thumb;
            if (!blockDefId.IsNull)
            {
                ObjectId defId = blockDefId;
                thumb = GalleryContext.Preview.FromBlockDefinition(db, defId);
                writer = path => CadBlockHelper.WblockBlock(db, defId, path);
            }
            else
            {
                Point3d? basePoint = CadSelectionHelper.GetPointWcs(ed, "\n指定插入基点: ");
                if (basePoint == null) return;
                thumb = GalleryContext.Preview.FromEntities(db, ids);
                writer = path => CadBlockHelper.WblockEntities(db, ids, basePoint.Value, path);
            }

            BlockItem item = GalleryContext.Store.NewItem(name, ResolveCategory(categoryId), GalleryContext.Config);
            item.Units = (int)db.Insunits;
            if (!BlockEditDialog.Edit(item, thumb, "拾取入库")) return;

            GalleryContext.Store.Add(item, writer, thumb);
            GalleryContext.NotifyChanged();
            ed.WriteMessage($"\n[图库] 已入库：{item.Name}（{GalleryContext.Index.GetPath(item.CategoryId)}）");
        }

        /// <summary>从当前图纸的块定义中勾选若干个批量入库。需在命令上下文或加锁后调用。</summary>
        public static void ExtractFromDrawing(Document doc, int? categoryId)
        {
            GalleryContext.EnsureInitialized();
            Database db = doc.Database;

            List<BlockDefinitionInfo> defs = CadBlockHelper.GetBlockDefinitions(db);
            if (defs.Count == 0)
            {
                DialogHelper.Info("当前图纸中没有可入库的块定义。");
                return;
            }

            var existing = new HashSet<string>(
                GalleryContext.Index.Search(new BlockQuery()).Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            List<BlockPickListDialog.Row> rows = defs.Select(d => new BlockPickListDialog.Row
            {
                Name = d.Name,
                Detail = existing.Contains(d.Name) ? $"{d.EntityCount} 个图元，库中已有同名" : $"{d.EntityCount} 个图元",
                IsChecked = !existing.Contains(d.Name),
                Tag = d,
            }).ToList();

            List<BlockPickListDialog.Row> picked = BlockPickListDialog.Show(rows,
                $"当前图纸共有 {defs.Count} 个块定义，勾选要入库的块（库中已有同名的默认不勾选）。",
                categoryId, out int targetCategory);
            if (picked == null || picked.Count == 0) return;

            int ok = 0, failed = 0;
            using (var pm = new ProgressMeter())
            {
                pm.Start("正在提取块入库");
                pm.SetLimit(picked.Count);
                foreach (BlockPickListDialog.Row row in picked)
                {
                    var def = (BlockDefinitionInfo)row.Tag;
                    try
                    {
                        BlockItem item = GalleryContext.Store.NewItem(def.Name, targetCategory, GalleryContext.Config);
                        item.Units = (int)db.Insunits;
                        BitmapSource thumb = GalleryContext.Preview.FromBlockDefinition(db, def.Id);
                        GalleryContext.Store.Add(item, path => CadBlockHelper.WblockBlock(db, def.Id, path), thumb);
                        ok++;
                    }
                    catch (System.Exception ex)
                    {
                        failed++;
                        CadContext.WriteMessage($"[图库] {def.Name} 入库失败：{ex.Message}");
                    }
                    pm.MeterProgress();
                }
                pm.Stop();
            }

            GalleryContext.NotifyChanged();
            DialogHelper.Info($"提取完成：成功 {ok} 个" + (failed > 0 ? $"，失败 {failed} 个（详见命令行）" : "") + "。");
        }

        /// <summary>批量导入文件夹中的 DWG，一级子文件夹名与分类名 / 前缀匹配时自动归类</summary>
        public static void BatchImportFolder(int? categoryId)
        {
            GalleryContext.EnsureInitialized();
            string folder = DialogHelper.PickFolder("选择要导入的 DWG 文件夹（含子文件夹）");
            if (folder == null) return;

            string[] files = Directory.GetFiles(folder, "*.dwg", SearchOption.AllDirectories);
            if (files.Length == 0)
            {
                DialogHelper.Info("该文件夹中没有 DWG 文件。");
                return;
            }

            int fallback = ResolveCategory(categoryId);
            if (!DialogHelper.Confirm(
                $"找到 {files.Length} 个 DWG 文件。\n\n子文件夹名与分类名称或前缀相同的，会归入对应分类；" +
                $"其余归入：{GalleryContext.Index.GetPath(fallback)}\n\n导入过程中按 Esc 可中止。是否开始导入？"))
                return;

            int ok = 0, failed = 0;
            bool aborted = false;
            using (var pm = new ProgressMeter())
            {
                pm.Start("正在批量导入 DWG");
                pm.SetLimit(files.Length);
                foreach (string file in files)
                {
                    if (HostApplicationServices.Current.UserBreak())
                    {
                        aborted = true;
                        break;
                    }

                    try
                    {
                        int cat = MatchCategory(folder, file) ?? fallback;
                        BlockItem item = GalleryContext.Store.NewItem(Path.GetFileNameWithoutExtension(file), cat, GalleryContext.Config);
                        BitmapSource thumb = SafePreview(file, out int units);
                        item.Units = units;
                        GalleryContext.Store.AddFromFile(item, file, thumb);
                        ok++;
                    }
                    catch (System.Exception ex)
                    {
                        failed++;
                        CadContext.WriteMessage($"[图库] 导入失败 {file}：{ex.Message}");
                    }
                    pm.MeterProgress();
                    System.Windows.Forms.Application.DoEvents();
                }
                pm.Stop();
            }

            GalleryContext.NotifyChanged();
            DialogHelper.Info($"导入{(aborted ? "已中止" : "完成")}：成功 {ok} 个" + (failed > 0 ? $"，失败 {failed} 个（详见命令行）" : "") + "。");
        }

        private static int? MatchCategory(string root, string file)
        {
            string relDir = Path.GetDirectoryName(file).Substring(root.Length).Trim(Path.DirectorySeparatorChar);
            if (relDir.Length == 0) return null;

            string[] parts = relDir.Split(Path.DirectorySeparatorChar);
            BlockIndex index = GalleryContext.Index;
            // 从最深的子文件夹往上找，先匹配到的优先
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                string p = parts[i];
                Category c = index.Categories.FirstOrDefault(x =>
                    string.Equals(x.Name, p, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.DisplayName, p, StringComparison.OrdinalIgnoreCase) ||
                    (x.ParentId == null && string.Equals(x.Prefix, p, StringComparison.OrdinalIgnoreCase)));
                if (c != null) return c.Id;
            }
            return null;
        }

        private static BitmapSource SafePreview(string file, out int units)
        {
            units = 0;
            try
            {
                return GalleryContext.Preview.FromDwgFile(file, out units);
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        // ---------------------------------------------------------------- 缩略图

        public static int RegenerateThumbnails(IList<BlockItem> items)
        {
            int ok = 0;
            using (var pm = new ProgressMeter())
            {
                pm.Start("正在生成缩略图");
                pm.SetLimit(items.Count);
                foreach (BlockItem item in items)
                {
                    if (HostApplicationServices.Current.UserBreak()) break;
                    string dwg = GalleryContext.Store.GetDwgFullPath(item);
                    if (File.Exists(dwg))
                    {
                        BitmapSource thumb = SafePreview(dwg, out _);
                        if (thumb != null)
                        {
                            GalleryContext.Store.UpdateThumbnail(item, thumb);
                            ok++;
                        }
                    }
                    pm.MeterProgress();
                    System.Windows.Forms.Application.DoEvents();
                }
                pm.Stop();
            }
            return ok;
        }

        // ---------------------------------------------------------------- 导出

        public static void Export(IList<BlockItem> items)
        {
            if (items.Count == 0)
            {
                DialogHelper.Info("请先在列表中选择要导出的图块（可按住 Ctrl / Shift 多选）。");
                return;
            }

            bool? separate = DialogHelper.YesNoCancel(
                $"导出选中的 {items.Count} 个图块：\n\n是 —— 逐个导出为独立 DWG 到指定文件夹\n否 —— 合并导出到一个 DWG（每个图块作为块定义并排布置）");
            if (separate == null) return;

            if (separate.Value)
            {
                string folder = DialogHelper.PickFolder("选择导出文件夹");
                if (folder == null) return;
                int n = GalleryContext.Store.ExportToFolder(items, folder);
                DialogHelper.Info($"已导出 {n} 个图块到：\n{folder}");
            }
            else
            {
                string file = DialogHelper.PickSaveFile("AutoCAD 图形 (*.dwg)|*.dwg", "图库导出.dwg");
                if (file == null) return;
                int n = GalleryContext.Store.ExportMerged(items, file);
                DialogHelper.Info($"已合并导出 {n} 个图块到：\n{file}");
            }
        }

        // ---------------------------------------------------------------- 图层样板

        /// <summary>需在命令上下文或加锁后调用</summary>
        public static void LoadLayerTemplate(Document doc)
        {
            GalleryContext.EnsureInitialized();
            Config cfg = GalleryContext.Config;
            string template = cfg.LayerTemplatePath;

            if (string.IsNullOrWhiteSpace(template) || !File.Exists(template))
            {
                if (!DialogHelper.Confirm("还没有设置图层样板文件。\n\n确定：选择一个 DWG / DWT 作为样板（会记住到设置中）\n取消：放弃"))
                    return;
                template = DialogHelper.PickOpenFile("图层样板 (*.dwt;*.dwg)|*.dwt;*.dwg");
                if (template == null) return;

                Config updated = cfg.Clone();
                updated.LayerTemplatePath = template;
                GalleryContext.ApplyConfig(updated);
            }

            bool? overwrite = DialogHelper.YesNoCancel(
                $"从样板加载图层：\n{template}\n\n当前图中已有同名图层时，是否用样板的颜色 / 线型覆盖？\n是 —— 覆盖    否 —— 保留现有");
            if (overwrite == null) return;

            LayerTemplateResult r = GalleryContext.LayerTemplate.LoadFromTemplate(doc.Database, template, overwrite.Value);
            int ruleLayers = GalleryContext.LayerTemplate.EnsureRuleLayers(doc.Database, GalleryContext.Config);
            doc.Editor.Regen();

            DialogHelper.Info($"图层样板加载完成：新增 {r.Added} 个，覆盖 {r.Updated} 个，跳过 {r.Skipped} 个；" +
                              $"按图层映射表补建 {ruleLayers} 个。");
        }

        // ---------------------------------------------------------------- 清理

        /// <summary>需在命令上下文或加锁后调用</summary>
        public static void Purge(Document doc)
        {
            GalleryContext.EnsureInitialized();
            var kinds = new HashSet<PurgeKind>((PurgeKind[])Enum.GetValues(typeof(PurgeKind)));
            List<PurgeCandidate> candidates = GalleryContext.Purge.Collect(doc.Database, kinds);
            if (candidates.Count == 0)
            {
                DialogHelper.Info("当前图纸没有可清理的冗余对象。");
                return;
            }

            List<PurgeCandidate> selected = PurgeReportDialog.Show(candidates, out bool deep);
            if (selected == null || selected.Count == 0) return;

            PurgeReport report = GalleryContext.Purge.Execute(doc.Database, selected, deep, kinds);
            string detail = string.Join("，", report.Counts.Select(kv =>
                new PurgeCandidate { Kind = kv.Key }.KindText + " " + kv.Value + " 个"));
            DialogHelper.Info($"清理完成，共删除 {report.Total} 个对象（{detail}），执行 {report.Passes} 轮。" +
                              (report.Failed > 0 ? $"\n有 {report.Failed} 个对象无法删除，已跳过。" : ""));
            doc.Editor.WriteMessage($"\n[图库] 清理完成，删除 {report.Total} 个对象。");
        }
    }
}
