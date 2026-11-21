using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.CadCommandModule
{
    public class GalleryOpenCommand
    {
        /// <summary>打开 / 关闭图库面板</summary>
        public void OpenGallery()
        {
            try
            {
                GalleryPalette.Toggle();
            }
            catch (System.Exception ex)
            {
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    $"\n[图库] 打开失败：{ex.Message}\n如果是图库路径不可用，可修改配置文件中的 LibraryRoot：{ConfigStore.ConfigPath}");
            }
        }
    }
}
