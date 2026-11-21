using System.Collections.Generic;
using System.Linq;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class BlockPickListDialog : Window
    {
        public class Row
        {
            public string Name { get; set; }
            public string Detail { get; set; }
            public bool IsChecked { get; set; }
            public object Tag { get; set; }
        }

        private readonly List<Row> _rows;

        private BlockPickListDialog(List<Row> rows, string hint, int? defaultCategoryId)
        {
            InitializeComponent();
            _rows = rows;
            RowsGrid.ItemsSource = rows;
            HintText.Text = hint;

            List<CategoryOption> options = CategoryOption.Build(GalleryContext.Index);
            CategoryCombo.ItemsSource = options;
            CategoryCombo.SelectedValue = defaultCategoryId;
            if (CategoryCombo.SelectedIndex < 0 && options.Count > 0) CategoryCombo.SelectedIndex = 0;
        }

        /// <summary>确定返回勾选的行，取消返回 null</summary>
        public static List<Row> Show(List<Row> rows, string hint, int? defaultCategoryId, out int categoryId)
        {
            var dlg = new BlockPickListDialog(rows, hint, defaultCategoryId);
            bool ok = DialogHelper.ShowDialog(dlg);
            categoryId = (dlg.CategoryCombo.SelectedValue as int?) ?? 0;
            return ok ? rows.Where(r => r.IsChecked).ToList() : null;
        }

        private void SetAll(bool value)
        {
            foreach (Row r in _rows) r.IsChecked = value;
            RowsGrid.Items.Refresh();
        }

        private void OnSelectAll(object sender, RoutedEventArgs e) => SetAll(true);

        private void OnSelectNone(object sender, RoutedEventArgs e) => SetAll(false);

        private void OnOk(object sender, RoutedEventArgs e)
        {
            RowsGrid.CommitEdit();
            if (CategoryCombo.SelectedValue == null)
            {
                DialogHelper.Error("请选择分类。");
                return;
            }
            DialogResult = true;
        }
    }
}
