using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class MainGalleryView : UserControl
    {
        private Point _dragStart;
        private BlockItemViewModel _dragItem;
        private List<string> _dragIds;
        private bool _collapseSelectionOnUp;
        private CategoryNodeViewModel _dropNode;

        public MainGalleryView()
        {
            InitializeComponent();
            DataContext = new MainGalleryViewModel();
        }

        public MainGalleryViewModel ViewModel => (MainGalleryViewModel)DataContext;

        private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is CategoryNodeViewModel node) ViewModel.SelectedNode = node;
        }

        // 右键时先选中鼠标下的节点，右键菜单才能作用到正确的分类
        private void OnTreeRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
            if (item == null) return;
            item.IsSelected = true;
            item.Focus();
        }

        private void OnItemsSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            System.Collections.IList selected = sender is ListBox lb ? lb.SelectedItems
                : sender is DataGrid dg ? dg.SelectedItems : null;
            if (selected != null) ViewModel.SetSelectedItems(selected.OfType<BlockItemViewModel>());
        }

        private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject src = e.OriginalSource as DependencyObject;
            bool onItem = FindAncestor<ListBoxItem>(src) != null || FindAncestor<DataGridRow>(src) != null;
            if (onItem && ViewModel.InsertCommand.CanExecute(null)) ViewModel.InsertCommand.Execute(null);
        }

        // ---------------------------------------------------------------- 拖动起点（缩略图 / 列表）

        private static BlockItemViewModel ItemUnder(object originalSource)
        {
            var src = originalSource as DependencyObject;
            FrameworkElement container = (FrameworkElement)FindAncestor<ListBoxItem>(src) ?? FindAncestor<DataGridRow>(src);
            return container?.DataContext as BlockItemViewModel;
        }

        private void OnItemsMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragItem = ItemUnder(e.OriginalSource);
            _collapseSelectionOnUp = false;
            if (_dragItem == null || e.ClickCount > 1) return;

            _dragStart = e.GetPosition(this);
            _dragIds = ViewModel.GetDragIds(_dragItem);

            // 在已多选的图块上按下时先保留多选，否则列表会立即把选择收缩成这一个，无法拖动多个
            if (_dragIds.Count > 1 && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0)
            {
                _collapseSelectionOnUp = true;
                e.Handled = true;
            }
        }

        private void OnItemsMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_collapseSelectionOnUp && _dragItem != null)
            {
                if (sender is ListBox lb)
                {
                    lb.SelectedItems.Clear();
                    lb.SelectedItem = _dragItem;
                }
                else if (sender is DataGrid dg)
                {
                    dg.SelectedItems.Clear();
                    dg.SelectedItem = _dragItem;
                }
            }
            _collapseSelectionOnUp = false;
            _dragItem = null;
        }

        private void OnItemsMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragItem == null || e.LeftButton != MouseButtonState.Pressed) return;

            Vector moved = e.GetPosition(this) - _dragStart;
            if (System.Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                System.Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            string[] ids = _dragIds.ToArray();
            _dragItem = null;
            _collapseSelectionOnUp = false;

            var data = new DataObject(GalleryDropTarget.DataFormat, ids);
            try
            {
                AcApp.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy | DragDropEffects.Move,
                    new GalleryDropTarget(ViewModel));
            }
            finally
            {
                SetDropNode(null);
            }
        }

        // ---------------------------------------------------------------- 拖放到分类树

        private static string[] DraggedIds(DragEventArgs e) =>
            e.Data.GetDataPresent(GalleryDropTarget.DataFormat) ? e.Data.GetData(GalleryDropTarget.DataFormat) as string[] : null;

        private void SetDropNode(CategoryNodeViewModel node)
        {
            if (_dropNode == node) return;
            if (_dropNode != null) _dropNode.IsDropTarget = false;
            _dropNode = node;
            if (_dropNode != null) _dropNode.IsDropTarget = true;
        }

        private void OnTreeDragOver(object sender, DragEventArgs e)
        {
            var node = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject)?.DataContext as CategoryNodeViewModel;
            if (node == null || !node.AcceptsDrop || DraggedIds(e) == null)
            {
                e.Effects = DragDropEffects.None;
                SetDropNode(null);
            }
            else
            {
                e.Effects = node.Kind == CategoryNodeKind.Favorites ? DragDropEffects.Copy : DragDropEffects.Move;
                SetDropNode(node);
            }
            e.Handled = true;
        }

        private void OnTreeDragLeave(object sender, DragEventArgs e) => SetDropNode(null);

        private void OnTreeDrop(object sender, DragEventArgs e)
        {
            CategoryNodeViewModel node = _dropNode;
            SetDropNode(null);
            e.Handled = true;

            string[] ids = DraggedIds(e);
            if (node == null || ids == null || ids.Length == 0) return;

            if (node.Kind == CategoryNodeKind.Category)
                ViewModel.MoveToCategory(ids, node.Category.Id);
            else if (node.Kind == CategoryNodeKind.Favorites)
                ViewModel.AddFavorites(ids);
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
