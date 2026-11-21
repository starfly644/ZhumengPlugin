using System.Collections.Generic;
using System.Linq;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI
{
    public class LayerDeleteChoice
    {
        /// <summary>有对象的图层把对象移到此图层；为 null 表示不需要</summary>
        public string MergeTo { get; set; }
        /// <summary>删除当前图层前切换到此图层；为 null 表示不需要</summary>
        public string NewCurrent { get; set; }
    }

    public partial class LayerDeleteDialog : Window
    {
        private LayerDeleteDialog(IList<string> names, LayerDeleteCheck check, IList<string> targets)
        {
            InitializeComponent();
            SummaryText.Text = $"删除选中的 {names.Count} 个图层：";
            NamesBox.Text = string.Join("\n", names);

            string preferred = targets.FirstOrDefault(t => t == "0") ?? targets.FirstOrDefault();

            MergePanel.Visibility = check.WithObjects.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            MergeText.Text = $"其中 {check.WithObjects.Count} 个图层上有对象（含块定义内的对象），删除前先把对象移到另一个图层：";
            MergeBox.ItemsSource = targets;
            MergeBox.SelectedItem = preferred;

            CurrentPanel.Visibility = check.Current != null ? Visibility.Visible : Visibility.Collapsed;
            CurrentText.Text = $"“{check.Current}”是当前图层，删除前先切换当前图层：";
            CurrentBox.ItemsSource = targets;
            CurrentBox.SelectedItem = preferred;
        }

        /// <summary>targets 为可作为目标的图层名（不含要删除的图层）；取消返回 null</summary>
        public static LayerDeleteChoice Show(IList<string> names, LayerDeleteCheck check, IList<string> targets)
        {
            var dlg = new LayerDeleteDialog(names, check, targets);
            if (!DialogHelper.ShowDialog(dlg)) return null;
            return new LayerDeleteChoice
            {
                MergeTo = check.WithObjects.Count > 0 ? dlg.MergeBox.SelectedItem as string : null,
                NewCurrent = check.Current != null ? dlg.CurrentBox.SelectedItem as string : null,
            };
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (MergePanel.Visibility == Visibility.Visible && MergeBox.SelectedItem == null ||
                CurrentPanel.Visibility == Visibility.Visible && CurrentBox.SelectedItem == null)
            {
                DialogHelper.Error("请选择目标图层。");
                return;
            }
            DialogResult = true;
        }
    }
}
