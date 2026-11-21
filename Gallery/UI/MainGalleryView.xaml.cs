using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class MainGalleryView : UserControl
    {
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
