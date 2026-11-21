using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class BatchEditDialog : Window
    {
        private BatchEditSpec _result;
        private bool _loading = true;

        private BatchEditDialog(int count)
        {
            InitializeComponent();
            HintText.Text = "只有勾选的项目会被修改，未勾选的项目保持各图块原值。修改某一项的内容时会自动勾选该项。";
            CountText.Text = $"将修改 {count} 个图块";

            CategoryCombo.ItemsSource = CategoryOption.Build(GalleryContext.Index);
            LayerCombo.ItemsSource = BlockEditDialog.LayerSuggestions();
            _loading = false;
        }

        /// <summary>确定返回修改内容，取消返回 null</summary>
        public static BatchEditSpec Show(int count)
        {
            var dlg = new BatchEditDialog(count);
            return DialogHelper.ShowDialog(dlg) ? dlg._result : null;
        }

        private void Mark(CheckBox check)
        {
            if (!_loading) check.IsChecked = true;
        }

        private void OnCategoryChanged(object sender, SelectionChangedEventArgs e) => Mark(CategoryCheck);
        private void OnLayerChanged(object sender, RoutedEventArgs e) => Mark(LayerCheck);
        private void OnTagsChanged(object sender, TextChangedEventArgs e) => Mark(TagsCheck);
        private void OnTagModeChanged(object sender, RoutedEventArgs e)
        {
            if (TagsCheck != null && !string.IsNullOrWhiteSpace(TagsBox?.Text)) Mark(TagsCheck);
        }
        private void OnScaleChanged(object sender, TextChangedEventArgs e) => Mark(ScaleCheck);
        private void OnVersionChanged(object sender, TextChangedEventArgs e) => Mark(VersionCheck);
        private void OnSpecChanged(object sender, TextChangedEventArgs e) => Mark(SpecCheck);

        private void OnOk(object sender, RoutedEventArgs e)
        {
            var spec = new BatchEditSpec();

            if (CategoryCheck.IsChecked == true)
            {
                if (!(CategoryCombo.SelectedValue is int categoryId))
                {
                    DialogHelper.Error("请选择要设置的分类。");
                    return;
                }
                spec.CategoryId = categoryId;
            }

            if (LayerCheck.IsChecked == true)
            {
                string layer = LayerCombo.Text?.Trim();
                if (!string.IsNullOrEmpty(layer) && !CadLayerHelper.IsValidName(layer))
                {
                    DialogHelper.Error($"图层名 \"{layer}\" 包含非法字符。");
                    return;
                }
                spec.SetLayer = true;
                spec.LayerTemplate = layer;
            }

            if (TagsCheck.IsChecked == true)
            {
                spec.Tags = Data.Tag.Parse(TagsBox.Text);
                spec.TagMode = TagReplace.IsChecked == true ? TagEditMode.Replace
                    : TagRemove.IsChecked == true ? TagEditMode.Remove
                    : TagEditMode.Append;
                if (spec.Tags.Count == 0 && spec.TagMode != TagEditMode.Replace)
                {
                    DialogHelper.Error("请填写要追加或移除的标签。（选择“替换全部”并留空可清空标签）");
                    return;
                }
            }

            if (ScaleCheck.IsChecked == true)
            {
                if (!double.TryParse(ScaleBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double scale) &&
                    !double.TryParse(ScaleBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out scale) ||
                    scale <= 0)
                {
                    DialogHelper.Error("预设比例必须是大于 0 的数字。");
                    return;
                }
                spec.InsertScale = scale;
            }

            if (VersionCheck.IsChecked == true) spec.Version = VersionBox.Text ?? "";
            if (SpecCheck.IsChecked == true) spec.SpecRef = SpecBox.Text ?? "";

            if (spec.IsEmpty)
            {
                DialogHelper.Error("请至少勾选一项要修改的内容。");
                return;
            }

            _result = spec;
            DialogResult = true;
        }
    }
}
