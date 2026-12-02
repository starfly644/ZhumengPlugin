using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Dimensions;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class DimSettingsDialog : Window
    {
        public class Model : INotifyPropertyChanged
        {
            private readonly DimSettings _settings;
            private int _scaleModeIndex;
            private string _manualScaleText;
            private string _selectedLayer;
            private bool _fixedExtLine;

            public Model(DimSettings settings)
            {
                _settings = settings.Clone();
                _settings.Normalize();
                LayerOptions = new ObservableCollection<string>();
                LayerOptions.Add("（当前图层 / 自动 BZ）");
                foreach (string name in LayerStandardStore.Current.Layers
                    .Where(l => LayerNameParts.TryParse(l.Name, out LayerNameParts p) && LayerNameParts.SameText(p.Group, "BZ"))
                    .Select(l => l.Name)
                    .Distinct())
                    LayerOptions.Add(name);

                if (string.IsNullOrEmpty(_settings.LayerName))
                    _selectedLayer = LayerOptions[0];
                else if (LayerOptions.Contains(_settings.LayerName))
                    _selectedLayer = _settings.LayerName;
                else
                {
                    LayerOptions.Add(_settings.LayerName);
                    _selectedLayer = _settings.LayerName;
                }

                _scaleModeIndex = _settings.FollowAnnotation ? 0 : 1;
                _manualScaleText = DrawingScaleService.Normalize(_settings.ManualScale)
                    .ToString("0.##", CultureInfo.InvariantCulture);
                _fixedExtLine = _settings.FixedExtLine;

                ArrowOptions = new ObservableCollection<string>(DimArrows.BuiltIn.Select(o => o.Display));
                foreach (string name in DimArrows.CustomBlocksInUse(CadContext.ActiveDocument?.Database)
                             .Concat(new[] { _settings.ArrowName, _settings.Arrow2Name, _settings.LeaderArrowName }))
                {
                    string display = DimArrows.ToDisplay(name);
                    if (!ArrowOptions.Contains(display)) ArrowOptions.Add(display);
                }
            }

            public ObservableCollection<string> LayerOptions { get; }

            public string SelectedLayer
            {
                get => _selectedLayer;
                set { _selectedLayer = value; OnPropertyChanged(nameof(SelectedLayer)); }
            }

            public int ScaleModeIndex
            {
                get => _scaleModeIndex;
                set { _scaleModeIndex = value; OnPropertyChanged(nameof(ScaleModeIndex)); }
            }

            public string ManualScaleText
            {
                get => _manualScaleText;
                set { _manualScaleText = value; OnPropertyChanged(nameof(ManualScaleText)); }
            }

            public bool ForceZhuMengStyle
            {
                get => _settings.ForceZhuMengStyle;
                set { _settings.ForceZhuMengStyle = value; OnPropertyChanged(nameof(ForceZhuMengStyle)); }
            }

            public string FontFile
            {
                get => _settings.FontFile;
                set { _settings.FontFile = value; OnPropertyChanged(nameof(FontFile)); }
            }

            public string BigFontFile
            {
                get => _settings.BigFontFile;
                set { _settings.BigFontFile = value; OnPropertyChanged(nameof(BigFontFile)); }
            }

            public double TextHeight
            {
                get => _settings.TextHeight;
                set { _settings.TextHeight = value; OnPropertyChanged(nameof(TextHeight)); }
            }

            public double TextGap
            {
                get => _settings.TextGap;
                set { _settings.TextGap = value; OnPropertyChanged(nameof(TextGap)); }
            }

            /// <summary>内置箭头 + 本图标注样式在用的自定义箭头块；下拉框也可直接输入块名</summary>
            public ObservableCollection<string> ArrowOptions { get; }

            public string Arrow1Text
            {
                get => DimArrows.ToDisplay(_settings.ArrowName);
                set
                {
                    string old = _settings.ArrowName;
                    _settings.ArrowName = DimArrows.ToName(value);
                    if (string.Equals(_settings.Arrow2Name, old, System.StringComparison.OrdinalIgnoreCase))
                    {
                        _settings.Arrow2Name = _settings.ArrowName;
                        OnPropertyChanged(nameof(Arrow2Text));
                    }
                    OnPropertyChanged(nameof(Arrow1Text));
                }
            }

            public string Arrow2Text
            {
                get => DimArrows.ToDisplay(_settings.Arrow2Name);
                set { _settings.Arrow2Name = DimArrows.ToName(value); OnPropertyChanged(nameof(Arrow2Text)); }
            }

            public string LeaderArrowText
            {
                get => DimArrows.ToDisplay(_settings.LeaderArrowName);
                set { _settings.LeaderArrowName = DimArrows.ToName(value); OnPropertyChanged(nameof(LeaderArrowText)); }
            }

            public double ArrowSize
            {
                get => _settings.ArrowSize;
                set { _settings.ArrowSize = value; OnPropertyChanged(nameof(ArrowSize)); }
            }

            public double ExtLineExtend
            {
                get => _settings.ExtLineExtend;
                set { _settings.ExtLineExtend = value; OnPropertyChanged(nameof(ExtLineExtend)); }
            }

            public double ExtLineOffset
            {
                get => _settings.ExtLineOffset;
                set { _settings.ExtLineOffset = value; OnPropertyChanged(nameof(ExtLineOffset)); }
            }

            public double DimLineExtend
            {
                get => _settings.DimLineExtend;
                set { _settings.DimLineExtend = value; OnPropertyChanged(nameof(DimLineExtend)); }
            }

            public int Precision
            {
                get => _settings.Precision;
                set { _settings.Precision = value; OnPropertyChanged(nameof(Precision)); }
            }

            public bool FixedExtLine
            {
                get => _fixedExtLine;
                set
                {
                    _fixedExtLine = value;
                    _settings.FixedExtLine = value;
                    OnPropertyChanged(nameof(FixedExtLine));
                }
            }

            public double FixedExtLineLength
            {
                get => _settings.FixedExtLineLength;
                set { _settings.FixedExtLineLength = value; OnPropertyChanged(nameof(FixedExtLineLength)); }
            }

            public double BaselineSpacing
            {
                get => _settings.BaselineSpacing;
                set { _settings.BaselineSpacing = value; OnPropertyChanged(nameof(BaselineSpacing)); }
            }

            public double AutoOffset
            {
                get => _settings.AutoOffset;
                set { _settings.AutoOffset = value; OnPropertyChanged(nameof(AutoOffset)); }
            }

            public double RoundStep
            {
                get => _settings.RoundStep;
                set { _settings.RoundStep = value; OnPropertyChanged(nameof(RoundStep)); }
            }

            public bool QuickTotal
            {
                get => _settings.QuickTotal;
                set { _settings.QuickTotal = value; OnPropertyChanged(nameof(QuickTotal)); }
            }

            public bool TryBuild(out DimSettings settings, out string error)
            {
                settings = null;
                error = null;
                if (TextHeight <= 0) { error = "文字高度必须大于 0。"; return false; }
                if (ArrowSize <= 0) { error = "箭头大小必须大于 0。"; return false; }
                if (BaselineSpacing <= 0) { error = "基线间距必须大于 0。"; return false; }
                if (AutoOffset <= 0) { error = "自动标注偏移必须大于 0。"; return false; }
                if (RoundStep <= 0) { error = "取整步长必须大于 0。"; return false; }
                if (!double.TryParse(ManualScaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out double scale) &&
                    !double.TryParse(ManualScaleText, out scale))
                {
                    error = "手动比例无效。";
                    return false;
                }
                if (scale < 0.01) { error = "手动比例至少为 0.01。"; return false; }

                _settings.FixedExtLine = FixedExtLine;
                _settings.LayerName = SelectedLayer == LayerOptions[0] || SelectedLayer == "（当前图层 / 自动 BZ）"
                    ? DimSettings.CurrentLayerToken
                    : (SelectedLayer ?? "").Trim();
                _settings.FollowAnnotation = ScaleModeIndex != 1;
                _settings.ManualScale = DrawingScaleService.Normalize(scale);
                _settings.Normalize();
                settings = _settings.Clone();
                return true;
            }

            public void Reset()
            {
                _settings.SetDefaults();
                _settings.Normalize();
                SelectedLayer = LayerOptions[0];
                ForceZhuMengStyle = true;
                FontFile = _settings.FontFile;
                BigFontFile = _settings.BigFontFile;
                TextHeight = _settings.TextHeight;
                TextGap = _settings.TextGap;
                ArrowSize = _settings.ArrowSize;
                ExtLineExtend = _settings.ExtLineExtend;
                ExtLineOffset = _settings.ExtLineOffset;
                DimLineExtend = _settings.DimLineExtend;
                Precision = _settings.Precision;
                FixedExtLine = _settings.FixedExtLine;
                FixedExtLineLength = _settings.FixedExtLineLength;
                ScaleModeIndex = _settings.FollowAnnotation ? 0 : 1;
                ManualScaleText = DrawingScaleService.Normalize(_settings.ManualScale)
                    .ToString("0.##", CultureInfo.InvariantCulture);
                OnPropertyChanged(null);
            }

            public event PropertyChangedEventHandler PropertyChanged;
            private void OnPropertyChanged(string name) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private readonly Model _model;

        private DimSettingsDialog(DimSettings settings)
        {
            InitializeComponent();
            _model = new Model(settings);
            DataContext = _model;
        }

        /// <summary>确定时保存并同步当前图纸样式；取消不改</summary>
        public static void Edit()
        {
            var dlg = new DimSettingsDialog(DimSettingsStore.Current);
            if (!DialogHelper.ShowDialog(dlg)) return;
            if (!dlg._model.TryBuild(out DimSettings settings, out string error))
            {
                DialogHelper.Error(error);
                return;
            }

            DimSettingsStore.Save(settings);

            Document doc = CadContext.ActiveDocument;
            if (doc == null) return;
            if (!settings.FollowAnnotation)
                DrawingScaleService.SyncModelSpaceAnnotation(doc.Database, settings.ManualScale);

            CadContext.RunLocked(d =>
            {
                using (Transaction tr = d.Database.TransactionManager.StartTransaction())
                {
                    DimStyleService.SyncAll(tr, d.Database, settings);
                    if (settings.ForceZhuMengStyle)
                    {
                        double scale = DrawingScaleService.GetScale(d.Database);
                        ObjectId id = DimStyleService.Ensure(tr, d.Database, settings, scale);
                        DimStyleService.SetCurrent(tr, d.Database, id);
                    }
                    tr.Commit();
                }
            });
        }

        private void OnReset(object sender, RoutedEventArgs e)
        {
            if (!DialogHelper.Confirm("恢复默认样式参数？图层和比例来源也会重置。")) return;
            _model.Reset();
            DataContext = null;
            DataContext = _model;
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            ((UIElement)sender).Focus(); // 回车确定时让下拉框的输入先提交
            if (!_model.TryBuild(out _, out string error))
            {
                DialogHelper.Error(error);
                return;
            }
            DialogResult = true;
        }
    }
}
