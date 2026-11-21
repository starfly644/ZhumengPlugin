using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in.Gallery.Layers.Data
{
    /// <summary>读写 %AppData%\ZhuMeng\Gallery\layer_standard.json</summary>
    public static class LayerStandardStore
    {
        public static string StandardPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ZhuMeng", "Gallery", "layer_standard.json");

        private static LayerStandard _current;

        /// <summary>当前使用的标准（首次访问时加载）</summary>
        public static LayerStandard Current => _current ?? (_current = Load());

        public static event EventHandler Changed;

        public static LayerStandard Load()
        {
            string path = StandardPath;
            if (!File.Exists(path))
            {
                LayerStandard std = DefaultLayerStandard.Create();
                Save(std, path);
                return std;
            }

            try
            {
                return Read(path);
            }
            catch (Exception)
            {
                // 文件损坏时保留备份，避免手工修改的内容被直接覆盖
                File.Copy(path, path + ".bak", true);
                LayerStandard std = DefaultLayerStandard.Create();
                Save(std, path);
                return std;
            }
        }

        /// <summary>保存为当前标准并通知界面</summary>
        public static void SaveCurrent(LayerStandard std)
        {
            Save(std, StandardPath);
            std.Invalidate();
            _current = std;
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static LayerStandard Read(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            {
                var std = (LayerStandard)new DataContractJsonSerializer(typeof(LayerStandard)).ReadObject(fs);
                Normalize(std);
                return std;
            }
        }

        public static void Save(LayerStandard std, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream fs = File.Create(path))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                new DataContractJsonSerializer(typeof(LayerStandard)).WriteObject(writer, std);
            }
        }

        // DataContract 反序列化不会执行属性初始化器，缺失字段需要补默认值
        private static void Normalize(LayerStandard std)
        {
            if (std.Statuses == null) std.Statuses = new List<CodeItem>();
            if (std.Groups == null) std.Groups = new List<CodeItem>();
            if (std.Suffixes == null) std.Suffixes = new List<CodeItem>();
            std.Layers = (std.Layers ?? new List<LayerSpec>()).Where(l => l != null && !string.IsNullOrWhiteSpace(l.Name)).ToList();
            foreach (LayerSpec l in std.Layers)
            {
                if (string.IsNullOrWhiteSpace(l.Linetype)) l.Linetype = "Continuous";
                if (l.ColorIndex <= 0 || l.ColorIndex > 255) l.ColorIndex = 7;
                if (l.Transparency < 0 || l.Transparency > 90) l.Transparency = 0;
            }
            std.Invalidate();
        }
    }
}
