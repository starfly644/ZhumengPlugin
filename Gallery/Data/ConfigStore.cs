using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in.Gallery.Data
{
    /// <summary>读写 %AppData%\ZhuMeng\Gallery\config.json</summary>
    public static class ConfigStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ZhuMeng", "Gallery", "config.json");

        public static Config Load()
        {
            string path = ConfigPath;
            if (!File.Exists(path))
            {
                Config cfg = Config.CreateDefault();
                Save(cfg);
                return cfg;
            }

            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    var serializer = new DataContractJsonSerializer(typeof(Config));
                    var cfg = (Config)serializer.ReadObject(fs);
                    Normalize(cfg);
                    return cfg;
                }
            }
            catch (Exception)
            {
                // 配置文件损坏时保留备份，避免用户手工修改的内容被直接覆盖
                File.Copy(path, path + ".bak", true);
                Config cfg = Config.CreateDefault();
                Save(cfg);
                return cfg;
            }
        }

        public static void Save(Config cfg)
        {
            string path = ConfigPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream fs = File.Create(path))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                new DataContractJsonSerializer(typeof(Config)).WriteObject(writer, cfg);
            }
        }

        // DataContract 反序列化不会执行属性初始化器，缺失字段需要补默认值
        private static void Normalize(Config cfg)
        {
            var def = new Config();
            if (string.IsNullOrWhiteSpace(cfg.LibraryRoot)) cfg.LibraryRoot = def.LibraryRoot;
            if (cfg.ManualDrawingScale <= 0) cfg.ManualDrawingScale = 1.0;
            if (cfg.RecentLimit <= 0) cfg.RecentLimit = def.RecentLimit;
            if (cfg.DrawingScalePrefixes == null) cfg.DrawingScalePrefixes = def.DrawingScalePrefixes;
            if (cfg.LayerRules == null) cfg.LayerRules = DefaultCatalog.LayerRules();
            if (string.IsNullOrWhiteSpace(cfg.Creator)) cfg.Creator = Environment.UserName;
        }
    }
}
