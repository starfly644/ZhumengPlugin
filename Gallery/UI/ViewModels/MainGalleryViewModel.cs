using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Data;
using AutoCAD_CSharp_plug_in.Gallery.GalleryCore;

namespace AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels
{
    public class MainGalleryViewModel : ViewModelBase
    {
        private const string AllTags = "（全部标签）";

        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer _searchTimer;
        private CategoryNodeViewModel _selectedNode;
        private BlockItemViewModel _selectedItem;
        private IList<BlockItemViewModel> _selectedItems = new List<BlockItemViewModel>();
        private string _searchText;
        private string _selectedTag = AllTags;
        private bool _isThumbnailView = true;
        private bool _explodeOnInsert;
        private bool _forceByLayer = true;
        private string _statusText;
        private bool _suppressRefresh;

        public MainGalleryViewModel()
        {
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); Refresh(); };

            InsertCommand = new RelayCommand(Insert, () => SelectedItem != null);
            PickImportCommand = new RelayCommand(PickImport);
            ExtractCommand = new RelayCommand(Extract);
            BatchImportCommand = new RelayCommand(BatchImport);
            GenerateThumbnailsCommand = new RelayCommand(GenerateThumbnails);
            SettingsCommand = new RelayCommand(OpenSettings);
            ExportCommand = new RelayCommand(Export);
            EditCommand = new RelayCommand(Edit, () => SelectedItem != null);
            RenameCommand = new RelayCommand(Rename, () => SelectedItem != null);
            DeleteCommand = new RelayCommand(Delete, () => SelectedItem != null);
            ToggleFavoriteCommand = new RelayCommand(ToggleFavorite, () => SelectedItem != null);
            SaveInfoCommand = new RelayCommand(SaveInfo, () => SelectedItem != null && SelectedItem.IsDirty);
            RevertInfoCommand = new RelayCommand(RevertInfo, () => SelectedItem != null && SelectedItem.IsDirty);
            LoadLayersCommand = new RelayCommand(LoadLayers);
            PurgeCommand = new RelayCommand(Purge);
            RefreshCommand = new RelayCommand(ReloadAll);
            AddRootCategoryCommand = new RelayCommand(() => AddCategory(null));
            AddSubCategoryCommand = new RelayCommand(() => AddCategory(SelectedNode?.Category), () => SelectedNode?.Category != null);
            EditCategoryCommand = new RelayCommand(EditCategory, () => SelectedNode?.Category != null);
            DeleteCategoryCommand = new RelayCommand(DeleteCategory, () => SelectedNode?.Category != null);

