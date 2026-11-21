using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI
{
    public partial class LayerStandardDialog : Window
    {
        public const int LayersTab = 0;
        public const int CodesTab = 1;

        private const string JsonFilter = "图层标准 (*.json)|*.json";

        private ObservableCollection<CodeItem> _statuses;
        private ObservableCollection<CodeItem> _groups;
        private ObservableCollection<CodeItem> _suffixes;
        private ObservableCollection<LayerSpec> _layers;
        private ListCollectionView _layersView;
        private LayerStandard _result;

        // 编码字典行 → 打开对话框（或上次同步）时的类别和编码，用来识别改名和删除；新增的行不在其中
        private Dictionary<CodeItem, Tuple<CodeKind, string>> _originalCodes = new Dictionary<CodeItem, Tuple<CodeKind, string>>();

        // 累计的图层改名（旧名 → 新名），保存后用于同步图纸中的图层
        private Dictionary<string, string> _renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private LayerStandardDialog(LayerStandard std, int tab)
        {
            InitializeComponent();
            Load(std);
            Tabs.SelectedIndex = tab;
        }

        /// <summary>编辑 std 的副本，保存返回新标准，取消返回 null。renames 为因编码修改而改名的图层（旧名 → 新名）。</summary>
        public static LayerStandard Edit(LayerStandard std, out Dictionary<string, string> renames, int tab = LayersTab)
        {
            var dlg = new LayerStandardDialog(std, tab);
            bool ok = DialogHelper.ShowDialog(dlg);
            renames = ok ? dlg._renames : new Dictionary<string, string>();
            return ok ? dlg._result : null;
        }

        private void Load(LayerStandard std)
        {
            _statuses = new ObservableCollection<CodeItem>(std.Statuses.Select(c => c.Clone()));
            _groups = new ObservableCollection<CodeItem>(std.Groups.Select(c => c.Clone()));
            _suffixes = new ObservableCollection<CodeItem>(std.Suffixes.Select(c => c.Clone()));
            _layers = new ObservableCollection<LayerSpec>(std.Layers.Select(l => l.Clone()));
            _layers.CollectionChanged += (s, e) => UpdateCount();
            RememberCodes();
            _renames.Clear();

            StatusGrid.ItemsSource = _statuses;
            GroupGrid.ItemsSource = _groups;
            SuffixGrid.ItemsSource = _suffixes;
            _layersView = new ListCollectionView(_layers) { Filter = FilterLayer };
            LayerGrid.ItemsSource = _layersView;
            UpdateCount();
        }

        private void RememberCodes()
        {
            _originalCodes = new Dictionary<CodeItem, Tuple<CodeKind, string>>();
            void Add(IEnumerable<CodeItem> items, CodeKind kind)
            {
                foreach (CodeItem c in items.Where(c => !string.IsNullOrWhiteSpace(c.Code)))
                    _originalCodes[c] = Tuple.Create(kind, c.Code.Trim());
            }
            Add(_statuses, CodeKind.Status);
            Add(_groups, CodeKind.Group);
            Add(_suffixes, CodeKind.Suffix);
        }

        private bool FilterLayer(object o)
        {
            string k = SearchBox?.Text?.Trim();
            if (string.IsNullOrEmpty(k)) return true;
            var l = (LayerSpec)o;
            return (l.Name ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   (l.Description ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (_layersView == null) return;
            if (_layersView.IsAddingNew) _layersView.CommitNew();
            if (_layersView.IsEditingItem) _layersView.CommitEdit();
            _layersView.Refresh();
        }

        private void UpdateCount() => LayerCountText.Text = $"共 {_layers.Count} 个图层";

        // ---------------------------------------------------------------- 编码修改同步到图层清单

        private void CommitGrids()
        {
            LayerGrid.CommitEdit(DataGridEditingUnit.Row, true);
            StatusGrid.CommitEdit(DataGridEditingUnit.Row, true);
            GroupGrid.CommitEdit(DataGridEditingUnit.Row, true);
            SuffixGrid.CommitEdit(DataGridEditingUnit.Row, true);
        }

        /// <summary>
        /// 把编码的改名、删除同步到图层清单；用户取消时返回 false。
        /// 调用前须先用 TryCodes 校验过编码不重复，否则改名可能让两类图层合并成同名。
        /// </summary>
        private bool SyncCodeChanges()
        {
            var deleted = new List<Tuple<CodeKind, string, string>>();
            foreach (var group in new[]
                     {
                         Tuple.Create(CodeKind.Status, (IList<CodeItem>)_statuses, "状态前缀"),
                         Tuple.Create(CodeKind.Group, (IList<CodeItem>)_groups, "分组编码"),
                         Tuple.Create(CodeKind.Suffix, (IList<CodeItem>)_suffixes, "特征后缀"),
                     })
            {
                CodeKind kind = group.Item1;
                IList<CodeItem> items = group.Item2;
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<CodeItem, Tuple<CodeKind, string>> kv in _originalCodes.Where(kv => kv.Value.Item1 == kind))
                {
                    string original = kv.Value.Item2;
                    string now = kv.Key.Code?.Trim();
                    if (!items.Contains(kv.Key) || string.IsNullOrEmpty(now))
                        deleted.Add(Tuple.Create(kind, original, group.Item3));
                    else if (!LayerNameParts.SameText(now, original))
                        map[original] = now;
                }

                if (map.Count > 0) _renames = LayerCodeOps.Compose(_renames, LayerCodeOps.RenameCodes(_layers, kind, map));
            }

            if (deleted.Count > 0)
            {
                List<LayerSpec> using_ = _layers.Where(l => deleted.Any(d => LayerCodeOps.Uses(l.Name, d.Item1, d.Item2))).ToList();
                if (using_.Count > 0)
                {
                    string codes = string.Join("、", deleted.Select(d => $"{d.Item3} {d.Item2}"));
                    bool? remove = DialogHelper.YesNoCancel(
                        $"删除了编码：{codes}\n图层清单中有 {using_.Count} 个图层用到这些编码。\n\n" +
                        "是 —— 把这些图层也从标准中删除\n否 —— 保留（它们会被标为“编码不在字典中”）");
                    if (remove == null) return false;
                    if (remove.Value) foreach (LayerSpec l in using_) _layers.Remove(l);
                }
            }

            RememberCodes();
            _layersView.Refresh();
            return true;
        }

        private bool ValidateCodes() =>
            TryCodes(_statuses, "状态前缀", out _) && TryCodes(_groups, "分组编码", out _) && TryCodes(_suffixes, "特征后缀", out _);

        // ---------------------------------------------------------------- 以现有状态为模板新增

        private void OnCopyStatus(object sender, RoutedEventArgs e)
        {
            CommitGrids();
            if (!(StatusGrid.SelectedItem is CodeItem from) || string.IsNullOrWhiteSpace(from.Code))
            {
                DialogHelper.Info("请先在“状态前缀”表中选中一个作为模板的状态。");
                return;
            }
            if (!ValidateCodes() || !SyncCodeChanges()) return;

            string code = PromptDialog.Ask("新增状态前缀", $"新的状态编码（以 {from.Code} 为模板）：");
            if (code == null) return;
            code = code.Trim();
            if (code.Length == 0 || code.Contains(LayerNameParts.Separator) || !CadLayerHelper.IsValidName(code))
            {
                Fail("状态编码不能为空，不能包含“-”或图层名不允许的字符。");
                return;
            }
            if (_statuses.Any(s => LayerNameParts.SameText(s.Code?.Trim(), code)))
            {
                Fail($"状态前缀“{code}”已存在。");
                return;
            }
            string name = PromptDialog.Ask("新增状态前缀", $"“{code}”的名称（例如：新建、改造）：") ?? "";

            var item = new CodeItem { Code = code, Name = name.Trim() };
            _statuses.Add(item);
            List<LayerSpec> copies = LayerCodeOps.CopyStatus(_layers, from.Code.Trim(), code, from.Name, item.Name);
            foreach (LayerSpec l in copies) _layers.Add(l);
            RememberCodes();
            StatusGrid.SelectedItem = item;

            DialogHelper.Info($"已新增状态前缀 {code}，并按 {from.Code} 复制了 {copies.Count} 个标准图层。\n" +
                              "这些图层的颜色、线型等与模板相同，可以在“图层清单”中修改。");
        }

        // ---------------------------------------------------------------- 导入 / 导出 / 保存

        private void OnImport(object sender, RoutedEventArgs e)
        {
            string path = DialogHelper.PickOpenFile(JsonFilter);
            if (path == null) return;
            DialogHelper.Try(() => Load(LayerStandardStore.Read(path)));
        }

        private void OnExport(object sender, RoutedEventArgs e)
        {
            if (!TryBuild(out LayerStandard std)) return;
            string path = DialogHelper.PickSaveFile(JsonFilter, "layer_standard.json");
            if (path == null) return;
            if (DialogHelper.Try(() => LayerStandardStore.Save(std, path))) DialogHelper.Info($"已导出到：{path}");
        }

        private void OnReset(object sender, RoutedEventArgs e)
        {
            if (!DialogHelper.Confirm("用内置的默认标准替换当前编辑的内容？（点“保存”后才会生效）")) return;
            Load(DefaultLayerStandard.Create());
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (!TryBuild(out LayerStandard std)) return;
            _result = std;
            DialogResult = true;
        }

        private bool TryBuild(out LayerStandard std)
        {
            std = null;
            CommitGrids();

            if (!TryCodes(_statuses, "状态前缀", out List<CodeItem> statuses) ||
                !TryCodes(_groups, "分组编码", out List<CodeItem> groups) ||
                !TryCodes(_suffixes, "特征后缀", out List<CodeItem> suffixes))
                return false;
            if (statuses.Count == 0 || groups.Count == 0)
                return Fail("至少需要一个状态前缀和一个分组编码。");
            if (!SyncCodeChanges()) return false;

            var layers = new List<LayerSpec>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LayerSpec l in _layers)
            {
                if (string.IsNullOrWhiteSpace(l.Name)) continue;
                l.Name = l.Name.Trim();
                if (!CadLayerHelper.IsValidName(l.Name))
                    return Fail($"图层名 \"{l.Name}\" 包含非法字符。");
                if (!names.Add(l.Name))
                    return Fail($"图层 \"{l.Name}\" 重复。");
                if (l.ColorIndex < 1 || l.ColorIndex > 255)
                    return Fail($"图层 \"{l.Name}\" 的颜色必须是 1~255。");
                if (l.Transparency < 0 || l.Transparency > 90)
                    return Fail($"图层 \"{l.Name}\" 的透明度必须是 0~90。");
                if (string.IsNullOrWhiteSpace(l.Linetype)) l.Linetype = "Continuous";
                layers.Add(l.Clone());
            }

            std = new LayerStandard
            {
                Statuses = statuses.Select(c => c.Clone()).ToList(),
                Groups = groups.Select(c => c.Clone()).ToList(),
                Suffixes = suffixes.Select(c => c.Clone()).ToList(),
                Layers = layers,
            };
            return true;
        }

        private static bool TryCodes(IEnumerable<CodeItem> items, string title, out List<CodeItem> result)
        {
            result = new List<CodeItem>();
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CodeItem c in items)
            {
                if (string.IsNullOrWhiteSpace(c.Code)) continue;
                c.Code = c.Code.Trim();
                if (c.Code.Contains(LayerNameParts.Separator) || !CadLayerHelper.IsValidName(c.Code))
                    return Fail($"{title}“{c.Code}”中不能包含“-”或图层名不允许的字符。");
                if (!codes.Add(c.Code))
                    return Fail($"{title}“{c.Code}”重复。");
                result.Add(c);
            }
            return true;
        }

        private static bool Fail(string message)
        {
            DialogHelper.Error(message);
            return false;
        }
    }
}
