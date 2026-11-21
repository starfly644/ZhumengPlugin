using System;
using Autodesk.AutoCAD.Windows;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    /// <summary>图库面板（AutoCAD 原生 PaletteSet，可停靠 / 浮动 / 自动隐藏），整个会话只创建一次</summary>
    public static class GalleryPalette
    {
        // 固定 GUID 让 AutoCAD 记住面板的位置、大小和停靠状态
        private static readonly Guid PaletteGuid = new Guid("3F6B2C71-8D4E-4A5B-9C1D-7E2F0A9B5C34");

        private static PaletteSet _paletteSet;
        private static MainGalleryView _view;

        public static bool IsVisible => _paletteSet != null && _paletteSet.Visible;

        public static void Toggle()
        {
            if (_paletteSet == null)
            {
                Create();
                _paletteSet.Visible = true;
                return;
            }
            _paletteSet.Visible = !_paletteSet.Visible;
        }

        public static void Show()
        {
            if (_paletteSet == null) Create();
            _paletteSet.Visible = true;
        }

        private static void Create()
        {
            _view = new MainGalleryView();
            _paletteSet = new PaletteSet(DialogHelper.Title, PaletteGuid)
            {
                Style = PaletteSetStyles.ShowCloseButton | PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowPropertiesMenu,
                MinimumSize = new System.Drawing.Size(600, 460),
                DockEnabled = DockSides.Left | DockSides.Right | DockSides.None,
                // 面板中的文本框需要接收键盘输入，不能把焦点让给命令行
                KeepFocus = true,
            };
            _paletteSet.AddVisual("图库", _view);

            if (_paletteSet.Size.Width < 600 || _paletteSet.Size.Height < 460)
                _paletteSet.Size = new System.Drawing.Size(960, 680);
        }
    }
}
