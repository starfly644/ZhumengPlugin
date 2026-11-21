using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.CadAdapter;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcWindows = Autodesk.AutoCAD.Windows;
using Color = Autodesk.AutoCAD.Colors.Color;
using WinForms = System.Windows.Forms;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI
{
    public class NewLayerResult
    {
        public List<LayerSpec> Layers { get; set; } = new List<LayerSpec>();
        public string CurrentName { get; set; }
        public bool SetCurrent { get; set; }
    }

    public partial class NewLayerDialog : Window
    {
        private static readonly string[] CommonLinetypes = { "Continuous", "DASHED", "HIDDEN", "CENTER", "DASHDOT", "PHANTOM", "DOT" };

        private readonly LayerStandard _std;
        private NewLayerResult _result;
        private bool _loading = true;
        private bool _filling;
        private bool _propsTouched;
        private bool _descTouched;

        private class LineWeightOption
        {
            public int Value { get; set; }
            public string Text { get; set; }
        }

        private NewLayerDialog(LayerStandard std, string status, string group)
        {
            _std = std;
            InitializeComponent();

            StatusCombo.ItemsSource = std.Statuses;
            GroupCombo.ItemsSource = std.Groups;
            SuffixCombo.ItemsSource = std.Suffixes.Select(s => s.Code).ToList();
            LinetypeCombo.ItemsSource = LinetypeNames();
            LineWeightCombo.ItemsSource = new[] { LayerSpec.DefaultLineWeight }
                .Concat(Enum.GetValues(typeof(LineWeight)).Cast<int>().Where(v => v >= 0).Distinct().OrderBy(v => v))
                .Select(v => new LineWeightOption { Value = v, Text = LayerSpec.LineWeightText(v) })
                .ToList();

            StatusCombo.SelectedValue = status ?? std.Statuses.FirstOrDefault(s => s.Code == "NEW")?.Code ?? std.Statuses.FirstOrDefault()?.Code;
            GroupCombo.SelectedValue = group ?? std.Groups.FirstOrDefault()?.Code;
            ComponentCombo.ItemsSource = std.ComponentsOf(GroupCombo.SelectedValue as string);

            _loading = false;
            UpdatePreview();
            Loaded += (s, e) => ComponentCombo.Focus();
        }

        /// <summary>确定返回要创建的图层，取消返回 null</summary>
        public static NewLayerResult Show(LayerStandard std, string status, string group)
        {
            var dlg = new NewLayerDialog(std, status, group);
            return DialogHelper.ShowDialog(dlg) ? dlg._result : null;
        }

        private static List<string> LinetypeNames()
        {
            var names = new List<string>(CommonLinetypes);
            Database db = CadContext.ActiveDocument?.Database;
            if (db != null)
            {
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                    foreach (ObjectId id in ltt)
                    {
                        var lt = (LinetypeTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (lt.IsDependent || lt.Name.StartsWith("By", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!names.Contains(lt.Name, StringComparer.OrdinalIgnoreCase)) names.Add(lt.Name);
                    }
                    tr.Commit();
                }
            }
            return names;
        }

        // ---------------------------------------------------------------- 名称

        private LayerNameParts CurrentParts() => new LayerNameParts
        {
            Status = (StatusCombo.SelectedValue as string ?? "").Trim(),
            Group = (GroupCombo.SelectedValue as string ?? "").Trim(),
            Component = (ComponentCombo.Text ?? "").Trim(),
            Suffix = string.IsNullOrWhiteSpace(SuffixCombo.Text) ? null : SuffixCombo.Text.Trim(),
        };

        private void OnGroupChanged(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            string text = ComponentCombo.Text;
            ComponentCombo.ItemsSource = _std.ComponentsOf(GroupCombo.SelectedValue as string);
            ComponentCombo.Text = text;
            OnNameChanged(sender, e);
        }

        // 可编辑下拉框在 SelectionChanged 时 Text 还没同步，推迟到输入处理完成后再读
        private void OnNameChanged(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            Dispatcher.BeginInvoke(new Action(UpdatePreview), DispatcherPriority.Background);
        }

        private void UpdatePreview()
        {
            LayerNameParts p = CurrentParts();
            string name = p.Compose();
            PreviewText.Text = name;

            LayerSpec standard = _std.Find(name);
            if (string.IsNullOrEmpty(p.Component))
                PreviewHint.Text = "请填写构件名称";
            else if (standard != null)
                PreviewHint.Text = "标准图层，属性已按标准填写";
            else
                PreviewHint.Text = "不在标准清单中，属性参考同分组的标准图层；创建后可用“写回标准”加入标准";

            if (AllStatusCheck.IsChecked == true && !string.IsNullOrEmpty(p.Component))
                PreviewHint.Text += "\n将创建：" + string.Join("、", _std.Statuses.Select(s => p.WithStatus(s.Code)));

            if (!_propsTouched) FillProps(_std.SuggestFor(p) ?? new LayerSpec());
            if (!_descTouched)
            {
                _filling = true;
                DescriptionBox.Text = standard?.Description ?? AutoDescription(p);
                _filling = false;
            }
        }

        private string AutoDescription(LayerNameParts p)
        {
            if (string.IsNullOrEmpty(p.Component)) return "";
            string status = _std.FindStatus(p.Status)?.Name ?? p.Status;
            string suffix = p.Suffix == null ? null : (string.IsNullOrWhiteSpace(_std.FindSuffix(p.Suffix)?.Name) ? p.Suffix : _std.FindSuffix(p.Suffix).Name);
            return $"{status} / {p.Component}" + (suffix == null ? "" : $"（{suffix}）");
        }

        // ---------------------------------------------------------------- 属性

        private void FillProps(LayerSpec spec)
        {
            _filling = true;
            ColorBox.Text = spec.ColorIndex.ToString();
            LinetypeCombo.Text = spec.Linetype;
            LineWeightCombo.SelectedValue = spec.LineWeight;
            TransparencyBox.Text = spec.Transparency.ToString();
            PlotCheck.IsChecked = spec.Plottable;
            VpFreezeCheck.IsChecked = spec.VpFreeze;
            _filling = false;
            UpdateSwatch();
        }

        private void OnPropChanged(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            UpdateSwatch();
            if (_filling) return;
            if (ReferenceEquals(sender, DescriptionBox)) _descTouched = true;
            else _propsTouched = true;
        }

        private void UpdateSwatch()
        {
            if (ColorSwatch == null) return;
            if (short.TryParse(ColorBox.Text, out short idx) && idx >= 1 && idx <= 255)
            {
                System.Drawing.Color c = Color.FromColorIndex(ColorMethod.ByAci, idx).ColorValue;
                ColorSwatch.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));
            }
            else
            {
                ColorSwatch.Background = Brushes.Transparent;
            }
        }

        private void OnPickColor(object sender, RoutedEventArgs e)
        {
            short.TryParse(ColorBox.Text, out short idx);
            var dlg = new AcWindows.ColorDialog
            {
                Color = Color.FromColorIndex(ColorMethod.ByAci, idx >= 1 && idx <= 255 ? idx : (short)7),
                IncludeByBlockByLayer = false,
            };
            if (dlg.ShowDialog() != WinForms.DialogResult.OK) return;
            ColorBox.Text = dlg.Color.ColorIndex.ToString();
        }

        private LayerSpec ReadSpec(string name, out string error)
        {
            error = null;
            if (!short.TryParse(ColorBox.Text, out short color) || color < 1 || color > 255)
            {
                error = "颜色必须是 1~255 的索引色。";
                return null;
            }
            if (!int.TryParse(TransparencyBox.Text, out int transparency) || transparency < 0 || transparency > 90)
            {
                error = "透明度必须是 0~90 的整数。";
                return null;
            }
            string linetype = (LinetypeCombo.Text ?? "").Trim();
            if (linetype.Length == 0)
            {
                error = "请填写线型。";
                return null;
            }
            return new LayerSpec
            {
                Name = name,
                ColorIndex = color,
                Linetype = linetype,
                LineWeight = LineWeightCombo.SelectedValue is int lw ? lw : LayerSpec.DefaultLineWeight,
                Transparency = transparency,
                Plottable = PlotCheck.IsChecked == true,
                VpFreeze = VpFreezeCheck.IsChecked == true,
                Description = (DescriptionBox.Text ?? "").Trim(),
            };
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            LayerNameParts p = CurrentParts();
            if (string.IsNullOrEmpty(p.Status) || string.IsNullOrEmpty(p.Group) || string.IsNullOrEmpty(p.Component))
            {
                DialogHelper.Error("请选择状态前缀、分组编码，并填写构件名称。");
                return;
            }
            string name = p.Compose();
            if (!LayerNameParts.TryParse(name, out _))
            {
                DialogHelper.Error("构件名称和特征后缀中不能包含“-”。");
                return;
            }
            if (!CadLayerHelper.IsValidName(name))
            {
                DialogHelper.Error($"图层名 \"{name}\" 包含非法字符。");
                return;
            }

            LayerSpec spec = ReadSpec(name, out string error);
            if (spec == null)
            {
                DialogHelper.Error(error);
                return;
            }

            var result = new NewLayerResult { CurrentName = name, SetCurrent = SetCurrentCheck.IsChecked == true };
            result.Layers.Add(spec);

            if (AllStatusCheck.IsChecked == true)
            {
                foreach (CodeItem s in _std.Statuses.Where(s => !LayerNameParts.SameText(s.Code, p.Status)))
                {
                    var other = new LayerNameParts { Status = s.Code, Group = p.Group, Component = p.Component, Suffix = p.Suffix };
                    string otherName = other.Compose();
                    LayerSpec otherSpec = _std.Find(otherName)?.Clone();
                    if (otherSpec == null)
                    {
                        otherSpec = spec.Clone();
                        LayerSpec suggest = _std.SuggestFor(other);
                        if (suggest != null) otherSpec.CopyPropertiesFrom(suggest);
                        otherSpec.Name = otherName;
                        otherSpec.Description = AutoDescription(other);
                    }
                    result.Layers.Add(otherSpec);
                }
            }

            _result = result;
            DialogResult = true;
        }
    }
}
