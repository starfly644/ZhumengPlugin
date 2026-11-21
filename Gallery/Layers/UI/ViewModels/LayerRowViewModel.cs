using System;
using System.Collections.Generic;
using System.Windows.Media;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Cad;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;
using AutoCAD_CSharp_plug_in.Gallery.UI.ViewModels;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.UI.ViewModels
{
    /// <summary>图层列表中的一行。透明度和说明可在表格中直接编辑，编辑结果通过回调写回图纸。</summary>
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

        public string OnGlyph => IsOn ? "●" : "○";
        public string FreezeGlyph => IsFrozen ? "冻" : "·";
        public string LockGlyph => IsLocked ? "锁" : "·";
        public string PlotGlyph => IsPlottable ? "印" : "×";
        public string VpFreezeGlyph => VpFreeze ? "冻" : "·";
        public string CurrentGlyph => IsCurrent ? "√" : "";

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
