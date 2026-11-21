using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace AutoCAD_CSharp_plug_in.Gallery.Update
{
    /// <summary>一个版本的更新日志</summary>
    [DataContract]
    public class ReleaseNote
    {
        [DataMember(Name = "version", Order = 1)] public string Version { get; set; }
        [DataMember(Name = "date", Order = 2)] public string Date { get; set; }
        [DataMember(Name = "notes", Order = 3)] public List<string> Notes { get; set; } = new List<string>();

        public Version ParsedVersion => UpdateVersion.Parse(Version);
        public string Header => string.IsNullOrEmpty(Date) ? $"v{Version}" : $"v{Version}　{Date}";
    }

    /// <summary>服务器上的 latest.json：最新版本、安装包和历史更新日志</summary>
    [DataContract]
    public class UpdateManifest
    {
        [DataMember(Name = "version", Order = 1)] public string Version { get; set; }
        /// <summary>安装包地址，可以是相对 latest.json 的路径</summary>
        [DataMember(Name = "url", Order = 2)] public string Url { get; set; }
        [DataMember(Name = "sha256", Order = 3)] public string Sha256 { get; set; }
        [DataMember(Name = "size", Order = 4)] public long Size { get; set; }
        [DataMember(Name = "releases", Order = 5)] public List<ReleaseNote> Releases { get; set; } = new List<ReleaseNote>();
    }

    /// <summary>%AppData%\ZhuMeng\update.json</summary>
    [DataContract]
    public class UpdateSettings
    {
        /// <summary>latest.json 的地址；发版前改成实际服务器地址，用户也可以在 update.json 里改</summary>
        public const string DefaultFeedUrl = "";

        [DataMember(Order = 1)] public string FeedUrl { get; set; }
        [DataMember(Order = 2)] public bool AutoCheck { get; set; } = true;
        [DataMember(Order = 3)] public DateTime LastCheckUtc { get; set; }
        [DataMember(Order = 4)] public string SkipVersion { get; set; }
        /// <summary>上次运行的插件版本，用来判断是否刚升级、需要弹出本次更新内容</summary>
        [DataMember(Order = 5)] public string LastRunVersion { get; set; }

        public string EffectiveFeedUrl => string.IsNullOrWhiteSpace(FeedUrl) ? DefaultFeedUrl : FeedUrl.Trim();
    }

    public static class UpdateSettingsStore
    {
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZhuMeng", "update.json");

        public static UpdateSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    using (FileStream fs = File.OpenRead(ConfigPath))
                    {
                        var s = (UpdateSettings)new DataContractJsonSerializer(typeof(UpdateSettings)).ReadObject(fs);
                        if (s != null) return s;
                    }
                }
            }
            catch (Exception)
            {
                // 文件损坏时按默认设置
            }
            // FeedUrl 用空字符串而不是 null，保存后文件里才有这一项，方便手工填写
            return new UpdateSettings { FeedUrl = "" };
        }

        public static void Save(UpdateSettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            using (FileStream fs = File.Create(ConfigPath))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                new DataContractJsonSerializer(typeof(UpdateSettings)).WriteObject(writer, settings);
            }
        }
    }

    public static class UpdateVersion
    {
        /// <summary>插件当前版本（三段）</summary>
        public static Version Current => Normalize(typeof(UpdateVersion).Assembly.GetName().Version);

        public static Version Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return System.Version.TryParse(text.Trim().TrimStart('v', 'V'), out Version v) ? Normalize(v) : null;
        }

        // 1.0.0 和 1.0.0.0 按同一版本比较
        private static Version Normalize(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>
    /// 解析 CHANGELOG.md：每个版本以“## 1.2.0 - 2026-12-01”开头，下面每行“- ”是一条更新内容。
    /// build.ps1 里有同样规则的解析，两边要保持一致。
    /// </summary>
    public static class ChangelogParser
    {
        private static readonly Regex HeaderRegex =
            new Regex(@"^##\s*v?(?<v>\d+(\.\d+){1,3})\s*(?:[-–—(（]\s*(?<d>[^)）]*?)\s*[)）]?)?\s*$", RegexOptions.Compiled);

        public static List<ReleaseNote> Parse(string text)
        {
            var list = new List<ReleaseNote>();
            ReleaseNote current = null;
            foreach (string raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                Match m = HeaderRegex.Match(line);
                if (m.Success)
                {
                    current = new ReleaseNote { Version = m.Groups["v"].Value, Date = m.Groups["d"].Value };
                    list.Add(current);
                }
                else if (current != null && line.Length > 0 && !line.StartsWith("#"))
                {
                    current.Notes.Add(line.StartsWith("- ") || line.StartsWith("* ") ? line.Substring(2).Trim() : line);
                }
            }
            return list;
        }

        /// <summary>版本号在 (from, to] 之间的更新日志，新版本在前</summary>
        public static List<ReleaseNote> Between(IEnumerable<ReleaseNote> releases, Version from, Version to) =>
            releases.Where(r => r.ParsedVersion != null && (from == null || r.ParsedVersion > from) && r.ParsedVersion <= to)
                    .OrderByDescending(r => r.ParsedVersion).ToList();
    }
}
