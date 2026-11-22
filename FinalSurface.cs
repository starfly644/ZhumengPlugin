using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AutoCAD_CSharp_plug_in
{
    public class FinalSurface
    {
        public void DrawFinalSurface()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;
            Database db = doc.Database;
            FinalSurfaceSettings settings = FinalSurfaceSettingsStore.Current;

            List<Point3d> pts = PromptPoints(ed, db, settings);
            if (pts == null) return;
            double offset = settings.Offset;

            try
            {
                List<Polyline> keep;
                using (Polyline src = BuildPolyline(pts))
                {
                    src.TransformBy(ed.CurrentUserCoordinateSystem);
                    List<Polyline> right = SafeOffset(src, offset);
                    List<Polyline> left = SafeOffset(src, -offset);
                    if (right.Count == 0 && left.Count == 0)
                    {
                        ed.WriteMessage("\n偏移失败：距离可能过大或路径自相交。");
                        return;
                    }

                    var jig = new OffsetSideJig(src, right, left);
                    PromptResult res = ed.Drag(jig);
                    if (res.Status != PromptStatus.OK && res.Status != PromptStatus.None)
                    {
                        DisposeAll(right);
                        DisposeAll(left);
                        ed.WriteMessage("\n已取消");
                        return;
                    }
                    keep = jig.UseRight ? right : left;
                    DisposeAll(jig.UseRight ? left : right);
                }

                string layerName;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    ObjectId layerId = settings.IsCurrentLayer ? db.Clayer : EnsureLayerExists(tr, db, settings.LayerName);
                    layerName = ((LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead)).Name;
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (Polyline pl in keep)
                    {
                        pl.LayerId = layerId;
                        space.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                    }
                    tr.Commit();
                }

                ed.WriteMessage($"\n完成面创建成功 | 偏移:{offset} | 图层:{layerName}");
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n错误：{ex.Message}");
            }
        }

        // 返回 UCS 坐标的点；用户按 Esc 时返回 null
        private static List<Point3d> PromptPoints(Editor ed, Database db, FinalSurfaceSettings settings)
        {
            var pts = new List<Point3d>();
            while (true)
            {
                var ppo = new PromptPointOptions("");
                if (pts.Count == 0)
                {
                    ppo.SetMessageAndKeywords(
                        $"\n请选择起点或 [设置(S)] (偏移:{settings.Offset}, 图层:{settings.LayerText}): ", "S");
                }
                else
                {
                    ppo.SetMessageAndKeywords("\n指定下一点或 [放弃(U)] <结束>: ", "U");
                    ppo.UseBasePoint = true;
                    ppo.BasePoint = pts[pts.Count - 1];
                    ppo.AllowNone = true;
                }

                PromptPointResult ppr = ed.GetPoint(ppo);
                switch (ppr.Status)
                {
                    case PromptStatus.OK:
                        if (pts.Count == 0 || !ppr.Value.IsEqualTo(pts[pts.Count - 1]))
                            pts.Add(ppr.Value);
                        break;
                    case PromptStatus.Keyword:
                        if (ppr.StringResult == "S")
                        {
                            if (!EditSettings(ed, db, settings)) { ed.WriteMessage("\n已取消"); return null; }
                        }
                        else
                        {
                            pts.RemoveAt(pts.Count - 1);
                        }
                        break;
                    case PromptStatus.None:
                        if (pts.Count >= 2) return pts;
                        ed.WriteMessage("\n至少需要2个点！");
                        break;
                    default:
                        ed.WriteMessage("\n已取消");
                        return null;
                }
            }
        }

        // 用户按 Esc 时返回 false
        private static bool EditSettings(Editor ed, Database db, FinalSurfaceSettings settings)
        {
            while (true)
            {
                var opt = new PromptKeywordOptions("");
                opt.SetMessageAndKeywords("\n设置 [偏移距离(D)/图层(T)] <返回>: ", "D T");
                opt.AllowNone = true;
                PromptResult res = ed.GetKeywords(opt);
                if (res.Status == PromptStatus.None) return true;
                if (res.Status != PromptStatus.OK) return false;

                bool ok = res.StringResult == "D" ? PromptOffsetSetting(ed, settings) : PromptLayerSetting(ed, db, settings);
                if (!ok) return false;
                FinalSurfaceSettingsStore.Save(ed, settings);
            }
        }

        private static bool PromptOffsetSetting(Editor ed, FinalSurfaceSettings settings)
        {
            var opt = new PromptDoubleOptions($"\n请设置默认距离 <{settings.Offset}>: ")
            {
                AllowNone = true,
                AllowZero = false,
                AllowNegative = false
            };
            PromptDoubleResult res = ed.GetDouble(opt);
            if (res.Status == PromptStatus.OK) settings.Offset = res.Value;
            else if (res.Status != PromptStatus.None) return false;

            ed.WriteMessage($"\n默认偏移距离：{settings.Offset}");
            return true;
        }

        private static bool PromptLayerSetting(Editor ed, Database db, FinalSurfaceSettings settings)
        {
            var opt = new PromptEntityOptions("");
            opt.SetMessageAndKeywords(
                $"\n请设置默认图层或选择图形 [输入名称(N)/当前图层(C)] <{settings.LayerText}>: ", "N C");
            opt.AllowNone = true;
            opt.AllowObjectOnLockedLayer = true;

            PromptEntityResult res = ed.GetEntity(opt);
            switch (res.Status)
            {
                case PromptStatus.OK:
                    using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var ent = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                        settings.UseCurrentLayer = false;
                        settings.LayerName = ent.Layer;
                        tr.Commit();
                    }
                    break;
                case PromptStatus.Keyword:
                    if (res.StringResult == "C")
                    {
                        settings.UseCurrentLayer = true;
                    }
                    else
                    {
                        if (!PromptLayerName(ed, settings, out string name)) return false;
                        if (name == null) return true;
                        settings.UseCurrentLayer = false;
                        settings.LayerName = name;
                    }
                    break;
                case PromptStatus.None:
                    return true;
                default:
                    return false;
            }

            ed.WriteMessage($"\n默认图层：{settings.LayerText}");
            return true;
        }

        // 用户按 Esc 时返回 false；名称为空或非法时 name 为 null
        private static bool PromptLayerName(Editor ed, FinalSurfaceSettings settings, out string name)
        {
            name = null;
            var opt = new PromptStringOptions("\n输入图层名称: ") { AllowSpaces = true };
            if (!settings.IsCurrentLayer) opt.Message = $"\n输入图层名称 <{settings.LayerName}>: ";
            PromptResult res = ed.GetString(opt);
            if (res.Status != PromptStatus.OK) return false;

            string input = res.StringResult.Trim();
            if (input.Length == 0) return true;
            try
            {
                SymbolUtilityServices.ValidateSymbolName(input, false);
            }
            catch (System.Exception)
            {
                ed.WriteMessage($"\n图层名 \"{input}\" 包含非法字符。");
                return true;
            }
            name = input;
            return true;
        }

        private static Polyline BuildPolyline(List<Point3d> pts)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++)
                pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Elevation = pts[0].Z;
            return pl;
        }

        private static List<Polyline> SafeOffset(Polyline src, double dist)
        {
            var list = new List<Polyline>();
            DBObjectCollection objs;
            try
            {
                objs = src.GetOffsetCurves(dist);
            }
            catch (System.Exception)
            {
                return list;
            }
            foreach (DBObject obj in objs)
            {
                if (obj is Polyline pl) list.Add(pl);
                else obj.Dispose();
            }
            return list;
        }

        private static void DisposeAll(List<Polyline> plines)
        {
            foreach (Polyline pl in plines) pl.Dispose();
        }

        private static ObjectId EnsureLayerExists(Transaction tr, Database db, string layerName)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return lt[layerName];

            lt.UpgradeOpen();
            var layer = new LayerTableRecord { Name = layerName };
            ObjectId id = lt.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            return id;
        }

        /// <summary>预览鼠标所在一侧的偏移线，单击或回车确定</summary>
        private sealed class OffsetSideJig : DrawJig
        {
            private readonly Polyline _src;
            private readonly List<Polyline> _right;
            private readonly List<Polyline> _left;
            private Point3d? _cursor;

            public bool UseRight { get; private set; }

            public OffsetSideJig(Polyline src, List<Polyline> right, List<Polyline> left)
            {
                _src = src;
                _right = right;
                _left = left;
                UseRight = right.Count > 0;
            }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var opt = new JigPromptPointOptions("\n指定偏移方向（在要偏移的一侧单击）: ")
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted
                };
                PromptPointResult res = prompts.AcquirePoint(opt);
                if (res.Status == PromptStatus.Cancel) return SamplerStatus.Cancel;
                if (res.Status != PromptStatus.OK) return SamplerStatus.NoChange;
                if (_cursor.HasValue && _cursor.Value.IsEqualTo(res.Value)) return SamplerStatus.NoChange;

                _cursor = res.Value;
                UseRight = Distance(_right, res.Value) <= Distance(_left, res.Value);
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(Autodesk.AutoCAD.GraphicsInterface.WorldDraw draw)
            {
                draw.Geometry.Draw(_src);
                foreach (Polyline pl in UseRight ? _right : _left) draw.Geometry.Draw(pl);
                return true;
            }

            private static double Distance(List<Polyline> plines, Point3d pt)
            {
                double min = double.MaxValue;
                foreach (Polyline pl in plines)
                    min = System.Math.Min(min, pl.GetClosestPointTo(pt, false).DistanceTo(pt));
                return min;
            }
        }
    }

    /// <summary>完成面命令的设置</summary>
    [DataContract]
    public class FinalSurfaceSettings
    {
        public const double DefaultOffset = 10;

        [DataMember(Order = 1)] public double Offset { get; set; } = DefaultOffset;
        [DataMember(Order = 2)] public bool UseCurrentLayer { get; set; } = true;
        /// <summary>固定图层名，UseCurrentLayer 为 false 时使用</summary>
        [DataMember(Order = 3)] public string LayerName { get; set; } = "";

        public bool IsCurrentLayer => UseCurrentLayer || string.IsNullOrWhiteSpace(LayerName);
        public string LayerText => IsCurrentLayer ? "当前图层" : LayerName;
    }

    /// <summary>读写 %AppData%\ZhuMeng\finalsurface.json</summary>
    public static class FinalSurfaceSettingsStore
    {
        public static string ConfigPath => Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "ZhuMeng", "finalsurface.json");

        private static FinalSurfaceSettings _current;

        public static FinalSurfaceSettings Current => _current ?? (_current = Load());

        private static FinalSurfaceSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    using (FileStream fs = File.OpenRead(ConfigPath))
                    {
                        var s = (FinalSurfaceSettings)new DataContractJsonSerializer(typeof(FinalSurfaceSettings)).ReadObject(fs);
                        if (s != null)
                        {
                            // DataContract 反序列化不会执行属性初始化器，缺失字段需要补默认值
                            if (s.Offset <= 0) s.Offset = FinalSurfaceSettings.DefaultOffset;
                            if (s.LayerName == null) s.LayerName = "";
                            return s;
                        }
                    }
                }
            }
            catch (System.Exception)
            {
                // 文件损坏时按默认设置
            }
            return new FinalSurfaceSettings();
        }

        public static void Save(Editor ed, FinalSurfaceSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                using (FileStream fs = File.Create(ConfigPath))
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(FinalSurfaceSettings)).WriteObject(writer, settings);
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n保存设置失败：{ex.Message}");
            }
        }
    }
}
