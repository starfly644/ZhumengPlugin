using System.Collections.ObjectModel;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI.ViewModels
{
    public enum LayerFilterKind
    {
        All,
        Status,
        Group,
        NonStandard,
        Unused,
    }

    /// <summary>左侧筛选树节点：全部 / 状态前缀 / 状态下的分组 / 非标准 / 未使用</summary>
    public class LayerFilterNodeViewModel : ViewModelBase
    {
        private bool _isExpanded;
        private bool _isSelected;
        private int _count;

        public LayerFilterNodeViewModel(LayerFilterKind kind, string title, string status = null, string group = null)
        {
            Kind = kind;
            BaseTitle = title;
            Status = status;
            Group = group;
        }

        public LayerFilterKind Kind { get; }
        public string BaseTitle { get; }
        public string Status { get; }
        public string Group { get; }
        public ObservableCollection<LayerFilterNodeViewModel> Children { get; } = new ObservableCollection<LayerFilterNodeViewModel>();

        public string Title => $"{BaseTitle}  ({Count})";

        public int Count
        {
            get => _count;
            set
            {
                if (SetField(ref _count, value)) OnPropertyChanged(nameof(Title));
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

        /// <summary>节点唯一键，用于刷新后恢复选中和展开状态</summary>
        public string Key => $"{Kind}|{Status}|{Group}";

        public bool Matches(LayerRowViewModel row)
        {
            switch (Kind)
            {
                case LayerFilterKind.Status:
                    return row.Parts != null && LayerNameParts.SameText(row.Parts.Status, Status);
                case LayerFilterKind.Group:
                    return row.Parts != null && LayerNameParts.SameText(row.Parts.Status, Status) &&
                           LayerNameParts.SameText(row.Parts.Group, Group);
                case LayerFilterKind.NonStandard:
                    return row.IsStandardIssue;
                case LayerFilterKind.Unused:
                    return !row.IsUsed;
                default:
                    return true;
            }
        }
    }
}
