using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(AutoCAD_CSharp_plug_in.Gallery.CadCommandModule.LayerManagerCommand))]

namespace AutoCAD_CSharp_plug_in.Gallery.CadCommandModule
{
    public class LayerManagerCommand
    {
        /// <summary>打开 / 关闭图层管理器（筑梦面板的“图层”页）</summary>
        [CommandMethod("ZMTC", CommandFlags.Session)]
        public void OpenLayerManager()
        {
            try
            {
                GalleryPalette.ToggleLayers();
            }
            catch (System.Exception ex)
            {
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    $"\n[图层] 打开失败：{ex.Message}\n图层标准文件：{LayerStandardStore.StandardPath}");
            }
        }

        /// <summary>
        /// 把选中的对象改到目标图层。目标图层可以点选对象取其图层、输入图层名，
        /// 或直接回车使用图层管理器中选中的图层。
        /// </summary>
        [CommandMethod("ZMGTC", CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
        public void MoveObjectsToLayer()
        {
            Document doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            try
            {
                PromptSelectionResult sel = ed.SelectImplied();
                if (sel.Status != PromptStatus.OK || sel.Value == null || sel.Value.Count == 0)
                {
                    ed.SetImpliedSelection(new ObjectId[0]);
                    sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n选择要改图层的对象: " });
                }
                if (sel.Status != PromptStatus.OK) return;
                ObjectId[] ids = sel.Value.GetObjectIds();

                ObjectId target = PromptTargetLayer(ed, db, GalleryPalette.SelectedLayer(db));
                if (target.IsNull) return;

                int n = LayerService.ChangeLayer(db, ids, target);
                string name = LayerName(db, target, out bool hidden);
                ed.WriteMessage($"\n[图层] 已将 {n} 个对象改到图层：{name}" + (hidden ? "（该图层已关闭或冻结，对象将不可见）" : ""));
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n[图层] 改图层失败：{ex.Message}");
            }
        }

        private static ObjectId PromptTargetLayer(Editor ed, Database db, ObjectId panelLayer)
        {
            string panelName = panelLayer.IsNull ? null : LayerName(db, panelLayer, out _);
            while (true)
            {
                var opts = new PromptEntityOptions("");
                opts.SetMessageAndKeywords(
                    "\n选择目标图层上的对象或 [输入图层名(N)]" + (panelName != null ? $" <{panelName}>" : "") + ": ", "N");
                opts.AllowNone = panelName != null;
                PromptEntityResult res = ed.GetEntity(opts);

                switch (res.Status)
                {
                    case PromptStatus.OK:
                        using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                        {
                            ObjectId layerId = ((Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead)).LayerId;
                            tr.Commit();
                            return layerId;
                        }
                    case PromptStatus.None:
                        return panelLayer;
                    case PromptStatus.Keyword:
                        ObjectId byName = PromptLayerName(ed, db);
                        if (!byName.IsNull) return byName;
                        continue;
                    default:
                        return ObjectId.Null;
                }
            }
        }

        /// <summary>输入图层名；图层不存在时，标准中有则按标准新建，否则询问是否以默认属性新建</summary>
        private static ObjectId PromptLayerName(Editor ed, Database db)
        {
            PromptResult res = ed.GetString(new PromptStringOptions("\n输入目标图层名: ") { AllowSpaces = true });
            if (res.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(res.StringResult)) return ObjectId.Null;
            string name = res.StringResult.Trim();

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (lt.Has(name))
                {
                    ObjectId id = lt[name];
                    tr.Commit();
                    return id;
                }
                tr.Commit();
            }

            if (!CadLayerHelper.IsValidName(name))
            {
                ed.WriteMessage($"\n[图层] “{name}”不是有效的图层名。");
                return ObjectId.Null;
            }

            LayerSpec spec = LayerStandardStore.Current.Find(name);
            var ask = new PromptKeywordOptions(
                spec != null ? $"\n图层“{name}”不存在，按图层标准新建？[是(Y)/否(N)] <Y>: " : $"\n图层“{name}”不存在，以默认属性新建？[是(Y)/否(N)] <Y>: ",
                "Y N") { AllowNone = true };
            PromptResult yes = ed.GetKeywords(ask);
            if (yes.Status == PromptStatus.None || yes.Status == PromptStatus.OK && yes.StringResult == "Y")
            {
                LayerService.Create(new[] { spec ?? new LayerSpec { Name = name } }, null);
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    ObjectId id = lt.Has(name) ? lt[name] : ObjectId.Null;
                    tr.Commit();
                    return id;
                }
            }
            return ObjectId.Null;
        }

        private static string LayerName(Database db, ObjectId layerId, out bool hidden)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var layer = (LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead);
                hidden = layer.IsOff || layer.IsFrozen;
                tr.Commit();
                return layer.Name;
            }
        }
    }
}
