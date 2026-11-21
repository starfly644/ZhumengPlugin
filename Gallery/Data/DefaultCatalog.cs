using System.Collections.Generic;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    /// <summary>首次创建图库时写入的默认分类与图层规则，之后都可以在界面里修改</summary>
    public static class DefaultCatalog
    {
        public class SeedCategory
        {
            public string Prefix;
            public string Name;
            public string DefaultLayer;
            public List<SeedCategory> Children = new List<SeedCategory>();
        }

        public static List<SeedCategory> Categories()
        {
            return new List<SeedCategory>
            {
                Root("AR", "门窗构件", "AR-门窗",
                    Child("窗户", "AR-窗"),
                    Child("门", "AR-门"),
                    Child("护栏", "AR-护栏")),
                Root("YG", "衣柜", "YG-衣柜轮廓(新)",
                    Child("衣柜", "YG-衣柜轮廓(新)"),
                    Child("固定构件", "YG-固定构件")),
                Root("QT", "墙体柱", "QT-墙体"),
                Root("EMP", "水电", "EMP-水电",
                    Child("洁具", "EMP-洁具"),
                    Child("水电配件", "EMP-水电配件")),
                Root("JD", "节点大样", "JD-节点大样"),
                Root("ST", "图例", "ST-图例"),
            };
        }

        public static List<LayerRule> LayerRules()
        {
            return new List<LayerRule>
            {
                new LayerRule { Prefix = "AR",  LayerName = "AR-门窗",          ColorIndex = 4, Description = "门窗构件" },
                new LayerRule { Prefix = "",    LayerName = "AR-窗",            ColorIndex = 4 },
                new LayerRule { Prefix = "",    LayerName = "AR-门",            ColorIndex = 4 },
                new LayerRule { Prefix = "",    LayerName = "AR-护栏",          ColorIndex = 3 },
                new LayerRule { Prefix = "YG",  LayerName = "YG-衣柜轮廓(新)",  ColorIndex = 2, Description = "衣柜" },
                new LayerRule { Prefix = "",    LayerName = "YG-固定构件",      ColorIndex = 2 },
                new LayerRule { Prefix = "QT",  LayerName = "QT-墙体",          ColorIndex = 7, Description = "墙体柱" },
                new LayerRule { Prefix = "EMP", LayerName = "EMP-水电",         ColorIndex = 5, Description = "水电" },
                new LayerRule { Prefix = "",    LayerName = "EMP-洁具",         ColorIndex = 5 },
                new LayerRule { Prefix = "",    LayerName = "EMP-水电配件",     ColorIndex = 5 },
                new LayerRule { Prefix = "JD",  LayerName = "JD-节点大样",      ColorIndex = 1, Description = "节点大样" },
                new LayerRule { Prefix = "ST",  LayerName = "ST-图例",          ColorIndex = 6, Description = "图例" },
            };
        }

        private static SeedCategory Root(string prefix, string name, string layer, params SeedCategory[] children)
        {
            var c = new SeedCategory { Prefix = prefix, Name = name, DefaultLayer = layer };
            c.Children.AddRange(children);
            return c;
        }

        private static SeedCategory Child(string name, string layer) =>
            new SeedCategory { Name = name, DefaultLayer = layer };
    }
}
