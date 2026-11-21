using System;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Data
{
    /// <summary>图层名四段式：【状态前缀】-【分组编码】-【构件名称】-【特征后缀】，后缀可省略</summary>
    public class LayerNameParts
    {
        public const char Separator = '-';

        public string Status { get; set; }
        public string Group { get; set; }
        public string Component { get; set; }
        public string Suffix { get; set; }

        public static bool TryParse(string name, out LayerNameParts parts)
        {
            parts = null;
            if (string.IsNullOrWhiteSpace(name)) return false;

            string[] s = name.Split(Separator);
            if (s.Length < 3 || s.Length > 4) return false;
            foreach (string p in s)
                if (string.IsNullOrWhiteSpace(p) || p != p.Trim()) return false;

            parts = new LayerNameParts
            {
                Status = s[0],
                Group = s[1],
                Component = s[2],
                Suffix = s.Length == 4 ? s[3] : null,
            };
            return true;
        }

        public string Compose()
        {
            string name = $"{Status}{Separator}{Group}{Separator}{Component}";
            return string.IsNullOrEmpty(Suffix) ? name : name + Separator + Suffix;
        }

        /// <summary>同一构件在另一种状态下的图层名</summary>
        public string WithStatus(string status) =>
            new LayerNameParts { Status = status, Group = Group, Component = Component, Suffix = Suffix }.Compose();

        public override string ToString() => Compose();

        public static bool SameText(string a, string b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
