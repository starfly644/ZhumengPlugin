using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.CadCommandModule
{
    public class BlockImportCommand
    {
        /// <summary>拾取块或图元入库（支持先选后执行）</summary>
        public void PickImport()
        {
            Document doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Run(doc, () => GalleryWorkflows.PickImport(doc, null));
        }

        /// <summary>一键加载配套图层样板</summary>
        public void LoadLayerTemplate()
        {
            Document doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Run(doc, () => GalleryWorkflows.LoadLayerTemplate(doc));
        }

        internal static void Run(Document doc, System.Action action)
        {
            try
            {
                action();
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage($"\n[图库] 错误：{ex.Message}");
            }
        }
    }
}
