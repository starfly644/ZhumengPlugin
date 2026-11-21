using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.CadCommandModule
{
    public class BlockPurgeCommand
    {
        /// <summary>增强清理：列出冗余块 / 图层 / 线型 / 样式，勾选后循环清理</summary>
        public void Purge()
        {
            Document doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            BlockImportCommand.Run(doc, () => GalleryWorkflows.Purge(doc));
        }
    }
}
