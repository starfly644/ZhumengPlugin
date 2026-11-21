using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.Layers.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI
{
    public partial class LayerManagerView : UserControl
    {
        public LayerManagerView()
        {
            InitializeComponent();
            var vm = new LayerManagerViewModel();
            vm.RowsReplaced += OnRowsReplaced;
            DataContext = vm;
        }

        public LayerManagerViewModel ViewModel => (LayerManagerViewModel)DataContext;

        private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is LayerFilterNodeViewModel node) ViewModel.SelectedNode = node;
        }

        // 右键时先选中鼠标下的节点，右键菜单才能作用到正确的分组
        private void OnTreeRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
            if (item == null) return;
            item.IsSelected = true;
            item.Focus();
        }

        private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ViewModel.SetSelectedRows(LayerList.SelectedItems.OfType<LayerRowViewModel>());

        // 双击卡片空白处：置为当前；双击按钮或输入框不处理
        private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (FindAncestor<ButtonBase>(src) != null || FindAncestor<TextBoxBase>(src) != null) return;
            ListBoxItem item = FindAncestor<ListBoxItem>(src);
            if (item?.DataContext is LayerRowViewModel row && ViewModel.SetCurrentCommand.CanExecute(row))
                ViewModel.SetCurrentCommand.Execute(row);
        }

        // 卡片里的透明度、说明输入框：回车提交，Esc 放弃修改
        private void OnCardTextBoxKeyDown(object sender, KeyEventArgs e)
        {
            var box = (TextBox)sender;
            if (e.Key == Key.Enter)
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            else if (e.Key == Key.Escape)
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            else
                return;
            e.Handled = true;
            Keyboard.Focus(FindAncestor<ListBoxItem>(box));
        }

        private void OnRowsReplaced(object sender, IList<string> selectedNames)
        {
            if (selectedNames.Count == 0) return;
            var names = new HashSet<string>(selectedNames, System.StringComparer.OrdinalIgnoreCase);
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                LayerList.SelectedItems.Clear();
                foreach (LayerRowViewModel row in LayerList.Items.OfType<LayerRowViewModel>().Where(r => names.Contains(r.Name)))
                    LayerList.SelectedItems.Add(row);
            }));
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null && !(current is T))
            {
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return current as T;
        }
    }
}
