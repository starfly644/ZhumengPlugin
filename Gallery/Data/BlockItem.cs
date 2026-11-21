using System;
using System.Collections.Generic;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    /// <summary>图库中的一个图块（元数据，实体保存在独立 DWG 中）</summary>
    public class BlockItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int CategoryId { get; set; }

        /// <summary>相对图库根目录的 DWG 路径</summary>
        public string DwgPath { get; set; }

        /// <summary>相对图库根目录的缩略图路径</summary>
        public string ThumbPath { get; set; }

        /// <summary>块自身指定的图层，优先级最高；为空时按分类默认图层</summary>
        public string LayerTemplate { get; set; }

        public double InsertScale { get; set; } = 1.0;
        public bool ExplodeDefault { get; set; }
        public string Remark { get; set; }
        public string Version { get; set; } = "1.0";
        public string Creator { get; set; }

        /// <summary>关联图纸规范</summary>
        public string SpecRef { get; set; }

        /// <summary>源图纸的 INSUNITS（Autodesk.AutoCAD.DatabaseServices.UnitsValue 的整数值）</summary>
        public int Units { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public List<string> Tags { get; set; } = new List<string>();

        public BlockItem Clone()
        {
            var copy = (BlockItem)MemberwiseClone();
            copy.Tags = new List<string>(Tags ?? new List<string>());
            return copy;
        }
    }
}
