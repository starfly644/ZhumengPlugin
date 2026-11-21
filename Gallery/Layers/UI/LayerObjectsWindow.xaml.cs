using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI
{
    /// <summary>同一图层、类别、位置、类型、引用强度的引用合为一行</summary>
    public class LayerReferenceGroup
    {
        public string Layer { get; set; }
        public string Category { get; set; }
        public string Location { get; set; }
        public string TypeName { get; set; }
        public int Count => Refs.Count;
        public string HardText { get; set; }
        public bool CanHighlight { get; set; }
        public List<LayerReference> Refs { get; } = new List<LayerReference>();
    }

    /// <summary>查看图层上的对象和其他引用（非模态，可一边看一边在图中突出显示）</summary>
    public partial class LayerObjectsWindow : Window
    {
        private static LayerObjectsWindow _instance;

        private Database _db;
        private Dictionary<ObjectId, string> _layers;

        private LayerObjectsWindow()
        {
            InitializeComponent();
            new WindowInteropHelper(this).Owner = CadContext.MainWindowHandle;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Closed += (s, e) => _instance = null;
        }

        /// <summary>layers：图层 id → 名称</summary>
        public static void Show(Document doc, Dictionary<ObjectId, string> layers)
        {
            if (_instance == null) _instance = new LayerObjectsWindow();
            _instance._db = doc.Database;
            _instance._layers = layers;
            _instance.Title = layers.Count == 1 ? $"图层对象 - {layers.Values.First()}" : $"图层对象 - {layers.Count} 个图层";
            _instance.Load();
            _instance.Show();
            _instance.Activate();
        }

        private void Load()
        {
            Dictionary<ObjectId, List<LayerReference>> refs = null;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                Document doc = DocumentOf(_db);
                if (doc == null)
                {
                    Close();
                    return;
                }
                bool ok = DialogHelper.Try(() =>
                {
                    using (doc.LockDocument()) refs = LayerReferenceFinder.Find(_db, _layers.Keys);
                });
                if (!ok) return;
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }

            var groups = new List<LayerReferenceGroup>();
            foreach (KeyValuePair<ObjectId, List<LayerReference>> kv in refs)
            {
                string layer = _layers.TryGetValue(kv.Key, out string n) ? n : "";
                foreach (IGrouping<string, LayerReference> g in kv.Value.GroupBy(r => $"{r.IsEntity}|{r.Location}|{r.TypeName}|{r.IsHard}"))
                {
                    LayerReference first = g.First();
                    var group = new LayerReferenceGroup
                    {
                        Layer = layer,
                        Category = first.IsEntity ? "图形" : "非图形",
                        Location = first.Location,
                        TypeName = first.TypeName,
                        HardText = first.IsHard ? "是" : "否",
                        CanHighlight = first.IsEntity && (!first.TopEntityId.IsNull || !first.BlockId.IsNull),
                    };
                    group.Refs.AddRange(g);
                    groups.Add(group);
                }
            }

            Grid.ItemsSource = groups
                .OrderBy(g => g.Layer, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Category == "图形" ? 0 : 1)
                .ThenBy(g => g.Location, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(g => g.Count)
                .ToList();

            int entities = refs.Values.Sum(l => l.Count(r => r.IsEntity));
            int others = refs.Values.Sum(l => l.Count(r => !r.IsEntity));
            int blocking = refs.Values.Sum(l => l.Count(r => r.IsHard));
            SummaryText.Text = entities + others == 0
                ? "没有对象引用这些图层，可以直接删除。"
                : $"共 {entities} 个图形对象、{others} 个非图形对象引用了{(_layers.Count == 1 ? "该图层" : $"这 {_layers.Count} 个图层")}，其中 {blocking} 个会阻止删除。";
            StatusText.Text = "";
            UpdateButtons();
        }

        private static Document DocumentOf(Database db)
        {
            foreach (Document d in AcApp.DocumentManager)
                if (d.Database == db) return d;
            return null;
        }

        private List<LayerReferenceGroup> SelectedGroups() => Grid.SelectedItems.OfType<LayerReferenceGroup>().ToList();

        private void UpdateButtons() => HighlightButton.IsEnabled = SelectedGroups().Any(g => g.CanHighlight);

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

        private void OnDoubleClick(object sender, MouseButtonEventArgs e) => HighlightSelected();

        private void OnHighlight(object sender, RoutedEventArgs e) => HighlightSelected();

        private void HighlightSelected()
        {
            List<LayerReference> refs = SelectedGroups().Where(g => g.CanHighlight).SelectMany(g => g.Refs).ToList();
            if (refs.Count == 0)
            {
                StatusText.Text = "选中的是非图形对象，无法在图中显示。";
                return;
            }

            Document doc = DocumentOf(_db);
            if (doc == null) return;
            if (AcApp.DocumentManager.MdiActiveDocument != doc)
            {
                StatusText.Text = "请先切换回该图纸。";
                return;
            }

            DialogHelper.Try(() =>
            {
                Dictionary<ObjectId, HashSet<ObjectId>> targets = LayerReferenceFinder.HighlightTargets(_db, refs);
                int n = LayerReferenceFinder.Highlight(doc, targets, out string space);
                int other = targets.Where(kv => kv.Key != _db.CurrentSpaceId).Sum(kv => kv.Value.Count);
                StatusText.Text = n == 0
                    ? "这些对象所在的块没有被插入到任何空间中，无法显示。"
                    : $"已在{space}中选中 {n} 个对象" + (other > 0 ? $"（另有 {other} 个在其他空间）" : "");
            });
        }

        private void OnRefresh(object sender, RoutedEventArgs e) => Load();

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
