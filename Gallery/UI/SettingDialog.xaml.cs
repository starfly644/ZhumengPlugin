using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class SettingDialog : Window
    {
        /// <summary>绑定用的配置副本，确定后通过 ToConfig() 取回</summary>
        public class Model
        {
            private readonly Config _config;

            public Model(Config config)
            {
                _config = config.Clone();
                LayerRules = new ObservableCollection<LayerRule>(_config.LayerRules);
                DrawingScalePrefixesText = string.Join(", ", _config.DrawingScalePrefixes);
            }

            public string LibraryRoot { get => _config.LibraryRoot; set => _config.LibraryRoot = value; }
            public string LayerTemplatePath { get => _config.LayerTemplatePath; set => _config.LayerTemplatePath = value; }
            public string Creator { get => _config.Creator; set => _config.Creator = value; }
            public bool ExplodeByDefault { get => _config.ExplodeByDefault; set => _config.ExplodeByDefault = value; }
            public bool ForceByLayer { get => _config.ForceByLayer; set => _config.ForceByLayer = value; }
            public int ScaleModeIndex { get => (int)_config.ScaleMode; set => _config.ScaleMode = (DrawingScaleMode)value; }
            public double ManualDrawingScale { get => _config.ManualDrawingScale; set => _config.ManualDrawingScale = value; }
            public int RecentLimit { get => _config.RecentLimit; set => _config.RecentLimit = value; }
            public string DrawingScalePrefixesText { get; set; }
            public ObservableCollection<LayerRule> LayerRules { get; }

            public Config ToConfig()
            {
                _config.LayerRules = LayerRules.Where(r => !string.IsNullOrWhiteSpace(r.LayerName)).ToList();
                _config.DrawingScalePrefixes = Data.Tag.Parse(DrawingScalePrefixesText);
                if (_config.ManualDrawingScale <= 0) _config.ManualDrawingScale = 1.0;
                if (_config.RecentLimit <= 0) _config.RecentLimit = 50;
                return _config;
            }
        }

        private readonly Model _model;

        private SettingDialog(Config config)
        {
            InitializeComponent();
            _model = new Model(config);
            DataContext = _model;
        }

        /// <summary>确定时返回修改后的新配置，取消返回 null</summary>
        public static Config Edit(Config config)
        {
            var dlg = new SettingDialog(config);
            return DialogHelper.ShowDialog(dlg) ? dlg._model.ToConfig() : null;
        }

        private void OnBrowseRoot(object sender, RoutedEventArgs e)
        {
            string folder = DialogHelper.PickFolder("选择图库根目录（存放 gallery.db、blocks、thumbs）", _model.LibraryRoot);
            if (folder != null) SetAndRefresh(() => _model.LibraryRoot = folder);
        }

        private void OnBrowseTemplate(object sender, RoutedEventArgs e)
        {
            string file = DialogHelper.PickOpenFile("图层样板 (*.dwt;*.dwg)|*.dwt;*.dwg", _model.LayerTemplatePath);
            if (file != null) SetAndRefresh(() => _model.LayerTemplatePath = file);
        }

        private void SetAndRefresh(System.Action set)
        {
            set();
            DataContext = null;
            DataContext = _model;
        }

        private void OnAddRule(object sender, RoutedEventArgs e)
        {
            var rule = new LayerRule { Prefix = "", LayerName = "新图层", ColorIndex = 7, Linetype = "Continuous" };
            _model.LayerRules.Add(rule);
            RulesGrid.SelectedItem = rule;
            RulesGrid.ScrollIntoView(rule);
        }

        private void OnRemoveRule(object sender, RoutedEventArgs e)
        {
            foreach (LayerRule r in RulesGrid.SelectedItems.Cast<LayerRule>().ToList())
                _model.LayerRules.Remove(r);
        }

        private void OnResetRules(object sender, RoutedEventArgs e)
        {
            if (!DialogHelper.Confirm("用默认图层规则替换当前列表？")) return;
            _model.LayerRules.Clear();
            foreach (LayerRule r in DefaultCatalog.LayerRules()) _model.LayerRules.Add(r);
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_model.LibraryRoot))
            {
                DialogHelper.Error("请设置图库路径。");
                return;
            }
            RulesGrid.CommitEdit();
            RulesGrid.CommitEdit();
            DialogResult = true;
        }
    }
}
