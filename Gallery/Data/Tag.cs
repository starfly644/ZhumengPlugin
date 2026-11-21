using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    public class Tag
    {
        public int Id { get; set; }
        public string Name { get; set; }

        private static readonly char[] Separators = { ',', '，', ';', '；', ' ', '、' };

        /// <summary>把"门,单开 推拉"这类输入拆成去重后的标签列表</summary>
        public static List<string> Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new List<string>();
            return text.Split(Separators, StringSplitOptions.RemoveEmptyEntries)
                       .Select(t => t.Trim())
                       .Where(t => t.Length > 0)
                       .Distinct(StringComparer.OrdinalIgnoreCase)
                       .ToList();
        }

        public static string Join(IEnumerable<string> tags) =>
            tags == null ? "" : string.Join(", ", tags);
    }
}
