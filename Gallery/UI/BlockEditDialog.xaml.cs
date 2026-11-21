using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class BlockEditDialog : Window
    {
        private readonly BlockItemViewModel _vm;

        private BlockEditDialog(BlockItem item, ImageSource preview, string title)
        {
            InitializeComponent();
            Title = title;

            BlockIndex index = GalleryContext.Index;
            _vm = new BlockItemViewModel(item, null, false, index.GetPath);
            DataContext = _vm;

            CategoryCombo.ItemsSource = CategoryOption.Build(index);
            LayerCombo.ItemsSource = LayerSuggestions();

            PreviewImage.Source = preview;
            NoPreviewText.Visibility = preview == null ? Visibility.Visible : Visibility.Collapsed;
            Loaded += (s, e) => { NameBox.Focus(); NameBox.SelectAll(); };
        }

        /// <summary>直接编辑传入的对象，确定返回 true；需要可撤销时请传入副本</summary>
        public static bool Edit(BlockItem item, ImageSource preview, string title = "图块信息")
        {
            return DialogHelper.ShowDialog(new BlockEditDialog(item, preview, title));
        }

        /// <summary>配置里的规则图层 + 图层标准 + 当前图纸已有图层</summary>
        public static List<string> LayerSuggestions()
        {
            var set = new SortedSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (LayerRule r in GalleryContext.Config.LayerRules ?? new List<LayerRule>())
                if (!string.IsNullOrWhiteSpace(r.LayerName)) set.Add(r.LayerName);
            foreach (Layers.Data.LayerSpec s in Layers.Data.LayerStandardStore.Current.Layers)
                set.Add(s.Name);

            try
            {
                List<string> layers = CadContext.RunLocked(doc => CadLayerHelper.GetLayerNames(doc.Database));
                if (layers != null) foreach (string l in layers) set.Add(l);
            }
            catch (System.Exception)
            {
            }
            return new List<string>(set);
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            BlockItem m = _vm.Model;
            m.Name = m.Name?.Trim();
            if (string.IsNullOrEmpty(m.Name))
            {
                DialogHelper.Error("请填写图块名称。");
                return;
            }
            if (GalleryContext.Index.GetCategory(m.CategoryId) == null)
            {
                DialogHelper.Error("请选择分类。");
                return;
            }
            if (!string.IsNullOrWhiteSpace(m.LayerTemplate) && !CadLayerHelper.IsValidName(m.LayerTemplate.Trim()))
            {
                DialogHelper.Error($"图层名 \"{m.LayerTemplate}\" 包含非法字符。");
                return;
            }
            DialogResult = true;
        }
    }
}
