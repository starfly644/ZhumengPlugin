using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Internal;
using Autodesk.AutoCAD.Runtime;
using AutoCAD_CSharp_plug_in.Gallery.CadCommandModule;
using AutoCAD_CSharp_plug_in.Gallery.Dimensions;
using AutoCAD_CSharp_plug_in.Gallery.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD_CSharp_plug_in.Gallery.Commands
{
    public class CommandDefinition
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Title { get; set; }
        public string DefaultName { get; set; }
        public CommandFlags Flags { get; set; } = CommandFlags.Modal;
        public Action Run { get; set; }
        /// <summary>不能关闭（命令设置本身）</summary>
        public bool Required { get; set; }
    }

    /// <summary>
    /// 按 commands.json 动态注册全部命令（不用 [CommandMethod]，命令名才能改）。
    /// 修改设置后调用 Apply 重新注册，立即生效。
    /// </summary>
    public static class CommandRegistry
    {
        public const string Group = "ZHUMENG";
        /// <summary>数字改色命令 0~256：0 随块，1~255 颜色号，256 随层</summary>
        public const int ColorMin = 0;
        public const int ColorMax = 256;

        public static string ColorTitle(int i) => i == 0 ? "改为随块" : i == 256 ? "改为随层" : $"改为颜色 {i}";
        public const string SettingsId = "settings";

        public static IReadOnlyList<CommandDefinition> Definitions { get; } = new List<CommandDefinition>
        {
            new CommandDefinition { Id = "gallery", Category = "图库", Title = "打开 / 关闭图库面板", DefaultName = "ZMTK",
                                    Flags = CommandFlags.Session, Run = () => new GalleryOpenCommand().OpenGallery() },
            new CommandDefinition { Id = "gallery.import", Category = "图库", Title = "拾取块或图元入库", DefaultName = "ZMTKRK",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet, Run = () => new BlockImportCommand().PickImport() },
            new CommandDefinition { Id = "gallery.template", Category = "图库", Title = "加载配套图层样板", DefaultName = "ZMTKYB",
                                    Run = () => new BlockImportCommand().LoadLayerTemplate() },
            new CommandDefinition { Id = "gallery.purge", Category = "图库", Title = "增强清理（块 / 图层 / 线型 / 样式）", DefaultName = "ZMQL",
                                    Run = () => new BlockPurgeCommand().Purge() },
            new CommandDefinition { Id = "layer.manager", Category = "图层", Title = "打开 / 关闭图层管理器", DefaultName = "ZMTC",
                                    Flags = CommandFlags.Session, Run = () => new LayerManagerCommand().OpenLayerManager() },
            new CommandDefinition { Id = "layer.move", Category = "图层", Title = "把选中的对象改到目标图层", DefaultName = "ZMGTC",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new LayerManagerCommand().MoveObjectsToLayer() },
            new CommandDefinition { Id = "surface", Category = "绘图", Title = "完成面", DefaultName = "WCM",
                                    Run = () => new FinalSurface().DrawFinalSurface() },
            new CommandDefinition { Id = "break", Category = "绘图", Title = "打断（点取 / 交点 / 画线）", DefaultName = "BR",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new BreakCurve().Run() },
            new CommandDefinition { Id = "topolyline", Category = "绘图", Title = "合并为多段线（检查闭合）", DefaultName = "XXC",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new JoinToPolyline().Run() },
            new CommandDefinition { Id = "wardrobe", Category = "绘图", Title = "衣柜（按靠墙侧生成）", DefaultName = "QW",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new Wardrobe().Run() },
            new CommandDefinition { Id = "block.basepoint", Category = "块", Title = "改块基点（图形位置不变）", DefaultName = "GJD",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new BlockBasePoint().Run() },
            new CommandDefinition { Id = "block.rename", Category = "块", Title = "改块名（全部 / 仅选中）", DefaultName = "GKM",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new BlockRename().Run() },
            new CommandDefinition { Id = "dim.linear", Category = "标注", Title = "线性标注（点取两点或选择线段/圆弧，可连续）", DefaultName = "DD",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new LinearDimension().Run() },
            new CommandDefinition { Id = "dim.scale", Category = "标注", Title = "设定图纸比例（标注样式随比例切换）", DefaultName = "SD",
                                    Run = () => DrawingScaleService.PromptAndApply() },
            new CommandDefinition { Id = "dim.settings", Category = "标注", Title = "标注设置（样式参数/比例/图层）", DefaultName = "ZMBZ",
                                    Run = () => DimSettingsDialog.Edit() },
            new CommandDefinition { Id = "dim.aligned", Category = "标注", Title = "对齐标注（点取两点或选择线段，可连续）", DefaultName = "DDX",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new AlignedDimensionCommand().Run() },
            new CommandDefinition { Id = "dim.baseline", Category = "标注", Title = "基线标注（逐层外移）", DefaultName = "DDB",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new BaselineDimensionCommand().Run() },
            new CommandDefinition { Id = "dim.quick", Category = "标注", Title = "快速标注（框选图形一次生成连续尺寸）", DefaultName = "DDQ",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new QuickDimensionCommand().Run() },
            new CommandDefinition { Id = "dim.room", Category = "标注", Title = "闭合空间自动标注（点取房间内部）", DefaultName = "DDZ",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new RoomDimensionCommand().RunRoom() },
            new CommandDefinition { Id = "dim.polyline", Category = "标注", Title = "多段线逐边自动标注", DefaultName = "DDZZ",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new RoomDimensionCommand().RunPolylines() },
            new CommandDefinition { Id = "dim.merge", Category = "标注", Title = "合并共线尺寸", DefaultName = "DD1",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimEditCommands().Merge() },
            new CommandDefinition { Id = "dim.split", Category = "标注", Title = "断开尺寸（可连续点多处）", DefaultName = "DD2",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new DimEditCommands().Split() },
            new CommandDefinition { Id = "dim.alignline", Category = "标注", Title = "尺寸线排齐", DefaultName = "DDV",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimEditCommands().AlignDimLines() },
            new CommandDefinition { Id = "dim.freeze", Category = "标注", Title = "固化尺寸文字（拉伸不变）", DefaultName = "DDF",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimEditCommands().Freeze() },
            new CommandDefinition { Id = "dim.restore", Category = "标注", Title = "恢复尺寸测量值", DefaultName = "DDRE",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimEditCommands().Restore() },
            new CommandDefinition { Id = "dim.round", Category = "标注", Title = "尺寸取整（替代文字 / 移动脚点）", DefaultName = "DD0",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimEditCommands().Round() },
            new CommandDefinition { Id = "dim.fence", Category = "标注", Title = "拉线标注（拉线与图形交点）", DefaultName = "DDXX",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new FenceDimensionCommand().Run() },
            new CommandDefinition { Id = "dim.movefoot", Category = "标注", Title = "移动尺寸界线原点（联动相邻尺寸）", DefaultName = "DDE",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new DimAdvancedCommands().MoveFoot() },
            new CommandDefinition { Id = "dim.alignfoot", Category = "标注", Title = "尺寸脚点排齐", DefaultName = "DDL",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimAdvancedCommands().AlignFeet() },
            new CommandDefinition { Id = "dim.avoid", Category = "标注", Title = "尺寸文字避让", DefaultName = "DDAA",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimAdvancedCommands().AvoidText() },
            new CommandDefinition { Id = "dim.movetext", Category = "标注", Title = "移动尺寸文字", DefaultName = "DDT",
                                    Flags = CommandFlags.Modal | CommandFlags.Redraw, Run = () => new DimAdvancedCommands().MoveText() },
            new CommandDefinition { Id = "dim.unit", Category = "标注", Title = "尺寸单位 mm / m 切换", DefaultName = "DDM",
                                    Flags = CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw,
                                    Run = () => new DimAdvancedCommands().ToggleUnit() },
            new CommandDefinition { Id = SettingsId, Category = "设置", Title = "命令设置（自定义命令名和别名）", DefaultName = "ZMML",
                                    Run = () => CommandSettingsDialog.Edit(), Required = true },
            new CommandDefinition { Id = "update", Category = "设置", Title = "检查更新", DefaultName = "ZMGX",
                                    Run = () => Update.UpdateService.CheckManual() },
        };

        private static readonly List<string> Registered = new List<string>();
        // AutoCAD 只保存回调的函数指针，委托必须一直被引用，否则会被回收
        private static readonly List<CommandCallback> Callbacks = new List<CommandCallback>();

        /// <summary>当前已注册的全部命令名（大写）</summary>
        public static IReadOnlyCollection<string> RegisteredNames => Registered.AsReadOnly();

        public static void Initialize() => ReportWarnings(Apply(CommandConfigStore.Current));

        /// <summary>
        /// 按配置重新注册全部命令，返回被跳过的命令说明。
        /// 不检查与外部命令重名：IsCommandNameInUse 每次约 150ms，几百个命令会卡住几十秒；
        /// 用户改的名字已在命令设置对话框里检查过。
        /// </summary>
        public static List<string> Apply(CommandConfig cfg)
        {
            Unregister();
            var warnings = new List<string>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CommandDefinition def in Definitions)
            {
                CommandSetting s = cfg.Find(def.Id);
                if (s != null && s.Disabled && !def.Required) continue;
                CommandDefinition d = def;
                bool any = false;
                foreach (string name in NamesOf(def, s))
                    any |= Add(name, def.Flags, () => d.Run(), def.Title, used, warnings);

                // 命令设置必须能打开，否则改错后无法再改回来
                if (def.Required && !any && !Add(def.DefaultName, def.Flags, () => d.Run(), def.Title, used, warnings))
                    Add("ZHUMENGCMD", def.Flags, () => d.Run(), def.Title, used, warnings);
            }

            if (!cfg.ColorDisabled)
            {
                for (int i = ColorMin; i <= ColorMax; i++)
                {
                    int color = i;
                    Add(cfg.ColorPrefix + i, CommandFlags.Modal, () => ChangeColor.SetEntityColor(color), ColorTitle(i), used, warnings);
                }
            }
            return warnings;
        }

        /// <summary>命令名 + 别名（去掉空白）</summary>
        public static IEnumerable<string> NamesOf(CommandDefinition def, CommandSetting s)
        {
            yield return string.IsNullOrWhiteSpace(s?.Name) ? def.DefaultName : s.Name.Trim();
            if (s?.Aliases == null) yield break;
            foreach (string a in s.Aliases.Where(a => !string.IsNullOrWhiteSpace(a))) yield return a.Trim();
        }

        private static bool Add(string name, CommandFlags flags, Action action, string title,
                                HashSet<string> used, List<string> warnings)
        {
            string error = ValidateName(name);
            if (error != null)
            {
                warnings.Add($"{name}（{title}）：{error}");
                return false;
            }
            name = name.ToUpperInvariant();
            if (used.Contains(name))
            {
                warnings.Add($"{name}（{title}）：与本插件的其他命令重名，已跳过");
                return false;
            }

            CommandCallback cb = () =>
            {
                try
                {
                    action();
                }
                catch (System.Exception ex)
                {
                    AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n[筑梦] {name} 出错：{ex.Message}");
                }
            };
            try
            {
                Utils.AddCommand(Group, name, name, flags, cb);
            }
            catch (System.Exception ex)
            {
                warnings.Add($"{name}（{title}）：注册失败，{ex.Message}");
                return false;
            }
            used.Add(name);
            Callbacks.Add(cb);
            Registered.Add(name);
            return true;
        }

        private static void Unregister()
        {
            foreach (string name in Registered)
            {
                try
                {
                    Utils.RemoveCommand(Group, name);
                }
                catch (System.Exception)
                {
                    // 已被移除
                }
            }
            Registered.Clear();
            Callbacks.Clear();
        }

        private static readonly Regex NamePattern = new Regex(@"^[A-Za-z0-9_][A-Za-z0-9_\-]*$");

        /// <summary>命令名格式检查，合法返回 null</summary>
        public static string ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "命令名不能为空";
            if (name.Length > 31) return "命令名不能超过 31 个字符";
            if (!NamePattern.IsMatch(name)) return "只能使用英文字母、数字、下划线和连字符，且不能以连字符开头";
            return null;
        }

        /// <summary>名称被本插件以外的命令占用时返回占用者说明，否则返回 null</summary>
        public static string InUseBy(string name)
        {
            if (Registered.Contains(name.ToUpperInvariant())) return null;
            CommandTypeFlags t;
            try
            {
                t = Utils.IsCommandNameInUse(name);
            }
            catch (System.Exception)
            {
                return null;
            }
            switch (t)
            {
                case CommandTypeFlags.NoneCmd: return null;
                case CommandTypeFlags.CoreCmd: return "AutoCAD 自带命令";
                case CommandTypeFlags.LispCmd: return "LISP 命令";
                case CommandTypeFlags.SetvarCmd: return "系统变量";
                case CommandTypeFlags.ActionMacroCmd: return "动作宏";
                default: return "其他插件的命令";
            }
        }

        private static void ReportWarnings(List<string> warnings)
        {
            if (warnings.Count == 0) return;
            var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n[筑梦] 以下命令未注册：\n  " + string.Join("\n  ", warnings) +
                             $"\n可用 {NameOf(SettingsId)} 命令修改，配置文件：{CommandConfigStore.ConfigPath}");
        }

        /// <summary>某个命令当前实际注册的主命令名（未注册时为配置中的名称）</summary>
        public static string NameOf(string id)
        {
            CommandDefinition def = Definitions.First(d => d.Id == id);
            List<string> names = NamesOf(def, CommandConfigStore.Current.Find(id)).Select(n => n.ToUpperInvariant()).ToList();
            if (def.Required) names.AddRange(new[] { def.DefaultName.ToUpperInvariant(), "ZHUMENGCMD" });
            return names.FirstOrDefault(Registered.Contains) ?? names[0];
        }
    }
}
