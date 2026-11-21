using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Update
{
    /// <summary>
    /// 检查更新：AutoCAD 启动后在后台读取服务器上的 latest.json（每天最多一次），
    /// 有新版本时弹出更新日志；升级后首次启动弹出本次更新内容。
    /// </summary>
    public static class UpdateService
    {
        private const string ChangelogResource = "ZhuMeng.CHANGELOG.md";
        private static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(20);

        private static UpdateManifest _pending;
        private static Uri _pendingFeed;

        public static void Initialize() => AcApp.Idle += OnFirstIdle;

        // 等 AutoCAD 界面就绪后再弹窗和联网，避免拖慢启动
        private static void OnFirstIdle(object sender, EventArgs e)
        {
            AcApp.Idle -= OnFirstIdle;
            try
            {
                ShowWhatsNewIfUpgraded();
                StartAutoCheck();
            }
            catch (Exception)
            {
                // 更新功能出错不能影响插件其他功能
            }
        }

        private static void ShowWhatsNewIfUpgraded()
        {
            UpdateSettings settings = UpdateSettingsStore.Load();
            Version current = UpdateVersion.Current;
            Version last = UpdateVersion.Parse(settings.LastRunVersion);
            if (last == current) return;

            settings.LastRunVersion = current.ToString();
            UpdateSettingsStore.Save(settings);

            // 首次安装不弹，只在从旧版本升级上来时弹
            if (last == null || last > current) return;
            List<ReleaseNote> notes = ChangelogParser.Between(LoadEmbeddedChangelog(), last, current);
            if (notes.Count > 0) UpdateDialog.ShowWhatsNew(notes);
        }

        private static void StartAutoCheck()
        {
            UpdateSettings settings = UpdateSettingsStore.Load();
            string url = settings.EffectiveFeedUrl;
            if (!settings.AutoCheck || string.IsNullOrEmpty(url)) return;
            if (DateTime.UtcNow - settings.LastCheckUtc < AutoCheckInterval) return;

            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            Task.Run(() => FetchManifest(url)).ContinueWith(t =>
            {
                if (t.Status != TaskStatus.RanToCompletion || t.Result == null) return;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    UpdateSettings s = UpdateSettingsStore.Load();
                    s.LastCheckUtc = DateTime.UtcNow;
                    UpdateSettingsStore.Save(s);

                    _pending = t.Result;
                    _pendingFeed = new Uri(url);
                    AcApp.Idle += OnPendingIdle;
                }));
            });
        }

        // 后台检查完成后，等到 AutoCAD 空闲（没有命令在执行）时再弹窗
        private static void OnPendingIdle(object sender, EventArgs e)
        {
            AcApp.Idle -= OnPendingIdle;
            UpdateManifest manifest = _pending;
            _pending = null;
            if (manifest == null) return;
            try
            {
                Offer(manifest, _pendingFeed, false);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>“检查更新”命令：立即检查，已是最新版本也给出提示</summary>
        public static void CheckManual()
        {
            UpdateSettings settings = UpdateSettingsStore.Load();
            string url = settings.EffectiveFeedUrl;
            if (string.IsNullOrEmpty(url))
            {
                if (!File.Exists(UpdateSettingsStore.ConfigPath)) UpdateSettingsStore.Save(settings);
                DialogHelper.Info($"当前版本 v{UpdateVersion.Current}。\n\n尚未配置更新地址，请在下面文件的 FeedUrl 中填写 latest.json 的地址：\n{UpdateSettingsStore.ConfigPath}");
                return;
            }

            UpdateManifest manifest;
            try
            {
                manifest = FetchManifest(url);
            }
            catch (Exception ex)
            {
                DialogHelper.Error($"检查更新失败：{ex.Message}\n\n更新地址：{url}");
                return;
            }

            settings.LastCheckUtc = DateTime.UtcNow;
            UpdateSettingsStore.Save(settings);
            Offer(manifest, new Uri(url), true);
        }

        private static void Offer(UpdateManifest manifest, Uri feed, bool manual)
        {
            Version latest = UpdateVersion.Parse(manifest.Version);
            Version current = UpdateVersion.Current;
            if (latest == null || latest <= current)
            {
                if (manual) DialogHelper.Info($"当前已是最新版本 v{current}。");
                return;
            }

            UpdateSettings settings = UpdateSettingsStore.Load();
            if (!manual && string.Equals(settings.SkipVersion, manifest.Version, StringComparison.OrdinalIgnoreCase)) return;

            List<ReleaseNote> notes = ChangelogParser.Between(manifest.Releases ?? new List<ReleaseNote>(), current, latest);
            if (notes.Count == 0)
                notes.Add(new ReleaseNote { Version = manifest.Version, Notes = { "（本版本没有提供更新说明）" } });

            UpdateChoice choice = UpdateDialog.ShowAvailable(manifest, feed, notes);
            if (choice == UpdateChoice.Skip)
            {
                settings = UpdateSettingsStore.Load();
                settings.SkipVersion = manifest.Version;
                UpdateSettingsStore.Save(settings);
            }
        }

        private static UpdateManifest FetchManifest(string url)
        {
            using (var client = CreateClient())
            {
                // 加时间戳绕过 CDN 和代理缓存，保证拿到最新的 latest.json
                string uncached = url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? url + (url.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks
                    : url;
                byte[] data = client.DownloadData(uncached);
                using (var ms = new MemoryStream(data))
                {
                    var manifest = (UpdateManifest)new DataContractJsonSerializer(typeof(UpdateManifest)).ReadObject(ms);
                    if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version) || string.IsNullOrWhiteSpace(manifest.Url))
                        throw new InvalidDataException("latest.json 缺少 version 或 url");
                    return manifest;
                }
            }
        }

        /// <summary>下载安装包到临时目录并校验 SHA256，返回安装包路径</summary>
        public static async Task<string> DownloadAsync(UpdateManifest manifest, Uri feed, IProgress<int> progress, CancellationToken token)
        {
            var source = new Uri(feed, manifest.Url);
            string dir = Path.Combine(Path.GetTempPath(), "ZhuMeng", "Update");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, Path.GetFileName(source.LocalPath));

            using (var client = CreateClient())
            using (token.Register(client.CancelAsync))
            {
                client.DownloadProgressChanged += (s, e) => progress?.Report(e.ProgressPercentage);
                try
                {
                    await client.DownloadFileTaskAsync(source, target);
                }
                catch (WebException) when (token.IsCancellationRequested)
                {
                    TryDelete(target);
                    throw new OperationCanceledException(token);
                }
            }

            if (!string.IsNullOrWhiteSpace(manifest.Sha256))
            {
                string actual = await Task.Run(() => Sha256Of(target));
                if (!string.Equals(actual, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(target);
                    throw new InvalidDataException("安装包校验失败，文件可能不完整或被篡改，请稍后重试。");
                }
            }
            return target;
        }

        private static List<ReleaseNote> LoadEmbeddedChangelog()
        {
            using (Stream s = typeof(UpdateService).Assembly.GetManifestResourceStream(ChangelogResource))
            {
                if (s == null) return new List<ReleaseNote>();
                using (var reader = new StreamReader(s))
                    return ChangelogParser.Parse(reader.ReadToEnd());
            }
        }

        private static WebClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            return new TimeoutWebClient { CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore) };
        }

        private static string Sha256Of(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(fs).Select(b => b.ToString("x2")));
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch (Exception) { }
        }

        private sealed class TimeoutWebClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);
                if (request != null) request.Timeout = 15000;
                return request;
            }
        }
    }
}
