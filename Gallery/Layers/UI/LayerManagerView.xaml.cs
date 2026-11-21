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

        private void OnGridSelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ViewModel.SetSelectedRows(LayerGrid.SelectedItems.OfType<LayerRowViewModel>());

        // 多选后点已选中行里的开关 / 颜色等按钮：表格默认会先把选择收成这一行，
        // 这里拦下鼠标按下、保留多选，直接执行按钮命令，使修改作用于全部选中行
        private void OnGridPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (LayerGrid.SelectedItems.Count < 2 || Keyboard.Modifiers != ModifierKeys.None) return;
            var button = FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject);
            DataGridRow row = FindAncestor<DataGridRow>(button);
            if (button?.Command == null || row == null || !row.IsSelected) return;

            e.Handled = true;
            if (button.Command.CanExecute(button.CommandParameter)) button.Command.Execute(button.CommandParameter);
        }

        // 双击名称等只读单元格：置为当前；双击可编辑单元格（透明度、说明）仍是进入编辑
        private void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (FindAncestor<ButtonBase>(src) != null) return;
            DataGridCell cell = FindAncestor<DataGridCell>(src);
            if (cell == null || !cell.Column.IsReadOnly) return;
            if (cell.DataContext is LayerRowViewModel row && ViewModel.SetCurrentCommand.CanExecute(row))
                ViewModel.SetCurrentCommand.Execute(row);
        }

        private void OnRowsReplaced(object sender, IList<string> selectedNames)
        {
            if (selectedNames.Count == 0) return;
            var names = new HashSet<string>(selectedNames, System.StringComparer.OrdinalIgnoreCase);
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                LayerGrid.SelectedItems.Clear();
                foreach (LayerRowViewModel row in LayerGrid.Items.OfType<LayerRowViewModel>().Where(r => names.Contains(r.Name)))
                    LayerGrid.SelectedItems.Add(row);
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
