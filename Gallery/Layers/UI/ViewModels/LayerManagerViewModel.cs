using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;
using AcWindows = Autodesk.AutoCAD.Windows;
using WinForms = System.Windows.Forms;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI.ViewModels
{
    public class LayerManagerViewModel : ViewModelBase, IDisposable
    {
        public const string AllSuffixes = "（全部后缀）";
        public const string NoSuffix = "（无后缀）";

        private readonly LayerWatcher _watcher;
        private List<LayerRowViewModel> _rows = new List<LayerRowViewModel>();
        private List<LayerRowViewModel> _selected = new List<LayerRowViewModel>();
        private ListCollectionView _rowsView;
        private LayerFilterNodeViewModel _selectedNode;
        private string _searchText;
        private string _selectedSuffix = AllSuffixes;
        private string _currentLayerText;
        private string _statusText;
        private bool _syncToCad = true;
        private Database _syncedDb;
        private string _syncedKey;

        public LayerManagerViewModel()
        {
            ToggleOnCommand = new RelayCommand(p => Toggle(p, LayerToggle.On));
            ToggleFreezeCommand = new RelayCommand(p => Toggle(p, LayerToggle.Freeze));
            ToggleLockCommand = new RelayCommand(p => Toggle(p, LayerToggle.Lock));
            TogglePlotCommand = new RelayCommand(p => Toggle(p, LayerToggle.Plot));
            ToggleVpFreezeCommand = new RelayCommand(p => Toggle(p, LayerToggle.VpFreeze));
            ColorCommand = new RelayCommand(p => PickColor(p as LayerRowViewModel));
            LinetypeCommand = new RelayCommand(p => PickLinetype(p as LayerRowViewModel));
            LineWeightCommand = new RelayCommand(p => PickLineWeight(p as LayerRowViewModel));

            NewLayerCommand = new RelayCommand(NewLayer, () => CadContext.ActiveDocument != null);
            SetCurrentCommand = new RelayCommand(p => SetCurrent(p as LayerRowViewModel ?? _selected.FirstOrDefault()),
                p => (p as LayerRowViewModel ?? _selected.FirstOrDefault()) != null);
            PickCurrentCommand = new RelayCommand(LayerService.SetCurrentByPick, () => CadContext.ActiveDocument != null);
            EnsureStandardCommand = new RelayCommand(EnsureStandard, () => CadContext.ActiveDocument != null);
            ApplyStandardCommand = new RelayCommand(ApplyStandard, () => _selected.Count > 0);
            WriteBackCommand = new RelayCommand(WriteBack, () => _selected.Count > 0);
            EditStandardCommand = new RelayCommand(() => EditStandard(LayerStandardDialog.LayersTab));
            EditCodesCommand = new RelayCommand(() => EditStandard(LayerStandardDialog.CodesTab));
            RefreshCommand = new RelayCommand(Reload);
            CommandSettingsCommand = new RelayCommand(Gallery.Commands.CommandSettingsDialog.Edit);
            NodeActionCommand = new RelayCommand(p => NodeAction(p as string), p => SelectedNode != null);
            BatchCommand = new RelayCommand(p => Batch(p as string), p => _selected.Count > 0);
            DeleteCommand = new RelayCommand(DeleteLayers, () => _selected.Count > 0);
            MoveObjectsHereCommand = new RelayCommand(
                p => LayerService.MoveSelectionToLayer((p as LayerRowViewModel ?? _selected.FirstOrDefault()).Info.Id),
                p => _selected.Count == 1 || p is LayerRowViewModel);
            ShowObjectsCommand = new RelayCommand(ShowObjects, () => _selected.Count > 0);

            LayerStandardStore.Changed += OnStandardChanged;
            _watcher = new LayerWatcher();
            _watcher.Changed += (s, e) => Reload();

            BuildNodes();
            RebuildSuffixOptions();
            Reload();
        }

        // ---------------------------------------------------------------- 绑定属性

        public LayerStandard Standard => LayerStandardStore.Current;

        public ObservableCollection<LayerFilterNodeViewModel> Nodes { get; } = new ObservableCollection<LayerFilterNodeViewModel>();
        public ObservableCollection<string> SuffixOptions { get; } = new ObservableCollection<string>();

        public ListCollectionView RowsView
        {
            get => _rowsView;
            private set => SetField(ref _rowsView, value);
        }

        public LayerFilterNodeViewModel SelectedNode
        {
            get => _selectedNode;
            set
            {
                if (!SetField(ref _selectedNode, value)) return;
                RefreshFilter();
                SyncCadFilter();
            }
        }

        /// <summary>选中分类时，同步设置图纸的当前图层过滤器，让 CAD 图层下拉列表只显示该分类</summary>
        public bool SyncToCad
        {
            get => _syncToCad;
            set
            {
                if (SetField(ref _syncToCad, value)) SyncCadFilter();
            }
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetField(ref _searchText, value)) RefreshFilter();
            }
        }

        public string SelectedSuffix
        {
            get => _selectedSuffix;
            set
            {
                if (SetField(ref _selectedSuffix, value)) RefreshFilter();
            }
        }

        public string CurrentLayerText
        {
            get => _currentLayerText;
            private set => SetField(ref _currentLayerText, value);
        }

        public string StatusText
        {
            get => _statusText;
            set => SetField(ref _statusText, value);
        }

        public int SelectedCount => _selected.Count;

        /// <summary>列表中只选中一个属于 db 的图层时返回它，否则返回 Null</summary>
        public ObjectId SingleSelectedLayer(Database db)
        {
            if (_selected.Count != 1) return ObjectId.Null;
            ObjectId id = _selected[0].Info.Id;
            return id.Database == db && !id.IsErased ? id : ObjectId.Null;
        }

        public ICommand ToggleOnCommand { get; }
        public ICommand ToggleFreezeCommand { get; }
        public ICommand ToggleLockCommand { get; }
        public ICommand TogglePlotCommand { get; }
        public ICommand ToggleVpFreezeCommand { get; }
        public ICommand ColorCommand { get; }
        public ICommand LinetypeCommand { get; }
        public ICommand LineWeightCommand { get; }
        public ICommand NewLayerCommand { get; }
        public ICommand SetCurrentCommand { get; }
        public ICommand PickCurrentCommand { get; }
        public ICommand EnsureStandardCommand { get; }
        public ICommand ApplyStandardCommand { get; }
        public ICommand WriteBackCommand { get; }
        public ICommand EditStandardCommand { get; }
        public ICommand EditCodesCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand CommandSettingsCommand { get; }
        public ICommand NodeActionCommand { get; }
        public ICommand BatchCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand MoveObjectsHereCommand { get; }
        public ICommand ShowObjectsCommand { get; }

        /// <summary>行集合被整体替换后触发，参数为替换前选中的图层名，供视图恢复选择</summary>
        public event EventHandler<IList<string>> RowsReplaced;

        public void SetSelectedRows(IEnumerable<LayerRowViewModel> rows)
        {
            _selected = rows.ToList();
            OnPropertyChanged(nameof(SelectedCount));
        }

        // ---------------------------------------------------------------- 加载 / 筛选

        public void Reload()
        {
            Document doc = CadContext.ActiveDocument;
            List<LayerInfo> infos = new List<LayerInfo>();
            if (doc != null && !DialogHelper.Try(() => infos = CadContext.RunLocked(d => LayerService.GetLayers(d.Database))))
                return;

            LayerStandard std = Standard;
            bool sameSet = infos.Count == _rows.Count &&
                           infos.Select(i => i.Id).SequenceEqual(_rows.Select(r => r.Info.Id));
            if (sameSet)
            {
                for (int i = 0; i < infos.Count; i++) _rows[i].Update(infos[i], std);
                if (SelectedNode != null && (SelectedNode.Kind == LayerFilterKind.NonStandard || SelectedNode.Kind == LayerFilterKind.Unused))
                    RowsView.Refresh();
            }
            else
            {
                List<string> selectedNames = _selected.Select(r => r.Name).ToList();
                _rows = infos.Select(i => new LayerRowViewModel(i, std, OnTransparencyEdited, OnDescriptionEdited)).ToList();
                RowsView = new ListCollectionView(_rows) { Filter = FilterRow };
                _selected = new List<LayerRowViewModel>();
                RowsReplaced?.Invoke(this, selectedNames);
            }

            UpdateCounts();
            LayerRowViewModel current = _rows.FirstOrDefault(r => r.IsCurrent);
            CurrentLayerText = doc == null ? "（没有打开的图纸）" : "当前图层：" + (current?.Name ?? "");
            StatusText = doc == null ? "" : $"共 {_rows.Count} 个图层，不符合标准 {_rows.Count(r => r.IsStandardIssue)} 个";
            SyncCadFilter();
        }

        private bool FilterRow(object o)
        {
            var row = (LayerRowViewModel)o;
            if (SelectedNode != null && !SelectedNode.Matches(row)) return false;

            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                string k = SearchText.Trim();
                bool hit = row.Name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           (row.Description ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit) return false;
            }

            if (SelectedSuffix == NoSuffix) return row.Parts != null && row.Parts.Suffix == null;
            if (!string.IsNullOrEmpty(SelectedSuffix) && SelectedSuffix != AllSuffixes)
                return row.Parts != null && LayerNameParts.SameText(row.Parts.Suffix, SelectedSuffix);
            return true;
        }

        private void RefreshFilter() => RowsView?.Refresh();

        /// <summary>
        /// 状态 / 分组按图层名通配符过滤；非标准 / 未使用无法用表达式描述，按当前匹配的图层建组过滤器，集合变化时重建。
        /// 与上次写入的内容相同时不再修改图纸。
        /// </summary>
        private void SyncCadFilter()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null)
            {
                _syncedDb = null;
                return;
            }

            LayerFilterNodeViewModel node = SyncToCad ? SelectedNode : null;
            string sep = LayerNameParts.Separator.ToString();
            string pattern = null;
            List<ObjectId> ids = null;
            string key;
            switch (node?.Kind)
            {
                case LayerFilterKind.Status:
                    pattern = LayerFilterSync.Escape(node.Status) + sep + "*" + sep + "*";
                    key = pattern;
                    break;
                case LayerFilterKind.Group:
                    pattern = LayerFilterSync.Escape(node.Status) + sep + LayerFilterSync.Escape(node.Group) + sep + "*";
                    key = pattern;
                    break;
                case LayerFilterKind.NonStandard:
                case LayerFilterKind.Unused:
                    ids = Ids(_rows.Where(node.Matches));
                    key = node.Key + "|" + string.Join(",", ids.Select(i => i.Handle.ToString()));
                    break;
                default:
                    key = "";
                    break;
            }
            if (_syncedDb == doc.Database && _syncedKey == key) return;
            _syncedDb = doc.Database;
            _syncedKey = key;

            try
            {
                if (pattern != null) LayerFilterSync.ApplyByName(pattern);
                else if (ids != null) LayerFilterSync.ApplyByIds(ids);
                else LayerFilterSync.Clear();
            }
            catch (Exception ex)
            {
                StatusText = "同步 CAD 图层过滤器失败：" + ex.Message;
            }
        }

        private void BuildNodes()
        {
            string selectedKey = _selectedNode?.Key;
            var expanded = new HashSet<string>(Flatten(Nodes).Where(n => n.IsExpanded).Select(n => n.Key));

            LayerStandard std = Standard;
            Nodes.Clear();
            Nodes.Add(new LayerFilterNodeViewModel(LayerFilterKind.All, "全部图层"));
            foreach (CodeItem s in std.Statuses)
            {
                var node = new LayerFilterNodeViewModel(LayerFilterKind.Status, s.DisplayName, s.Code);
                foreach (CodeItem g in std.GroupsOf(s.Code))
                    node.Children.Add(new LayerFilterNodeViewModel(LayerFilterKind.Group, g.DisplayName, s.Code, g.Code));
                Nodes.Add(node);
            }
            Nodes.Add(new LayerFilterNodeViewModel(LayerFilterKind.NonStandard, "非标准 / 命名不规范"));
            Nodes.Add(new LayerFilterNodeViewModel(LayerFilterKind.Unused, "未使用图层"));

            foreach (LayerFilterNodeViewModel n in Flatten(Nodes)) n.IsExpanded = expanded.Contains(n.Key);
            LayerFilterNodeViewModel select = Flatten(Nodes).FirstOrDefault(n => n.Key == selectedKey) ?? Nodes[0];
            select.IsSelected = true;
            _selectedNode = select;
            OnPropertyChanged(nameof(SelectedNode));
            UpdateCounts();
        }

        private void UpdateCounts()
        {
            foreach (LayerFilterNodeViewModel n in Flatten(Nodes)) n.Count = _rows.Count(n.Matches);
        }

        private static IEnumerable<LayerFilterNodeViewModel> Flatten(IEnumerable<LayerFilterNodeViewModel> nodes)
        {
            foreach (LayerFilterNodeViewModel n in nodes)
            {
                yield return n;
                foreach (LayerFilterNodeViewModel c in Flatten(n.Children)) yield return c;
            }
        }

        private void RebuildSuffixOptions()
        {
            string current = _selectedSuffix;
            SuffixOptions.Clear();
            SuffixOptions.Add(AllSuffixes);
            SuffixOptions.Add(NoSuffix);
            foreach (CodeItem s in Standard.Suffixes) SuffixOptions.Add(s.Code);
            _selectedSuffix = SuffixOptions.Contains(current) ? current : AllSuffixes;
            OnPropertyChanged(nameof(SelectedSuffix));
        }

        private void OnStandardChanged(object sender, EventArgs e)
        {
            BuildNodes();
            RebuildSuffixOptions();
            _rows = new List<LayerRowViewModel>();
            Reload();
        }

        // ---------------------------------------------------------------- 行内操作

        private enum LayerToggle { On, Freeze, Lock, Plot, VpFreeze }

        /// <summary>点在已选中的行上时作用于全部选中行，否则只作用于这一行（与 AutoCAD 图层特性管理器一致）</summary>
        private List<LayerRowViewModel> Targets(LayerRowViewModel row)
        {
            if (row == null) return _selected.ToList();
            return _selected.Contains(row) ? _selected.ToList() : new List<LayerRowViewModel> { row };
        }

        private static List<ObjectId> Ids(IEnumerable<LayerRowViewModel> rows) => rows.Select(r => r.Info.Id).ToList();

        private void Toggle(object parameter, LayerToggle kind)
        {
            var row = parameter as LayerRowViewModel;
            if (row == null) return;
            List<ObjectId> ids = Ids(Targets(row));

            DialogHelper.Try(() =>
            {
                LayerApplyResult r;
                switch (kind)
                {
                    case LayerToggle.On:
                        bool off = row.IsOn;
                        r = LayerService.Apply(ids, l => l.IsOff = off);
                        break;
                    case LayerToggle.Freeze:
                        bool freeze = !row.IsFrozen;
                        r = LayerService.Apply(ids, l => l.IsFrozen = freeze, freezes: freeze, regen: true);
                        break;
                    case LayerToggle.Lock:
                        bool locked = !row.IsLocked;
                        r = LayerService.Apply(ids, l => l.IsLocked = locked);
                        break;
                    case LayerToggle.Plot:
                        bool plot = !row.IsPlottable;
                        r = LayerService.Apply(ids, l => l.IsPlottable = plot);
                        break;
                    default:
                        bool vpFreeze = !row.VpFreeze;
                        r = LayerService.Apply(ids, l => l.ViewportVisibilityDefault = vpFreeze);
                        break;
                }
                if (r.SkippedCurrent != null) StatusText = $"当前图层 {r.SkippedCurrent} 不能冻结，已跳过";
            });
        }

        // row 为 null 时作用于全部选中行，对话框初值取第一行

        private void PickColor(LayerRowViewModel row)
        {
            LayerRowViewModel first = row ?? _selected.FirstOrDefault();
            if (first == null) return;
            var dlg = new AcWindows.ColorDialog { Color = first.Info.Color, IncludeByBlockByLayer = false };
            if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
            DialogHelper.Try(() => LayerService.SetColor(Ids(Targets(row)), dlg.Color));
        }

        private void PickLinetype(LayerRowViewModel row)
        {
            Document doc = CadContext.ActiveDocument;
            LayerRowViewModel first = row ?? _selected.FirstOrDefault();
            if (first == null || doc == null) return;

            ObjectId linetypeId;
            // 对话框里可以加载线型，需要文档锁
            using (doc.LockDocument())
            {
                var dlg = new AcWindows.LinetypeDialog { IncludeByBlockByLayer = false, Linetype = first.Info.LinetypeId };
                if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
                linetypeId = dlg.Linetype;
            }
            if (!linetypeId.IsNull) DialogHelper.Try(() => LayerService.SetLinetype(Ids(Targets(row)), linetypeId));
        }

        private void PickLineWeight(LayerRowViewModel row)
        {
            LayerRowViewModel first = row ?? _selected.FirstOrDefault();
            if (first == null) return;
            var dlg = new AcWindows.LineWeightDialog
            {
                IncludeByBlockByLayer = false,
                LineWeight = LayerService.ToLineWeight(first.Info.LineWeight),
            };
            if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
            DialogHelper.Try(() => LayerService.SetLineWeight(Ids(Targets(row)), dlg.LineWeight));
        }

        // ---------------------------------------------------------------- 删除 / 查看对象

        private void DeleteLayers()
        {
            List<LayerRowViewModel> rows = _selected.ToList();
            if (rows.Count == 0) return;

            LayerDeleteCheck check = null;
            if (!DialogHelper.Try(() => check = LayerService.CheckDelete(Ids(rows)))) return;

            ObjectId mergeTo = ObjectId.Null, newCurrent = ObjectId.Null;
            if (check.WithObjects.Count > 0 || check.Current != null)
            {
                var deleting = new HashSet<ObjectId>(rows.Where(r => !LayerStandard.IsSystemLayer(r.Name)).Select(r => r.Info.Id));
                List<string> targets = _rows.Where(r => !deleting.Contains(r.Info.Id)).Select(r => r.Name).ToList();
                if (targets.Count == 0)
                {
                    DialogHelper.Error("没有可作为目标的图层。");
                    return;
                }
                LayerDeleteChoice choice = LayerDeleteDialog.Show(rows.Select(r => r.Name).ToList(), check, targets);
                if (choice == null) return;
                mergeTo = IdOf(choice.MergeTo);
                newCurrent = IdOf(choice.NewCurrent);
            }
            else
            {
                string names = string.Join("\n", rows.Take(10).Select(r => "  " + r.Name)) + (rows.Count > 10 ? $"\n  …… 共 {rows.Count} 个" : "");
                if (!DialogHelper.Confirm($"删除选中的 {rows.Count} 个图层？\n\n{names}")) return;
            }

            LayerDeleteResult result = null;
            if (!DialogHelper.Try(() => result = LayerService.Delete(Ids(rows), mergeTo, newCurrent))) return;

            List<KeyValuePair<string, string>> skipped = result.Skipped;
            StatusText = $"已删除 {result.Deleted} 个图层" +
                         (result.MovedObjects > 0 ? $"，{result.MovedObjects} 个对象移到“{_rows.FirstOrDefault(r => r.Info.Id == mergeTo)?.Name}”" : "") +
                         (skipped.Count > 0 ? $"，跳过 {skipped.Count} 个" : "");
            if (skipped.Count > 0)
            {
                string list = string.Join("\n\n", skipped.Take(10).Select(kv => $"{kv.Key}\n    {kv.Value}")) +
                              (skipped.Count > 10 ? $"\n\n…… 共 {skipped.Count} 个" : "");
                DialogHelper.Info($"已删除 {result.Deleted} 个图层，以下 {skipped.Count} 个未删除：\n\n{list}");
            }
        }

        private ObjectId IdOf(string layerName)
        {
            if (layerName == null) return ObjectId.Null;
            return _rows.FirstOrDefault(r => string.Equals(r.Name, layerName, StringComparison.OrdinalIgnoreCase))?.Info.Id ?? ObjectId.Null;
        }

        private void ShowObjects()
        {
            Document doc = CadContext.ActiveDocument;
            if (doc == null || _selected.Count == 0) return;
            LayerObjectsWindow.Show(doc, _selected.ToDictionary(r => r.Info.Id, r => r.Name));
        }

        // ---------------------------------------------------------------- 选中行批量设置

        private void Batch(string action)
        {
            List<LayerRowViewModel> rows = _selected.ToList();
            if (rows.Count == 0 || string.IsNullOrEmpty(action)) return;
            List<ObjectId> ids = Ids(rows);

            switch (action)
            {
                case "color": PickColor(null); return;
                case "linetype": PickLinetype(null); return;
                case "lineweight": PickLineWeight(null); return;
                case "transparency":
                    string t = PromptDialog.Ask("批量设置透明度", $"选中 {rows.Count} 个图层，透明度（0~90）：", rows[0].Transparency.ToString());
                    if (t == null) return;
                    if (!int.TryParse(t, out int percent) || percent < 0 || percent > 90)
                    {
                        DialogHelper.Error("透明度应为 0~90 的整数。");
                        return;
                    }
                    if (DialogHelper.Try(() => LayerService.SetTransparency(ids, percent)))
                        StatusText = $"已将 {rows.Count} 个图层的透明度设为 {percent}";
                    return;
                case "description":
                    string d = PromptDialog.Ask("批量设置说明", $"选中 {rows.Count} 个图层，说明（留空则清除）：", rows[0].Description, allowEmpty: true);
                    if (d == null) return;
                    if (DialogHelper.Try(() => LayerService.SetDescription(ids, d)))
                        StatusText = $"已设置 {rows.Count} 个图层的说明";
                    return;
            }

            DialogHelper.Try(() =>
            {
                LayerApplyResult r;
                switch (action)
                {
                    case "on": r = LayerService.Apply(ids, l => l.IsOff = false); break;
                    case "off": r = LayerService.Apply(ids, l => l.IsOff = true); break;
                    case "freeze": r = LayerService.Apply(ids, l => l.IsFrozen = true, freezes: true, regen: true); break;
                    case "thaw": r = LayerService.Apply(ids, l => l.IsFrozen = false, regen: true); break;
                    case "lock": r = LayerService.Apply(ids, l => l.IsLocked = true); break;
                    case "unlock": r = LayerService.Apply(ids, l => l.IsLocked = false); break;
                    case "plot": r = LayerService.Apply(ids, l => l.IsPlottable = true); break;
                    case "noplot": r = LayerService.Apply(ids, l => l.IsPlottable = false); break;
                    case "vpfreeze": r = LayerService.Apply(ids, l => l.ViewportVisibilityDefault = true); break;
                    case "vpthaw": r = LayerService.Apply(ids, l => l.ViewportVisibilityDefault = false); break;
                    default: return;
                }
                StatusText = $"已处理 {r.Changed} 个图层" +
                             (r.SkippedCurrent != null ? $"（当前图层 {r.SkippedCurrent} 不能冻结，已跳过）" : "");
            });
        }

        private void OnTransparencyEdited(LayerRowViewModel row, int percent) =>
            DialogHelper.Try(() => LayerService.SetTransparency(Ids(Targets(row)), percent));

        private void OnDescriptionEdited(LayerRowViewModel row, string description) =>
            DialogHelper.Try(() => LayerService.SetDescription(new[] { row.Info.Id }, description));

        private void SetCurrent(LayerRowViewModel row)
        {
            if (row == null) return;
            if (DialogHelper.Try(() => LayerService.SetCurrent(row.Info.Id))) StatusText = $"当前图层：{row.Name}";
        }

        // ---------------------------------------------------------------- 节点批量操作

        private void NodeAction(string action)
        {
            LayerFilterNodeViewModel node = SelectedNode;
            if (node == null || string.IsNullOrEmpty(action)) return;
            List<ObjectId> ids = Ids(_rows.Where(node.Matches));
            if (ids.Count == 0) return;

            DialogHelper.Try(() =>
            {
                LayerApplyResult r = null;
                switch (action)
                {
                    case "on": r = LayerService.Apply(ids, l => l.IsOff = false); break;
                    case "off": r = LayerService.Apply(ids, l => l.IsOff = true); break;
                    case "freeze": r = LayerService.Apply(ids, l => l.IsFrozen = true, freezes: true, regen: true); break;
                    case "thaw": r = LayerService.Apply(ids, l => l.IsFrozen = false, regen: true); break;
                    case "lock": r = LayerService.Apply(ids, l => l.IsLocked = true); break;
                    case "unlock": r = LayerService.Apply(ids, l => l.IsLocked = false); break;
                    case "isolate": LayerService.Isolate(ids); break;
                }
                StatusText = action == "isolate"
                    ? $"只显示“{node.BaseTitle}”中的 {ids.Count} 个图层"
                    : $"“{node.BaseTitle}”：已处理 {r?.Changed ?? 0} 个图层" +
                      (r?.SkippedCurrent != null ? $"（当前图层 {r.SkippedCurrent} 不能冻结）" : "");
            });
        }

        // ---------------------------------------------------------------- 新建 / 标准

        private void NewLayer()
        {
            LayerFilterNodeViewModel node = SelectedNode;
            NewLayerResult result = NewLayerDialog.Show(Standard, node?.Status, node?.Group);
            if (result == null) return;

            int n = 0;
            if (DialogHelper.Try(() => n = LayerService.Create(result.Layers, result.SetCurrent ? result.CurrentName : null)))
            {
                StatusText = n > 0 ? $"已新建 {n} 个图层" : "图层已存在";
                if (result.SetCurrent) StatusText += $"，当前图层：{result.CurrentName}";
            }
        }

        private void EnsureStandard()
        {
            List<string> statuses = null;
            string status = SelectedNode?.Status;
            if (status != null)
            {
                bool? all = DialogHelper.YesNoCancel($"补齐图纸中缺少的标准图层：\n\n是 —— 全部状态\n否 —— 只补齐 {status}");
                if (all == null) return;
                if (!all.Value) statuses = new List<string> { status };
            }
            else if (!DialogHelper.Confirm($"按图层标准补齐图纸中缺少的图层（标准共 {Standard.Layers.Count} 个）？"))
            {
                return;
            }

            int n = 0;
            if (DialogHelper.Try(() => n = LayerService.EnsureStandardLayers(Standard, statuses)))
                StatusText = n > 0 ? $"已补齐 {n} 个标准图层" : "标准图层已齐全";
        }

        private void ApplyStandard()
        {
            List<LayerRowViewModel> rows = _selected.Where(r => r.Check == LayerCheckResult.Ok).ToList();
            if (rows.Count == 0)
            {
                DialogHelper.Info("选中的图层都不在标准清单中，无法按标准修复。");
                return;
            }
            if (!DialogHelper.Confirm($"把 {rows.Count} 个图层的颜色、线型、线宽、透明度、打印、新视口冻结恢复为标准值？")) return;

            int n = 0;
            if (DialogHelper.Try(() => n = LayerService.ApplyStandard(rows.Select(r => r.Info), Standard)))
                StatusText = $"已按标准修复 {n} 个图层";
        }

        private void WriteBack()
        {
            List<LayerRowViewModel> rows = _selected.Where(r => r.Parts != null).ToList();
            int skipped = _selected.Count - rows.Count;
            if (rows.Count == 0)
            {
                DialogHelper.Info("选中的图层都不符合四段式命名，不能写入标准。");
                return;
            }

            int added = rows.Count(r => Standard.Find(r.Name) == null);
            string msg = $"把 {rows.Count} 个图层当前的属性写入图层标准？\n其中更新 {rows.Count - added} 个，新增 {added} 个。";
            if (skipped > 0) msg += $"\n命名不规范的 {skipped} 个图层将跳过。";
            if (!DialogHelper.Confirm(msg)) return;

            LayerStandard std = Standard.Clone();
            foreach (LayerRowViewModel r in rows)
            {
                LayerSpec actual = r.Info.ToSpec();
                LayerSpec spec = std.Find(r.Name);
                if (spec == null)
                {
                    std.Layers.Add(actual);
                    std.Invalidate();
                }
                else
                {
                    spec.CopyPropertiesFrom(actual);
                    if (!string.IsNullOrWhiteSpace(actual.Description)) spec.Description = actual.Description;
                }
            }
            if (DialogHelper.Try(() => LayerStandardStore.SaveCurrent(std)))
                StatusText = $"已写入图层标准：更新 {rows.Count - added} 个，新增 {added} 个";
        }

        private void EditStandard(int tab)
        {
            LayerStandard edited = LayerStandardDialog.Edit(Standard.Clone(), out Dictionary<string, string> renames, tab);
            if (edited == null || !DialogHelper.Try(() => LayerStandardStore.SaveCurrent(edited))) return;
            StatusText = "图层标准已保存";
            RenameDrawingLayers(renames);
        }

        /// <summary>编码改名后，询问是否把当前图纸里对应的图层也改名</summary>
        private void RenameDrawingLayers(Dictionary<string, string> renames)
        {
            if (renames.Count == 0 || CadContext.ActiveDocument == null) return;
            var existing = new HashSet<string>(_rows.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> inDrawing = renames.Where(kv => existing.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            if (inDrawing.Count == 0) return;

            string sample = string.Join("\n", inDrawing.Take(5).Select(kv => $"{kv.Key} → {kv.Value}")) + (inDrawing.Count > 5 ? "\n……" : "");
            if (!DialogHelper.Confirm($"当前图纸中有 {inDrawing.Count} 个图层使用了修改前的编码，是否一起改名？\n\n{sample}")) return;

            int n = 0;
            List<string> conflicts = null;
            if (!DialogHelper.Try(() => n = LayerService.Rename(inDrawing, out conflicts))) return;
            StatusText = $"图层标准已保存，图纸中已改名 {n} 个图层";
            if (conflicts?.Count > 0)
                DialogHelper.Info($"以下 {conflicts.Count} 个图层的新名称在图纸中已存在，未改名：\n" + string.Join("\n", conflicts.Take(10)));
        }

        public void Dispose()
        {
            LayerStandardStore.Changed -= OnStandardChanged;
            _watcher.Dispose();
        }
    }
}
