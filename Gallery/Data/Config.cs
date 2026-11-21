using System.Collections.Generic;
using System.Runtime.Serialization;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    public enum DrawingScaleMode
    {
        /// <summary>不乘图纸比例</summary>
        None = 0,
        /// <summary>使用设置里的手动比例</summary>
        Manual = 1,
        /// <summary>使用当前图纸注释比例 CANNOSCALE</summary>
        AnnotationScale = 2
    }

    /// <summary>图层规则：按前缀兜底的默认图层，以及创建图层时使用的颜色 / 线型</summary>
    [DataContract]
    public class LayerRule
    {
        [DataMember(Order = 1)] public string Prefix { get; set; }
        [DataMember(Order = 2)] public string LayerName { get; set; }
        [DataMember(Order = 3)] public short ColorIndex { get; set; } = 7;
        [DataMember(Order = 4)] public string Linetype { get; set; } = "Continuous";
        [DataMember(Order = 5)] public string Description { get; set; }
    }

    [DataContract]
    public class Config
    {
        [DataMember(Order = 1)] public string LibraryRoot { get; set; } = @"D:\筑梦图库";
        [DataMember(Order = 2)] public string LayerTemplatePath { get; set; }
        [DataMember(Order = 3)] public bool ExplodeByDefault { get; set; }
        [DataMember(Order = 4)] public bool ForceByLayer { get; set; } = true;
        [DataMember(Order = 5)] public DrawingScaleMode ScaleMode { get; set; } = DrawingScaleMode.None;
        [DataMember(Order = 6)] public double ManualDrawingScale { get; set; } = 1.0;

        /// <summary>需要乘图纸比例的一级分类前缀（例如图例符号），实物尺寸的构件不应缩放</summary>
        [DataMember(Order = 7)] public List<string> DrawingScalePrefixes { get; set; } = new List<string> { "ST" };

        [DataMember(Order = 8)] public int RecentLimit { get; set; } = 50;
        [DataMember(Order = 9)] public string Creator { get; set; }
        [DataMember(Order = 10)] public List<LayerRule> LayerRules { get; set; } = new List<LayerRule>();

        public Config Clone()
        {
            var copy = (Config)MemberwiseClone();
            copy.DrawingScalePrefixes = new List<string>(DrawingScalePrefixes ?? new List<string>());
            copy.LayerRules = new List<LayerRule>();
            foreach (LayerRule r in LayerRules ?? new List<LayerRule>())
            {
                copy.LayerRules.Add(new LayerRule
                {
                    Prefix = r.Prefix,
                    LayerName = r.LayerName,
                    ColorIndex = r.ColorIndex,
                    Linetype = r.Linetype,
                    Description = r.Description,
                });
            }
            return copy;
        }

        public static Config CreateDefault()
        {
            var cfg = new Config();
            if (!System.IO.Directory.Exists(System.IO.Path.GetPathRoot(cfg.LibraryRoot)))
                cfg.LibraryRoot = System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "筑梦图库");
            cfg.LayerRules.AddRange(DefaultCatalog.LayerRules());
            cfg.Creator = System.Environment.UserName;
            return cfg;
        }
    }
}
