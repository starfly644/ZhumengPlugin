using System.Collections.Generic;
using System.Linq;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class PurgeReportDialog : Window
    {
        private readonly List<PurgeCandidate> _items;

        private PurgeReportDialog(List<PurgeCandidate> items)
        {
            InitializeComponent();
            _items = items;
            CandidateGrid.ItemsSource = items;

            IEnumerable<string> groups = items.GroupBy(c => c.KindText).Select(g => $"{g.Key} {g.Count()} 个");
            SummaryText.Text = $"当前图纸可清理 {items.Count} 个未被引用的对象：{string.Join("，", groups)}。取消勾选的对象会保留。";
        }

        /// <summary>确定返回勾选的对象，取消返回 null</summary>
        public static List<PurgeCandidate> Show(List<PurgeCandidate> items, out bool deep)
        {
            var dlg = new PurgeReportDialog(items);
            bool ok = DialogHelper.ShowDialog(dlg);
            deep = dlg.DeepCheck.IsChecked == true;
            return ok ? items.Where(c => c.IsChecked).ToList() : null;
        }

        private void SetAll(bool value)
        {
            foreach (PurgeCandidate c in _items) c.IsChecked = value;
            CandidateGrid.Items.Refresh();
        }

        private void OnSelectAll(object sender, RoutedEventArgs e) => SetAll(true);

        private void OnSelectNone(object sender, RoutedEventArgs e) => SetAll(false);

        private void OnOk(object sender, RoutedEventArgs e)
        {
            CandidateGrid.CommitEdit();
            DialogResult = true;
        }
    }
}
