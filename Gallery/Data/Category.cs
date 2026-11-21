namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    /// <summary>图库分类。一级分类带图层前缀（AR / QT / YG / EMP ...），子分类继承父级前缀。</summary>
    public class Category
    {
        public int Id { get; set; }
        public int? ParentId { get; set; }
        public string Name { get; set; }
        public string Prefix { get; set; }
        public string DefaultLayer { get; set; }
        public int SortOrder { get; set; }

        public string DisplayName =>
            string.IsNullOrEmpty(Prefix) || ParentId != null ? Name : $"{Prefix}-{Name}";

        public Category Clone() => (Category)MemberwiseClone();
    }
}
