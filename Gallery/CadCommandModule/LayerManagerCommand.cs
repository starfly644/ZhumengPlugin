using Autodesk.AutoCAD.Runtime;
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
    }
}