            GalleryContext.EnsureInitialized();
            GalleryContext.LibraryChanged += OnLibraryChanged;
            ReloadAll();
        }

        // ---------------------------------------------------------------- 绑定属性

        public ObservableCollection<CategoryNodeViewModel> Nodes { get; } = new ObservableCollection<CategoryNodeViewModel>();
        public ObservableCollection<BlockItemViewModel> Items { get; } = new ObservableCollection<BlockItemViewModel>();
        public ObservableCollection<string> Tags { get; } = new ObservableCollection<string>();
        public ObservableCollection<CategoryOption> CategoryOptions { get; } = new ObservableCollection<CategoryOption>();
        public ObservableCollection<string> LayerSuggestions { get; } = new ObservableCollection<string>();

        public CategoryNodeViewModel SelectedNode
        {
            get => _selectedNode;
            set
            {
                if (SetField(ref _selectedNode, value)) Refresh();
            }
        }

        public BlockItemViewModel SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (!SetField(ref _selectedItem, value)) return;
                OnPropertyChanged(nameof(HasSelection));
                if (value != null) ExplodeOnInsert = value.ExplodeDefault || GalleryContext.Config.ExplodeByDefault;
            }
        }

        public bool HasSelection => SelectedItem != null;

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (!SetField(ref _searchText, value)) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            }
        }

        public string SelectedTag
        {
            get => _selectedTag;
            set
            {
                if (SetField(ref _selectedTag, value) && !_suppressRefresh) Refresh();
            }
        }

        public bool IsThumbnailView
        {
            get => _isThumbnailView;
            set
            {
                if (SetField(ref _isThumbnailView, value)) OnPropertyChanged(nameof(IsListView));
            }
        }

        public bool IsListView
        {
            get => !_isThumbnailView;
            set => IsThumbnailView = !value;
        }

        public bool ExplodeOnInsert
        {
            get => _explodeOnInsert;
            set => SetField(ref _explodeOnInsert, value);
        }

        public bool ForceByLayer
        {
            get => _forceByLayer;
            set => SetField(ref _forceByLayer, value);
        }

        public string StatusText
        {
            get => _statusText;
            set => SetField(ref _statusText, value);
        }

        public ICommand InsertCommand { get; }
        public ICommand PickImportCommand { get; }
        public ICommand ExtractCommand { get; }
        public ICommand BatchImportCommand { get; }
        public ICommand GenerateThumbnailsCommand { get; }
        public ICommand SettingsCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand RenameCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand ToggleFavoriteCommand { get; }
        public ICommand SaveInfoCommand { get; }
        public ICommand RevertInfoCommand { get; }
        public ICommand LoadLayersCommand { get; }
        public ICommand PurgeCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand AddRootCategoryCommand { get; }
        public ICommand AddSubCategoryCommand { get; }
        public ICommand EditCategoryCommand { get; }
        public ICommand DeleteCategoryCommand { get; }

        /// <summary>由视图在多选变化时调用</summary>
        public void SetSelectedItems(IEnumerable<BlockItemViewModel> items) => _selectedItems = items.ToList();

        private List<BlockItem> SelectionOrCurrent()
        {
            List<BlockItem> list = _selectedItems.Select(i => i.Model).ToList();
            if (list.Count == 0 && SelectedItem != null) list.Add(SelectedItem.Model);
            return list;
        }

        private int? CurrentCategoryId => SelectedNode?.Category?.Id ?? SelectedItem?.CategoryId;

        // ---------------------------------------------------------------- 加载 / 检索

        private void OnLibraryChanged(object sender, EventArgs e) =>
            _dispatcher.BeginInvoke(new Action(ReloadAll), DispatcherPriority.Background);

        public void ReloadAll()
        {
            if (!DialogHelper.Try(() =>
            {
                GalleryContext.Index.Reload();
                Config cfg = GalleryContext.Config;
                ForceByLayer = cfg.ForceByLayer;

                RebuildTree();
                RebuildOptions();
                RebuildTags();
            })) return;

            Refresh();
        }

        private void RebuildTree()
        {
            CategoryNodeKind? kind = _selectedNode?.Kind;
            int? categoryId = _selectedNode?.Category?.Id;
            var expanded = new HashSet<int>(Flatten(Nodes).Where(n => n.IsExpanded && n.Category != null).Select(n => n.Category.Id));

            BlockIndex index = GalleryContext.Index;
            Nodes.Clear();
            Nodes.Add(new CategoryNodeViewModel(CategoryNodeKind.All, "全部图块"));

            CategoryNodeViewModel Build(Category c)
            {
                var node = new CategoryNodeViewModel(CategoryNodeKind.Category, c.DisplayName, c)
                {
                    IsExpanded = expanded.Contains(c.Id),
                };
                foreach (Category child in index.GetChildren(c.Id)) node.Children.Add(Build(child));
                return node;
            }
            foreach (Category root in index.GetRoots()) Nodes.Add(Build(root));

            Nodes.Add(new CategoryNodeViewModel(CategoryNodeKind.Favorites, "收藏夹"));
            Nodes.Add(new CategoryNodeViewModel(CategoryNodeKind.Recent, "最近使用"));

            CategoryNodeViewModel select =
                Flatten(Nodes).FirstOrDefault(n => n.Kind == kind && n.Category?.Id == categoryId) ?? Nodes[0];
            select.IsSelected = true;
            _selectedNode = select;
            OnPropertyChanged(nameof(SelectedNode));
        }

        private static IEnumerable<CategoryNodeViewModel> Flatten(IEnumerable<CategoryNodeViewModel> nodes)
        {
            foreach (CategoryNodeViewModel n in nodes)
            {
                yield return n;
                foreach (CategoryNodeViewModel c in Flatten(n.Children)) yield return c;
            }
        }

        private void RebuildOptions()
        {
            CategoryOptions.Clear();
            foreach (CategoryOption o in CategoryOption.Build(GalleryContext.Index)) CategoryOptions.Add(o);

            LayerSuggestions.Clear();
            foreach (string l in (GalleryContext.Config.LayerRules ?? new List<LayerRule>())
                     .Select(r => r.LayerName).Where(n => !string.IsNullOrWhiteSpace(n))
                     .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n))
                LayerSuggestions.Add(l);
        }

        private void RebuildTags()
        {
            string current = _selectedTag;
            _suppressRefresh = true;
            Tags.Clear();
            Tags.Add(AllTags);
            foreach (string t in GalleryContext.Index.GetAllTags()) Tags.Add(t);
            SelectedTag = Tags.Contains(current) ? current : AllTags;
            _suppressRefresh = false;
        }

        public void Refresh()
        {
            DialogHelper.Try(() =>
            {
                var query = new BlockQuery
                {
                    Keyword = SearchText,
                    Tag = SelectedTag == AllTags ? null : SelectedTag,
                };

                CategoryNodeViewModel node = SelectedNode;
                switch (node?.Kind)
                {
                    case CategoryNodeKind.Category:
                        query.CategoryIds = GalleryContext.Index.GetDescendantIds(node.Category.Id);
                        break;
                    case CategoryNodeKind.Favorites:
                        query.FavoritesOnly = true;
                        break;
                    case CategoryNodeKind.Recent:
                        query.RecentOnly = true;
                        break;
                }

                string selectedId = SelectedItem?.Id;
                IList<BlockItem> blocks = GalleryContext.Index.Search(query);
                ISet<string> favorites = GalleryContext.Index.GetFavoriteIds();
                BlockStore store = GalleryContext.Store;

                Items.Clear();
                foreach (BlockItem b in blocks)
                    Items.Add(new BlockItemViewModel(b, store.GetThumbFullPath(b), favorites.Contains(b.Id), GalleryContext.Index.GetPath));

                SelectedItem = Items.FirstOrDefault(i => i.Id == selectedId);
                _selectedItems = SelectedItem == null ? new List<BlockItemViewModel>() : new List<BlockItemViewModel> { SelectedItem };
                StatusText = $"{node?.Title ?? "全部图块"}：共 {Items.Count} 个图块";
            });
        }

        // ---------------------------------------------------------------- 插入 / 入库

        public void Insert()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;

            var options = new InsertOptions { Explode = ExplodeOnInsert, ForceByLayer = ForceByLayer };
            CadContext.RunInCommandContext(doc =>
            {
                if (GalleryContext.Insert.Insert(doc, vm.Model, options) && SelectedNode?.Kind == CategoryNodeKind.Recent)
                    _dispatcher.BeginInvoke(new Action(Refresh));
            });
        }

        private void PickImport()
        {
            int? categoryId = CurrentCategoryId;
            CadContext.RunInCommandContext(doc => GalleryWorkflows.PickImport(doc, categoryId));
        }

        private void Extract()
        {
            int? categoryId = CurrentCategoryId;
            CadContext.RunInCommandContext(doc => GalleryWorkflows.ExtractFromDrawing(doc, categoryId));
        }

        private void BatchImport() => DialogHelper.Try(() => GalleryWorkflows.BatchImportFolder(CurrentCategoryId));

        private void GenerateThumbnails()
        {
            List<BlockItem> targets = SelectionOrCurrent();
            string scope = $"选中的 {targets.Count} 个图块";
            if (targets.Count <= 1)
            {
                bool? all = DialogHelper.YesNoCancel(
                    $"重新生成缩略图：\n\n是 —— 当前列表全部 {Items.Count} 个图块\n否 —— 只生成选中的图块");
                if (all == null) return;
                if (all.Value)
                {
                    targets = Items.Select(i => i.Model).ToList();
                    scope = $"当前列表 {targets.Count} 个图块";
                }
            }
            if (targets.Count == 0) return;

            DialogHelper.Try(() =>
            {
                int n = GalleryWorkflows.RegenerateThumbnails(targets);
                foreach (BlockItemViewModel vm in Items.Where(i => targets.Contains(i.Model))) vm.ReloadThumbnail();
                StatusText = $"已为{scope}中的 {n} 个生成缩略图";
            });
        }

        private void Export() => DialogHelper.Try(() => GalleryWorkflows.Export(SelectionOrCurrent()));

        private void LoadLayers() => CadContext.RunInCommandContext(GalleryWorkflows.LoadLayerTemplate);

        private void Purge() => CadContext.RunInCommandContext(GalleryWorkflows.Purge);

        private void OpenSettings()
        {
            Config updated = SettingDialog.Edit(GalleryContext.Config);
            if (updated != null) DialogHelper.Try(() => GalleryContext.ApplyConfig(updated));
        }

        // ---------------------------------------------------------------- 块管理

        private void Edit()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;

            BlockItem copy = vm.Model.Clone();
            if (!BlockEditDialog.Edit(copy, vm.Thumbnail, "编辑图块信息")) return;
            if (DialogHelper.Try(() => GalleryContext.Store.Update(copy))) GalleryContext.NotifyChanged();
        }

        private void Rename()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;

            string name = PromptDialog.Ask("重命名图块", "新名称：", vm.Name);
            if (name == null || name == vm.Name) return;

            BlockItem copy = vm.Model.Clone();
            copy.Name = name;
            if (DialogHelper.Try(() => GalleryContext.Store.Update(copy))) GalleryContext.NotifyChanged();
        }

        private void Delete()
        {
            List<BlockItem> targets = SelectionOrCurrent();
            if (targets.Count == 0) return;

            string names = string.Join("、", targets.Take(5).Select(t => t.Name)) + (targets.Count > 5 ? " 等" : "");
            if (!DialogHelper.Confirm($"确定从图库中删除 {targets.Count} 个图块（{names}）？\n\n对应的 DWG 文件和缩略图也会一起删除，且不可恢复。"))
                return;

            DialogHelper.Try(() =>
            {
                foreach (BlockItem b in targets) GalleryContext.Store.Delete(b);
            });
            GalleryContext.NotifyChanged();
        }

        private void ToggleFavorite()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;

            bool favorite = !vm.IsFavorite;
            if (!DialogHelper.Try(() => GalleryContext.Store.SetFavorite(vm.Model, favorite))) return;
            vm.IsFavorite = favorite;
            if (SelectedNode?.Kind == CategoryNodeKind.Favorites) Refresh();
        }

        private void SaveInfo()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;

            BlockItem m = vm.Model;
            if (string.IsNullOrWhiteSpace(m.Name))
            {
                DialogHelper.Error("图块名称不能为空。");
                return;
            }
            if (!string.IsNullOrWhiteSpace(m.LayerTemplate) && !CadLayerHelper.IsValidName(m.LayerTemplate.Trim()))
            {
                DialogHelper.Error($"图层名 \"{m.LayerTemplate}\" 包含非法字符。");
                return;
            }

            if (DialogHelper.Try(() => GalleryContext.Store.Update(m)))
            {
                vm.IsDirty = false;
                GalleryContext.NotifyChanged();
            }
        }

        private void RevertInfo()
        {
            BlockItemViewModel vm = SelectedItem;
            if (vm == null) return;
            BlockItem fresh = GalleryContext.Repository.GetBlock(vm.Id);
            if (fresh != null) vm.Reset(fresh, GalleryContext.Store.GetThumbFullPath(fresh));
        }

        // ---------------------------------------------------------------- 分类维护

        private void AddCategory(Category parent)
        {
            var c = new Category
            {
                ParentId = parent?.Id,
                Name = "新分类",
                SortOrder = parent == null
                    ? GalleryContext.Index.GetRoots().Count()
                    : GalleryContext.Index.GetChildren(parent.Id).Count(),
            };
            if (!CategoryEditDialog.Edit(c, parent == null ? "新建一级分类" : $"新建子分类（{parent.DisplayName}）")) return;
            if (DialogHelper.Try(() => GalleryContext.Index.AddCategory(c))) GalleryContext.NotifyChanged();
        }

        private void EditCategory()
        {
            Category c = SelectedNode?.Category?.Clone();
            if (c == null) return;
            if (!CategoryEditDialog.Edit(c, "编辑分类")) return;
            if (DialogHelper.Try(() => GalleryContext.Index.UpdateCategory(c))) GalleryContext.NotifyChanged();
        }

        private void DeleteCategory()
        {
            Category c = SelectedNode?.Category;
            if (c == null) return;
            if (!DialogHelper.Confirm($"确定删除分类“{c.DisplayName}”及其全部子分类？")) return;
            if (DialogHelper.Try(() => GalleryContext.Index.DeleteCategory(c.Id))) GalleryContext.NotifyChanged();
        }
    }
}
