using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in.Gallery.Commands
{
    /// <summary>单个命令的自定义设置；Name 为空时使用默认命令名</summary>
    [DataContract]
    public class CommandSetting
    {
        [DataMember(Order = 1)] public string Id { get; set; }
        [DataMember(Order = 2)] public string Name { get; set; }
        [DataMember(Order = 3)] public List<string> Aliases { get; set; } = new List<string>();
        [DataMember(Order = 4)] public bool Disabled { get; set; }
    }

    [DataContract]
    public class CommandConfig
    {
        [DataMember(Order = 1)] public List<CommandSetting> Commands { get; set; } = new List<CommandSetting>();

        /// <summary>数字改色命令（1~100）整组关闭</summary>
        [DataMember(Order = 2)] public bool ColorDisabled { get; set; }

        /// <summary>数字改色命令的前缀，例如 “C” 则命令为 C1~C100</summary>
        [DataMember(Order = 3)] public string ColorPrefix { get; set; } = "";

        public CommandSetting Find(string id) =>
            Commands.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>读写 %AppData%\ZhuMeng\commands.json</summary>
    public static class CommandConfigStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZhuMeng", "commands.json");

        private static CommandConfig _current;

        public static CommandConfig Current => _current ?? (_current = Load());

        public static CommandConfig Load()
        {
            string path = ConfigPath;
            if (!File.Exists(path)) return new CommandConfig();
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    var cfg = (CommandConfig)new DataContractJsonSerializer(typeof(CommandConfig)).ReadObject(fs);
                    Normalize(cfg);
                    return cfg;
                }
            }
            catch (Exception)
            {
                // 文件损坏时保留备份，按默认命令名加载
                File.Copy(path, path + ".bak", true);
                return new CommandConfig();
            }
        }

        public static void Save(CommandConfig cfg)
        {
            string path = ConfigPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream fs = File.Create(path))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                new DataContractJsonSerializer(typeof(CommandConfig)).WriteObject(writer, cfg);
            }
            _current = cfg;
        }

        // DataContract 反序列化不会执行属性初始化器，缺失字段需要补默认值
        private static void Normalize(CommandConfig cfg)
        {
            cfg.Commands = (cfg.Commands ?? new List<CommandSetting>()).Where(c => c != null && !string.IsNullOrWhiteSpace(c.Id)).ToList();
            foreach (CommandSetting c in cfg.Commands)
                c.Aliases = (c.Aliases ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
            if (cfg.ColorPrefix == null) cfg.ColorPrefix = "";
        }
    }
}
