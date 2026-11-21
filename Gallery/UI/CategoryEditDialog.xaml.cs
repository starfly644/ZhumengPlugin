using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class CategoryEditDialog : Window
    {
        private readonly Category _category;

        private CategoryEditDialog(Category category, string title)
        {
            InitializeComponent();
            Title = title;
            _category = category;

            BlockIndex index = GalleryContext.Index;
            var excluded = category.Id == 0 ? new System.Collections.Generic.List<int>() : index.GetDescendantIds(category.Id);
            ParentCombo.ItemsSource = CategoryOption.Build(index, "（无，作为一级分类）")
                .Where(o => o.Id == null || !excluded.Contains(o.Id.Value)).ToList();
            ParentCombo.SelectedValue = category.ParentId;
            if (ParentCombo.SelectedIndex < 0) ParentCombo.SelectedIndex = 0;

            NameBox.Text = category.Name;
            PrefixBox.Text = category.Prefix;
            LayerCombo.ItemsSource = BlockEditDialog.LayerSuggestions();
            LayerCombo.Text = category.DefaultLayer;
            SortBox.Text = category.SortOrder.ToString();
            UpdatePrefixState();
            Loaded += (s, e) => NameBox.Focus();
        }

        /// <summary>直接修改传入的分类对象，确定返回 true</summary>
        public static bool Edit(Category category, string title) =>
            DialogHelper.ShowDialog(new CategoryEditDialog(category, title));

        private void OnParentChanged(object sender, SelectionChangedEventArgs e) => UpdatePrefixState();

        private void UpdatePrefixState()
        {
            if (PrefixBox == null) return;
            PrefixBox.IsEnabled = ParentCombo.SelectedValue == null;
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            string name = NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                DialogHelper.Error("请填写分类名称。");
                return;
            }

            string layer = LayerCombo.Text?.Trim();
            if (!string.IsNullOrEmpty(layer) && !CadLayerHelper.IsValidName(layer))
            {
                DialogHelper.Error($"图层名 \"{layer}\" 包含非法字符。");
                return;
            }

            _category.ParentId = (int?)ParentCombo.SelectedValue;
            _category.Name = name;
            _category.Prefix = _category.ParentId == null ? PrefixBox.Text?.Trim() : null;
            _category.DefaultLayer = string.IsNullOrEmpty(layer) ? null : layer;
            _category.SortOrder = int.TryParse(SortBox.Text, out int order) ? order : 0;
            DialogResult = true;
        }
    }
}
