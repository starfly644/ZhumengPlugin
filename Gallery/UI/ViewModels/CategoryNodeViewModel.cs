using System.Collections.ObjectModel;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels
{
    public enum CategoryNodeKind
    {
        All,
        Category,
        Favorites,
        Recent,
    }

    public class CategoryNodeViewModel : ViewModelBase
    {
        private bool _isExpanded;
        private bool _isSelected;

        public CategoryNodeViewModel(CategoryNodeKind kind, string title, Category category = null)
        {
            Kind = kind;
            Title = title;
            Category = category;
        }

        public CategoryNodeKind Kind { get; }
        public string Title { get; }
        public Category Category { get; }
        public ObservableCollection<CategoryNodeViewModel> Children { get; } = new ObservableCollection<CategoryNodeViewModel>();

        public string Icon
        {
            get
            {
                switch (Kind)
                {
                    case CategoryNodeKind.All: return "▦";
                    case CategoryNodeKind.Favorites: return "★";
                    case CategoryNodeKind.Recent: return "◷";
                    default: return Category?.ParentId == null ? "▣" : "•";
                }
            }
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetField(ref _isExpanded, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }
}
