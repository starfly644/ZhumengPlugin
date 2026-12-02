using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in.Gallery.Dimensions
{
    /// <summary>标注纸面参数、图层和标注自己的比例（与图库缩放无关）</summary>
    [DataContract]
    public class DimSettings
    {
        public const string CurrentLayerToken = "";
        public const string DefaultArrow = "_ArchTick";
        public const string DefaultFont = "gbenor.shx";
        public const string DefaultBigFont = "gbcbig.shx";

        /// <summary>空字符串表示跟随当前图层（若当前不是 BZ 则回退到默认 BZ）</summary>
        [DataMember(Order = 1)] public string LayerName { get; set; }
        [DataMember(Order = 2)] public bool ForceZhuMengStyle { get; set; } = true;
        /// <summary>true 时标注比例跟随当前注释比例；false 时用 ManualScale</summary>
        [DataMember(Order = 3)] public bool FollowAnnotation { get; set; } = true;
        /// <summary>手动比例（模型单位 / 纸面单位），例如 100 表示 1:100</summary>
        [DataMember(Order = 4)] public double ManualScale { get; set; } = 100;

        [DataMember(Order = 10)] public string FontFile { get; set; } = DefaultFont;
        [DataMember(Order = 11)] public string BigFontFile { get; set; } = DefaultBigFont;
        [DataMember(Order = 12)] public double TextHeight { get; set; } = 3.0;
        [DataMember(Order = 13)] public double TextGap { get; set; } = 0.8;
        /// <summary>第一个箭头块名（空串 = 实心闭合）</summary>
        [DataMember(Order = 14)] public string ArrowName { get; set; } = DefaultArrow;
        /// <summary>第二个箭头块名；旧配置没有时跟随第一个</summary>
        [DataMember(Order = 22)] public string Arrow2Name { get; set; }
        /// <summary>引线箭头块名；旧配置没有时为实心闭合</summary>
        [DataMember(Order = 23)] public string LeaderArrowName { get; set; }

        /// <summary>DDB 每层间距，同时写入 DIMDLI</summary>
        [DataMember(Order = 30)] public double BaselineSpacing { get; set; } = 8.0;
        /// <summary>DDQ / DDZ 尺寸线离图形的距离</summary>
        [DataMember(Order = 31)] public double AutoOffset { get; set; } = 10.0;
        /// <summary>DD0 取整步长（mm）</summary>
        [DataMember(Order = 32)] public double RoundStep { get; set; } = 5.0;
        /// <summary>DDQ 是否在外侧加一道总尺寸</summary>
        [DataMember(Order = 33)] public bool QuickTotal { get; set; } = true;
        [DataMember(Order = 15)] public double ArrowSize { get; set; } = 1.5;
        [DataMember(Order = 16)] public double ExtLineExtend { get; set; } = 1.5;
        [DataMember(Order = 17)] public double ExtLineOffset { get; set; } = 2.0;
        [DataMember(Order = 18)] public bool FixedExtLine { get; set; }
        [DataMember(Order = 19)] public double FixedExtLineLength { get; set; } = 6.0;
        [DataMember(Order = 20)] public double DimLineExtend { get; set; }
        [DataMember(Order = 21)] public int Precision { get; set; }

        public DimSettings() { SetDefaults(); }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context) { SetDefaults(); }

        public void SetDefaults()
        {
            LayerName = CurrentLayerToken;
            ForceZhuMengStyle = true;
            FollowAnnotation = true;
            ManualScale = 100;
            FontFile = DefaultFont;
            BigFontFile = DefaultBigFont;
            TextHeight = 3.0;
            TextGap = 0.8;
            ArrowName = DefaultArrow;
            Arrow2Name = null;
            LeaderArrowName = null;
            ArrowSize = 1.5;
            ExtLineExtend = 1.5;
            ExtLineOffset = 2.0;
            FixedExtLine = false;
            FixedExtLineLength = 6.0;
            DimLineExtend = 0;
            Precision = 0;
            BaselineSpacing = 8.0;
            AutoOffset = 10.0;
            RoundStep = 5.0;
            QuickTotal = true;
        }

        public DimSettings Clone()
        {
            var copy = (DimSettings)MemberwiseClone();
            return copy;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(FontFile)) FontFile = DefaultFont;
            if (BigFontFile == null) BigFontFile = DefaultBigFont;
            ArrowName = ArrowName == null ? DefaultArrow : ArrowName.Trim(); // 空串 = 实心闭合
            Arrow2Name = Arrow2Name == null ? ArrowName : Arrow2Name.Trim();
            LeaderArrowName = LeaderArrowName == null ? "" : LeaderArrowName.Trim();
            if (TextHeight <= 0) TextHeight = 3.0;
            if (TextGap < 0) TextGap = 0.8;
            if (ArrowSize <= 0) ArrowSize = 1.5;
            if (ExtLineExtend < 0) ExtLineExtend = 1.5;
            if (ExtLineOffset < 0) ExtLineOffset = 2.0;
            if (FixedExtLineLength <= 0) FixedExtLineLength = 6.0;
            if (DimLineExtend < 0) DimLineExtend = 0;
            if (Precision < 0 || Precision > 8) Precision = 0;
            if (ManualScale < 0.01) ManualScale = 100;
            if (BaselineSpacing <= 0) BaselineSpacing = 8.0;
            if (AutoOffset <= 0) AutoOffset = 10.0;
            if (RoundStep <= 0) RoundStep = 5.0;
            if (LayerName == null) LayerName = CurrentLayerToken;
        }
    }

    /// <summary>读写 %AppData%\ZhuMeng\dim.json</summary>
    public static class DimSettingsStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZhuMeng", "dim.json");

        private static DimSettings _current;

        public static DimSettings Current => _current ?? (_current = Load());

        public static DimSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    using (FileStream fs = File.OpenRead(ConfigPath))
                    {
                        var s = (DimSettings)new DataContractJsonSerializer(typeof(DimSettings)).ReadObject(fs);
                        if (s != null)
                        {
                            s.Normalize();
                            return s;
                        }
                    }
                }
            }
            catch (Exception)
            {
                try { File.Copy(ConfigPath, ConfigPath + ".bak", true); } catch (Exception) { }
            }
            var fresh = new DimSettings();
            fresh.Normalize();
            return fresh;
        }

        public static void Save(DimSettings settings)
        {
            settings.Normalize();
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            using (FileStream fs = File.Create(ConfigPath))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                new DataContractJsonSerializer(typeof(DimSettings)).WriteObject(writer, settings);
            }
            _current = settings;
        }

        public static void Reload() => _current = Load();
    }
}
