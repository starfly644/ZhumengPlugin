using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.UI;

namespace AutoCAD_CSharp_plug_in.Gallery.Update
{
    public enum UpdateChoice { Later, Skip, Installing }

    public partial class UpdateDialog : Window
    {
        private readonly UpdateManifest _manifest;
        private readonly Uri _feed;
        private CancellationTokenSource _download;

        public UpdateChoice Choice { get; private set; } = UpdateChoice.Later;

        private UpdateDialog(List<ReleaseNote> notes, UpdateManifest manifest, Uri feed)
        {
            InitializeComponent();
            _manifest = manifest;
            _feed = feed;
            NotesList.ItemsSource = notes;
        }

        /// <summary>发现新版本：显示更新日志，用户可立即更新、跳过此版本或稍后提醒</summary>
        public static UpdateChoice ShowAvailable(UpdateManifest manifest, Uri feed, List<ReleaseNote> notes)
        {
            var dlg = new UpdateDialog(notes, manifest, feed);
            dlg.HeadlineText.Text = $"发现新版本 v{manifest.Version}";
            dlg.SubText.Text = $"当前版本 v{UpdateVersion.Current}" +
                               (manifest.Size > 0 ? $"，安装包 {manifest.Size / 1024.0 / 1024.0:0.0} MB" : "") + "。以下是更新内容：";
            DialogHelper.ShowDialog(dlg);
            return dlg.Choice;
        }

        /// <summary>升级后首次启动：显示本次更新内容</summary>
        public static void ShowWhatsNew(List<ReleaseNote> notes)
        {
            var dlg = new UpdateDialog(notes, null, null);
            dlg.HeadlineText.Text = $"已更新到 v{UpdateVersion.Current}";
            dlg.SubText.Text = "本次更新内容：";
            dlg.UpdateButtons.Visibility = Visibility.Collapsed;
            dlg.CloseButton.Visibility = Visibility.Visible;
            DialogHelper.ShowDialog(dlg);
        }

        private void OnSkip(object sender, RoutedEventArgs e)
        {
            Choice = UpdateChoice.Skip;
            Close();
        }

        private async void OnUpdate(object sender, RoutedEventArgs e)
        {
            UpdateButton.IsEnabled = SkipButton.IsEnabled = false;
            LaterButton.Content = "取消";
            Progress.Visibility = Visibility.Visible;
            StatusText.Text = "正在下载安装包…";
            _download = new CancellationTokenSource();

            string setup;
            try
            {
                var progress = new Progress<int>(p =>
                {
                    Progress.Value = p;
                    StatusText.Text = $"正在下载安装包… {p}%";
                });
                setup = await UpdateService.DownloadAsync(_manifest, _feed, progress, _download.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (_download.IsCancellationRequested) return;
                DialogHelper.Error("下载更新失败：" + ex.Message);
                ResetButtons();
                return;
            }
            finally
            {
                _download = null;
            }

            DialogHelper.Info("下载完成，即将启动安装程序。\n\n安装前需要关闭 AutoCAD：请先保存图纸并退出 AutoCAD，然后在安装程序的提示框中点“重试”继续安装。");
            try
            {
                Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
                Choice = UpdateChoice.Installing;
                Close();
            }
            catch (Win32Exception)
            {
                // 用户在权限确认框里点了“否”
                ResetButtons();
                StatusText.Text = "安装已取消，可以重新点“立即更新”。";
            }
        }

        private void ResetButtons()
        {
            UpdateButton.IsEnabled = SkipButton.IsEnabled = true;
            LaterButton.Content = "稍后提醒";
            Progress.Visibility = Visibility.Collapsed;
            StatusText.Text = "";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _download?.Cancel();
            base.OnClosing(e);
        }
    }
}
