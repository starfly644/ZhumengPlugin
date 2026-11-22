using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Commands
{
    public class CommandRow
    {
        public CommandDefinition Definition { get; set; }
        public string Category => Definition.Category;
        public string Title => Definition.Title;
        public string DefaultName => Definition.DefaultName;
        public string Name { get; set; }
        public string AliasesText { get; set; }
        public bool Enabled { get; set; }
        public bool CanDisable => !Definition.Required;

        public List<string> Aliases =>
            Regex.Split(AliasesText ?? "", @"[\s,，;；、]+").Where(a => a.Length > 0).Select(a => a.ToUpperInvariant()).ToList();
    }

    public partial class CommandSettingsDialog : Window
    {
        private CommandSettingsDialog(CommandConfig cfg)
        {
            InitializeComponent();
            PathText.Text = "配置文件：" + CommandConfigStore.ConfigPath;
            Fill(cfg);
        }

        /// <summary>打开命令设置；确定后保存并重新注册命令</summary>
        public static void Edit()
        {
            var dlg = new CommandSettingsDialog(CommandConfigStore.Current);
            if (!DialogHelper.ShowDialog(dlg)) return;

            CommandConfig cfg = dlg.Result;
            CommandConfigStore.Save(cfg);
            // 可能正在执行“命令设置”命令本身，等命令结束后再重新注册
            EventHandler apply = null;
            apply = (s, e) =>
            {
                AcApp.Idle -= apply;
                List<string> warnings = CommandRegistry.Apply(cfg);
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    warnings.Count == 0
                        ? "\n[筑梦] 命令设置已生效。"
                        : "\n[筑梦] 命令设置已生效，以下命令未注册：\n  " + string.Join("\n  ", warnings));
            };
            AcApp.Idle += apply;
        }

        private CommandConfig Result { get; set; }

        private void Fill(CommandConfig cfg)
        {
            Grid.ItemsSource = CommandRegistry.Definitions.Select(d =>
            {
                CommandSetting s = cfg.Find(d.Id);
                return new CommandRow
                {
                    Definition = d,
                    Name = string.IsNullOrWhiteSpace(s?.Name) ? d.DefaultName : s.Name,
                    AliasesText = s == null ? "" : string.Join(", ", s.Aliases),
                    Enabled = s == null || !s.Disabled || d.Required,
                };
            }).ToList();
            ColorEnabledBox.IsChecked = !cfg.ColorDisabled;
            ColorPrefixBox.Text = cfg.ColorPrefix ?? "";
            UpdateColorPreview();
        }

        private List<CommandRow> Rows => (List<CommandRow>)Grid.ItemsSource;

        private string ColorPrefix => (ColorPrefixBox.Text ?? "").Trim().ToUpperInvariant();

        private void OnColorChanged(object sender, RoutedEventArgs e) => UpdateColorPreview();

        private void UpdateColorPreview()
        {
            if (ColorPreviewText == null) return;
            ColorPreviewText.Text = ColorEnabledBox.IsChecked == true
                ? $"命令为 {ColorPrefix}{CommandRegistry.ColorMin} ~ {ColorPrefix}{CommandRegistry.ColorMax}（{ColorPrefix}0 随块，{ColorPrefix}256 随层）"
                : "已关闭";
        }

        private void OnReset(object sender, RoutedEventArgs e)
        {
            if (DialogHelper.Confirm("把所有命令恢复为默认命令名，并清除别名？")) Fill(new CommandConfig());
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            Grid.CommitEdit();
            List<string> errors = Validate();
            if (errors.Count > 0)
            {
                DialogHelper.Error("以下命令名有问题，请修改后再保存：\n\n" + string.Join("\n", errors.Take(20)) +
                                   (errors.Count > 20 ? $"\n…… 共 {errors.Count} 处" : ""));
                return;
            }

            var cfg = new CommandConfig { ColorDisabled = ColorEnabledBox.IsChecked != true, ColorPrefix = ColorPrefix };
            foreach (CommandRow r in Rows)
            {
                string name = (r.Name ?? "").Trim().ToUpperInvariant();
                cfg.Commands.Add(new CommandSetting
                {
                    Id = r.Definition.Id,
                    Name = string.Equals(name, r.DefaultName, StringComparison.OrdinalIgnoreCase) ? null : name,
                    Aliases = r.Aliases,
                    Disabled = !r.Enabled && r.CanDisable,
                });
            }
            Result = cfg;
            DialogResult = true;
        }

        private List<string> Validate()
        {
            var errors = new List<string>();
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // InUseBy 每次约 150ms，改色命令有 257 个，只做格式和插件内重名检查
            void Check(string name, string title, bool checkExternal = true)
            {
                string error = CommandRegistry.ValidateName(name);
                if (error != null)
                {
                    errors.Add($"“{name}”（{title}）：{error}");
                    return;
                }
                if (owners.TryGetValue(name, out string other))
                {
                    errors.Add($"“{name}”：{title} 与 {other} 重名");
                    return;
                }
                owners[name] = title;
                if (!checkExternal) return;
                string inUse = CommandRegistry.InUseBy(name);
                if (inUse != null) errors.Add($"“{name}”（{title}）：与{inUse}重名");
            }

            foreach (CommandRow r in Rows.Where(r => r.Enabled || !r.CanDisable))
            {
                Check((r.Name ?? "").Trim().ToUpperInvariant(), r.Title);
                foreach (string a in r.Aliases) Check(a, r.Title + "（别名）");
            }
            if (ColorEnabledBox.IsChecked == true)
            {
                if (ColorPrefix.Length > 0 && CommandRegistry.ValidateName(ColorPrefix + "1") != null)
                    errors.Add($"改色命令前缀“{ColorPrefix}”：{CommandRegistry.ValidateName(ColorPrefix + "1")}");
                else
                    for (int i = CommandRegistry.ColorMin; i <= CommandRegistry.ColorMax; i++) Check(ColorPrefix + i, CommandRegistry.ColorTitle(i), false);
            }
            return errors;
        }
    }
}
