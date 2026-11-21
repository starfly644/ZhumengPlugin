using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD_CSharp_plug_in.Gallery.Layers.Data;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Cad
{
    /// <summary>图层属性快照（读取后与数据库脱离，可在界面线程中自由使用）</summary>
    public class LayerInfo
    {
        public ObjectId Id { get; set; }
        public string Name { get; set; }
        public bool IsOff { get; set; }
        public bool IsFrozen { get; set; }
        public bool IsLocked { get; set; }
        public bool IsPlottable { get; set; }
        public Color Color { get; set; }
        public string Linetype { get; set; }
        public ObjectId LinetypeId { get; set; }
        public int LineWeight { get; set; }
        /// <summary>0~90 的百分比</summary>
        public int Transparency { get; set; }
        /// <summary>新视口冻结（ViewportVisibilityDefault）</summary>
        public bool VpFreeze { get; set; }
        public string Description { get; set; }
        public bool IsCurrent { get; set; }
        public bool IsUsed { get; set; }

        /// <summary>真彩色 / 配色系统颜色取最接近的索引色</summary>
        public short ColorIndex => Color?.ColorIndex ?? 7;

        public LayerSpec ToSpec() => new LayerSpec
        {
            Name = Name,
            ColorIndex = ColorIndex,
            Linetype = Linetype,
            LineWeight = LineWeight,
            Transparency = Transparency,
            Plottable = IsPlottable,
            VpFreeze = VpFreeze,
            Description = Description,
        };
    }
}
