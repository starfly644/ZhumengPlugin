using System;
using System.Collections.Generic;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI.ViewModels
{
    /// <summary>图层列表中的一张卡片。透明度和说明可在卡片上直接编辑，编辑结果通过回调写回图纸。</summary>
    public class LayerRowViewModel : ViewModelBase
    {
        private static readonly string[] AciNames = { null, "红", "黄", "绿", "青", "蓝", "洋红", "白" };

        private readonly Action<LayerRowViewModel, int> _transparencyEdited;
        private readonly Action<LayerRowViewModel, string> _descriptionEdited;
        private LayerInfo _info;

        public LayerRowViewModel(LayerInfo info, LayerStandard std,
            Action<LayerRowViewModel, int> transparencyEdited, Action<LayerRowViewModel, string> descriptionEdited)
        {
            _transparencyEdited = transparencyEdited;
            _descriptionEdited = descriptionEdited;
            Update(info, std);
        }

        public LayerInfo Info => _info;
        public string Name => _info.Name;
        public LayerNameParts Parts { get; private set; }
        public LayerCheckResult Check { get; private set; }
        public List<string> Diffs { get; private set; } = new List<string>();

        public bool IsOn => !_info.IsOff;
        public bool IsFrozen => _info.IsFrozen;
        public bool IsLocked => _info.IsLocked;
        public bool IsPlottable => _info.IsPlottable;
        public bool VpFreeze => _info.VpFreeze;
        public bool IsCurrent => _info.IsCurrent;
        public bool IsUsed => _info.IsUsed;
        public string Linetype => _info.Linetype;
        public string LineWeightText => LayerSpec.LineWeightText(_info.LineWeight);

        public Brush ColorBrush
        {
            get
            {
                System.Drawing.Color c = _info.Color?.ColorValue ?? System.Drawing.Color.White;
                var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
                brush.Freeze();
                return brush;
            }
        }

        /// <summary>色块按透明度显示：透明度 0 为实色，90 只剩一成</summary>
        public double ColorOpacity => 1 - Math.Max(0, Math.Min(90, _info.Transparency)) / 100.0;

        /// <summary>色块上文字的颜色：按叠加透明度后的实际显示颜色选黑或白</summary>
        public Brush ColorTextBrush
        {
            get
            {
                System.Drawing.Color c = _info.Color?.ColorValue ?? System.Drawing.Color.White;
                double a = ColorOpacity;
                const double card = 0xE8;
                double lum = 0.299 * (c.R * a + card * (1 - a)) + 0.587 * (c.G * a + card * (1 - a)) + 0.114 * (c.B * a + card * (1 - a));
                return lum > 140 ? Brushes.Black : Brushes.White;
            }
        }

        /// <summary>线宽示意线的粗细（像素）：0.25 mm 约 2.5 像素，默认线宽按最细显示</summary>
        public double LineWeightThickness =>
            _info.LineWeight < 0 ? 1 : Math.Max(1, Math.Min(9, _info.LineWeight / 10.0));

        public string ColorText
        {
            get
            {
                var color = _info.Color;
                if (color == null) return "";
                if (!color.IsByAci) return $"{color.Red},{color.Green},{color.Blue}";
                short i = color.ColorIndex;
                return i > 0 && i < AciNames.Length ? AciNames[i] : i.ToString();
            }
        }

        public int Transparency
        {
            get => _info.Transparency;
            set
            {
                value = Math.Max(0, Math.Min(90, value));
                if (value == _info.Transparency) return;
                _transparencyEdited?.Invoke(this, value);
            }
        }

        public string Description
        {
            get => _info.Description;
            set
            {
                if (string.Equals(value ?? "", _info.Description ?? "")) return;
                _descriptionEdited?.Invoke(this, value ?? "");
            }
        }

        public string CheckGlyph
        {
            get
            {
                switch (Check)
                {
                    case LayerCheckResult.Ok: return Diffs.Count == 0 ? "√" : "≠";
                    case LayerCheckResult.System: return "";
                    case LayerCheckResult.NotInStandard: return "?";
                    default: return "×";
                }
            }
        }

        public Brush CheckBrush =>
            Check == LayerCheckResult.Ok ? (Diffs.Count == 0 ? Brushes.SeaGreen : Brushes.DarkOrange)
            : Check == LayerCheckResult.NotInStandard ? Brushes.SteelBlue : Brushes.Crimson;

        public string CheckTip =>
            Check == LayerCheckResult.Ok && Diffs.Count > 0
                ? "与标准不同：\n" + string.Join("\n", Diffs)
                : LayerStandard.CheckText(Check);

        public bool IsStandardIssue => Check != LayerCheckResult.Ok && Check != LayerCheckResult.System || Diffs.Count > 0;

        /// <summary>用新的快照刷新本行（保持对象不变，避免表格滚动位置和选择丢失）</summary>
        public void Update(LayerInfo info, LayerStandard std)
        {
            _info = info;
            Parts = LayerNameParts.TryParse(info.Name, out LayerNameParts p) ? p : null;
            Check = std.Check(info.Name);
            Diffs = Check == LayerCheckResult.Ok ? LayerStandard.Diff(std.Find(info.Name), info.ToSpec()) : new List<string>();
            OnPropertyChanged(string.Empty);
        }
    }
}
