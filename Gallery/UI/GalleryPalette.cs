using System;
using Autodesk.AutoCAD.Windows;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    /// <summary>图库面板（AutoCAD 原生 PaletteSet，可停靠 / 浮动 / 自动隐藏），整个会话只创建一次</summary>
    public static class GalleryPalette
    {
        // 固定 GUID 让 AutoCAD 记住面板的位置、大小和停靠状态
        private static readonly Guid PaletteGuid = new Guid("3F6B2C71-8D4E-4A5B-9C1D-7E2F0A9B5C34");

        private const int GalleryTab = 0;
        private const int LayerTab = 1;

        private static PaletteSet _paletteSet;
        private static MainGalleryView _view;
        private static Layers.UI.LayerManagerView _layerView;

        public static bool IsVisible => _paletteSet != null && _paletteSet.Visible;

        /// <summary>面板显示时，图层页里唯一选中的图层；没有时为 Null</summary>
        public static Autodesk.AutoCAD.DatabaseServices.ObjectId SelectedLayer(Autodesk.AutoCAD.DatabaseServices.Database db) =>
            IsVisible && _layerView != null ? _layerView.ViewModel.SingleSelectedLayer(db) : Autodesk.AutoCAD.DatabaseServices.ObjectId.Null;

        public static void Toggle()
        {
            if (_paletteSet != null && _paletteSet.Visible && _activeTab == GalleryTab)
            {
                _paletteSet.Visible = false;
                return;
            }
            Show();
            _paletteSet.Activate(GalleryTab);
            _activeTab = GalleryTab;
        }

        public static void Show()
        {
            if (_paletteSet == null) Create();
            _paletteSet.Visible = true;
        }

        /// <summary>打开面板并切到“图层”页；已经显示在图层页时关闭面板</summary>
        public static void ToggleLayers()
        {
            if (_paletteSet != null && _paletteSet.Visible && _activeTab == LayerTab)
            {
                _paletteSet.Visible = false;
                return;
            }
            Show();
            _paletteSet.Activate(LayerTab);
            _activeTab = LayerTab;
        }

        private static int _activeTab = GalleryTab;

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
            _layerView = new Layers.UI.LayerManagerView();
            _paletteSet.AddVisual("图层", _layerView);
            _paletteSet.PaletteActivated += (s, e) => _activeTab = e.Activated?.Name == "图层" ? LayerTab : GalleryTab;

            if (_paletteSet.Size.Width < 600 || _paletteSet.Size.Height < 460)
                _paletteSet.Size = new System.Drawing.Size(960, 680);
        }
    }
}
